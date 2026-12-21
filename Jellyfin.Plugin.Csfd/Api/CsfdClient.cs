using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Csfd.Api;

/// <summary>
/// Jeden výsledek hledání na ČSFD.
/// </summary>
/// <param name="Id">Numeric ČSFD ID.</param>
/// <param name="Title">Czech title.</param>
/// <param name="AlternativeTitle">Title that matched the query, if different.</param>
/// <param name="Year">Year.</param>
/// <param name="Kind">Type in brackets, e.g. "seriál", "TV film"; null for a regular film.</param>
public sealed record CsfdSearchResult(string Id, string Title, string? AlternativeTitle, int? Year, string? Kind);

/// <summary>
/// Detail filmu/seriálu z ČSFD.
/// </summary>
/// <param name="Id">Numeric ČSFD ID.</param>
/// <param name="Title">Title.</param>
/// <param name="Year">Year.</param>
/// <param name="Rating">Average rating 0–100, null when ČSFD shows none yet.</param>
/// <param name="RatingCount">Number of ratings.</param>
public sealed record CsfdFilm(string Id, string Title, int? Year, int? Rating, int? RatingCount);

/// <summary>
/// Minimalistický klient ČSFD (parsuje HTML, ČSFD nemá veřejné API).
/// </summary>
public sealed partial class CsfdClient : IDisposable
{
    private const string BaseUrl = "https://www.csfd.cz";

    private static readonly TimeSpan MinRequestGap = TimeSpan.FromMilliseconds(1000);

    private readonly HttpClient _http;
    private readonly ILogger<CsfdClient> _logger;
    private readonly SemaphoreSlim _throttle = new(1, 1);
    private readonly ConcurrentDictionary<string, (DateTime Expires, object? Value)> _cache = new();
    private DateTime _lastRequest = DateTime.MinValue;

    /// <summary>
    /// Initializes a new instance of the <see cref="CsfdClient"/> class.
    /// </summary>
    /// <param name="logger">Logger.</param>
    public CsfdClient(ILogger<CsfdClient> logger)
    {
        _logger = logger;
        var handler = new SocketsHttpHandler
        {
            AutomaticDecompression = DecompressionMethods.All,
            AllowAutoRedirect = true,
            PooledConnectionLifetime = TimeSpan.FromMinutes(10)
        };
        _http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(20) };

        // Plugin se poctivě představuje jako automat, ne jako prohlížeč.
        var version = typeof(CsfdClient).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";
        _http.DefaultRequestHeaders.UserAgent.ParseAdd($"Jellyfin-Plugin-CSFD/{version}");
        _http.DefaultRequestHeaders.AcceptLanguage.ParseAdd("cs-CZ,cs;q=0.9");
    }

    private static TimeSpan CacheTtl => TimeSpan.FromHours(Math.Max(1, Plugin.Instance?.Configuration.CacheHours ?? 24));

    /// <summary>
    /// Hledá na ČSFD.
    /// </summary>
    /// <param name="query">Text to search.</param>
    /// <param name="series">True for the series section, false for films.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Results in ČSFD order.</returns>
    public async Task<IReadOnlyList<CsfdSearchResult>> SearchAsync(string query, bool series, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return Array.Empty<CsfdSearchResult>();
        }

        var cacheKey = $"search:{(series ? "s" : "f")}:{query.Trim().ToLowerInvariant()}";
        if (TryGetCached(cacheKey, out IReadOnlyList<CsfdSearchResult>? cached))
        {
            return cached!;
        }

        var html = await GetStringAsync($"{BaseUrl}/hledat/?q={Uri.EscapeDataString(query.Trim())}", cancellationToken).ConfigureAwait(false);
        var results = html is null ? Array.Empty<CsfdSearchResult>() : ParseSearch(html, series);
        SetCached(cacheKey, results, html is null);
        return results;
    }

    /// <summary>
    /// Načte detail filmu/seriálu.
    /// </summary>
    /// <param name="csfdId">Numeric ČSFD ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Film or null when not found.</returns>
    public async Task<CsfdFilm?> GetFilmAsync(string csfdId, CancellationToken cancellationToken)
    {
        csfdId = NormalizeId(csfdId) ?? string.Empty;
        if (csfdId.Length == 0)
        {
            return null;
        }

        var cacheKey = "film:" + csfdId;
        if (TryGetCached(cacheKey, out CsfdFilm? cached))
        {
            return cached;
        }

        var html = await GetStringAsync(Plugin.GetCsfdUrl(csfdId), cancellationToken).ConfigureAwait(false);
        var film = html is null ? null : ParseFilm(csfdId, html);
        SetCached(cacheKey, film, film is null);
        return film;
    }

    /// <summary>
    /// Najde nejlepší shodu podle názvů a roku.
    /// </summary>
    /// <param name="titles">Candidate titles (e.g. name, original title).</param>
    /// <param name="year">Production year, if known.</param>
    /// <param name="series">Whether we are looking for a series.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Best match or null.</returns>
    public async Task<CsfdSearchResult?> FindBestMatchAsync(IEnumerable<string?> titles, int? year, bool series, CancellationToken cancellationToken)
    {
        var distinct = titles
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .Select(t => t!.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        CsfdSearchResult? best = null;
        var bestScore = int.MinValue;

        foreach (var title in distinct)
        {
            var results = await SearchAsync(title, series, cancellationToken).ConfigureAwait(false);
            for (var i = 0; i < results.Count; i++)
            {
                var score = Score(results[i], distinct, year, i);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = results[i];
                }
            }

            // Jistá shoda (název + rok) – dál nehledáme, šetříme ČSFD.
            if (bestScore >= 100)
            {
                break;
            }
        }

        // Bez shody názvu bereme výsledek jen tehdy, když sedí aspoň rok.
        return bestScore >= 40 ? best : null;
    }

    /// <summary>
    /// Vytáhne numerické ID z ID nebo z URL ČSFD.
    /// </summary>
    /// <param name="value">ID, "9499-matrix" or a full URL.</param>
    /// <returns>Numeric ID or null.</returns>
    public static string? NormalizeId(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var m = IdRegex().Match(value);
        return m.Success ? m.Groups["id"].Value : null;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _http.Dispose();
        _throttle.Dispose();
    }

    internal static IReadOnlyList<CsfdSearchResult> ParseSearch(string html, bool series)
    {
        var section = ExtractSection(html, series ? "series" : "films");
        if (section is null)
        {
            return Array.Empty<CsfdSearchResult>();
        }

        var list = new List<CsfdSearchResult>();
        foreach (Match m in SearchItemRegex().Matches(section))
        {
            var path = m.Groups["path"].Value;
            if (path.Contains('/', StringComparison.Ordinal))
            {
                continue; // epizoda / série – cesta "serial/epizoda"
            }

            var id = NormalizeId(path);
            if (id is null)
            {
                continue;
            }

            int? year = null;
            string? kind = null;
            foreach (Match info in InfoRegex().Matches(m.Groups["info"].Value))
            {
                var text = WebUtility.HtmlDecode(info.Groups[1].Value).Trim();
                if (year is null && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var y))
                {
                    year = y;
                }
                else if (kind is null)
                {
                    kind = text;
                }
            }

            if (kind is "epizoda" or "série")
            {
                continue;
            }

            if (series && kind is not null && kind != "seriál")
            {
                continue;
            }

            var alt = m.Groups["alt"].Success ? WebUtility.HtmlDecode(m.Groups["alt"].Value).Trim() : null;
            list.Add(new CsfdSearchResult(id, WebUtility.HtmlDecode(m.Groups["title"].Value).Trim(), alt, year, kind));
        }

        return list;
    }

    internal static CsfdFilm? ParseFilm(string id, string html)
    {
        string? title = null;
        int? year = null;
        int? rating = null;
        int? count = null;

        foreach (Match m in JsonLdRegex().Matches(html))
        {
            try
            {
                using var doc = JsonDocument.Parse(m.Groups[1].Value);
                var root = doc.RootElement;
                if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("@type", out var type)
                    || type.GetString() is not ("Movie" or "TVSeries" or "TVSeason" or "TVEpisode"))
                {
                    continue;
                }

                if (root.TryGetProperty("name", out var name))
                {
                    title = WebUtility.HtmlDecode(name.GetString());
                }

                if (root.TryGetProperty("dateCreated", out var dc) && dc.ValueKind == JsonValueKind.String
                    && dc.GetString() is { Length: >= 4 } dateText
                    && int.TryParse(dateText.AsSpan(0, 4), NumberStyles.None, CultureInfo.InvariantCulture, out var y))
                {
                    year = y;
                }

                if (root.TryGetProperty("aggregateRating", out var agg) && agg.ValueKind == JsonValueKind.Object)
                {
                    if (agg.TryGetProperty("ratingValue", out var rv) && rv.TryGetDouble(out var r))
                    {
                        rating = (int)Math.Round(r, MidpointRounding.AwayFromZero);
                    }

                    if (agg.TryGetProperty("ratingCount", out var rc) && rc.TryGetInt32(out var c))
                    {
                        count = c;
                    }
                }

                break;
            }
            catch (JsonException)
            {
                // zkusíme další blok / fallback
            }
        }

        if (rating is null)
        {
            var avg = RatingAverageRegex().Match(html);
            if (avg.Success)
            {
                rating = int.Parse(avg.Groups[1].Value, CultureInfo.InvariantCulture);
            }
        }

        if (title is null)
        {
            var og = OgTitleRegex().Match(html);
            if (!og.Success)
            {
                return null;
            }

            title = WebUtility.HtmlDecode(og.Groups[1].Value);
        }

        return new CsfdFilm(id, title, year, rating is >= 0 and <= 100 ? rating : null, count);
    }

    internal static string Normalize(string? s)
    {
        if (string.IsNullOrEmpty(s))
        {
            return string.Empty;
        }

        var decomposed = s.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        foreach (var ch in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (char.IsLetterOrDigit(ch))
            {
                sb.Append(char.ToLowerInvariant(ch));
            }
        }

        return sb.ToString();
    }

    private static int Score(CsfdSearchResult r, IReadOnlyList<string> titles, int? year, int position)
    {
        var score = 0;
        var names = new[] { Normalize(r.Title), Normalize(r.AlternativeTitle) };
        var wanted = titles.Select(Normalize).ToList();

        if (names.Any(n => n.Length > 0 && wanted.Contains(n)))
        {
            score += 60;
        }
        else if (names.Any(n => n.Length > 0 && wanted.Any(w => w.Length > 3 && (n.StartsWith(w, StringComparison.Ordinal) || w.StartsWith(n, StringComparison.Ordinal)))))
        {
            score += 20;
        }

        if (year.HasValue && r.Year.HasValue)
        {
            var diff = Math.Abs(year.Value - r.Year.Value);
            score += diff switch
            {
                0 => 40,
                1 => 25,
                _ => -100
            };
        }

        // Druh "TV film", "divadelní záznam"… je méně pravděpodobný než běžný film.
        if (r.Kind is not null && r.Kind != "seriál")
        {
            score -= 10;
        }

        return score - position; // ČSFD řadí podle popularity
    }

    private static string? ExtractSection(string html, string name)
    {
        var marker = $"data-search-results=\"{name}\"";
        var start = html.IndexOf(marker, StringComparison.Ordinal);
        if (start < 0)
        {
            return null;
        }

        var end = html.IndexOf("data-search-results=\"", start + marker.Length, StringComparison.Ordinal);
        return end < 0 ? html[start..] : html[start..end];
    }

    private async Task<string?> GetStringAsync(string url, CancellationToken cancellationToken)
    {
        await _throttle.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var wait = _lastRequest + MinRequestGap - DateTime.UtcNow;
            if (wait > TimeSpan.Zero)
            {
                await Task.Delay(wait, cancellationToken).ConfigureAwait(false);
            }

            using var response = await _http.GetAsync(url, cancellationToken).ConfigureAwait(false);
            _lastRequest = DateTime.UtcNow;

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return null;
            }

            response.EnsureSuccessStatusCode();
            var html = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

            if (html.Contains("anubis", StringComparison.OrdinalIgnoreCase) && html.Length < 20000)
            {
                _logger.LogWarning("ČSFD vrátilo ochranu proti botům místo stránky {Url}; plugin ji neobchází.", url);
                return null;
            }

            return html;
        }
        catch (Exception ex) when (ex is HttpRequestException
            || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested)) // časový limit
        {
            _logger.LogWarning(ex, "Požadavek na ČSFD selhal: {Url}", url);
            return null;
        }
        finally
        {
            _throttle.Release();
        }
    }

    private bool TryGetCached<T>(string key, out T? value)
    {
        if (_cache.TryGetValue(key, out var entry) && entry.Expires > DateTime.UtcNow)
        {
            value = (T?)entry.Value;
            return true;
        }

        value = default;
        return false;
    }

    // Neúspěch (výpadek, ochranná stránka) si pamatujeme jen krátce, ať se hodnocení brzy zkusí znovu.
    private void SetCached(string key, object? value, bool failed)
        => _cache[key] = (DateTime.UtcNow + (failed ? TimeSpan.FromMinutes(5) : CacheTtl), value);

    [GeneratedRegex(@"(?:^|/film/|^\s*)(?<id>\d+)(?:-[^/]*)?(?:/|$)")]
    private static partial Regex IdRegex();

    [GeneratedRegex(@"<a href=""/film/(?<path>[^""]+?)/prehled/""\s+class=""film-title-name"">(?<title>[^<]*)</a>\s*<span class=""film-title-info"">(?<info>(?:<span class=""info"">[^<]*</span>\s*)*)</span>(?:\s*</h3>\s*<p class=""search-name"">\((?<alt>[^<]*)\)</p>)?", RegexOptions.Singleline)]
    private static partial Regex SearchItemRegex();

    [GeneratedRegex(@"<span class=""info"">\(?([^<()]*)\)?</span>")]
    private static partial Regex InfoRegex();

    [GeneratedRegex(@"<script type=""application/ld\+json"">(.*?)</script>", RegexOptions.Singleline)]
    private static partial Regex JsonLdRegex();

    [GeneratedRegex(@"class=""film-rating-average[^""]*"">\s*(\d{1,3})\s*%")]
    private static partial Regex RatingAverageRegex();

    [GeneratedRegex(@"<meta property=""og:title"" content=""([^""]*)""")]
    private static partial Regex OgTitleRegex();
}
