using Jellyfin.Plugin.Csfd.Api;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Providers;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Csfd.Providers;

/// <summary>
/// Společná logika: najde ČSFD ID a doplní hodnocení.
/// </summary>
/// <typeparam name="TItem">Item type.</typeparam>
/// <typeparam name="TInfo">Lookup info type.</typeparam>
public abstract class CsfdMetadataProviderBase<TItem, TInfo> : IRemoteMetadataProvider<TItem, TInfo>, IHasOrder
    where TItem : BaseItem, IHasLookupInfo<TInfo>, new()
    where TInfo : ItemLookupInfo, new()
{
    private readonly CsfdClient _client;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="CsfdMetadataProviderBase{TItem, TInfo}"/> class.
    /// </summary>
    /// <param name="client">ČSFD client.</param>
    /// <param name="logger">Logger.</param>
    protected CsfdMetadataProviderBase(CsfdClient client, ILogger logger)
    {
        _client = client;
        _logger = logger;
    }

    /// <inheritdoc />
    public string Name => Plugin.ProviderName;

    /// <summary>
    /// Gets the order. Jellyfin bere u každého pole hodnotu od prvního poskytovatele, který ji vyplní.
    /// ČSFD vyplňuje jen ID a CriticRating, takže může běžet první, aniž by přebilo názvy/popisy z TMDb,
    /// a jeho hodnocení pak má přednost před Rotten Tomatoes z OMDb.
    /// (Pořadí v nastavení knihovny má přednost před touto hodnotou.)
    /// </summary>
    public int Order => -1;

    /// <summary>
    /// Gets a value indicating whether we search in the series section.
    /// </summary>
    protected abstract bool IsSeries { get; }

    /// <summary>
    /// Gets a value indicating whether the provider is enabled by configuration.
    /// </summary>
    protected virtual bool Enabled => true;

    /// <inheritdoc />
    public async Task<MetadataResult<TItem>> GetMetadata(TInfo info, CancellationToken cancellationToken)
    {
        var result = new MetadataResult<TItem>();
        if (!Enabled)
        {
            return result;
        }

        try
        {
            var id = CsfdClient.NormalizeId(info.GetProviderId(Plugin.ProviderKey));
            if (id is null)
            {
                var match = await _client.FindBestMatchAsync(new[] { info.Name, info.OriginalTitle }, info.Year, IsSeries, cancellationToken).ConfigureAwait(false);
                id = match?.Id;
                _logger.LogDebug("ČSFD: {Name} ({Year}) -> {Id}", info.Name, info.Year, id ?? "nenalezeno");
            }

            if (id is null)
            {
                return result;
            }

            var item = new TItem();
            item.SetProviderId(Plugin.ProviderKey, id);

            var film = await _client.GetFilmAsync(id, cancellationToken).ConfigureAwait(false);
            if (film?.Rating is int rating && (Plugin.Instance?.Configuration.SetCriticRating ?? true))
            {
                item.CriticRating = rating;
            }

            result.Item = item;
            result.HasMetadata = true;
            result.Provider = Plugin.ProviderName;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "ČSFD: nepodařilo se načíst metadata pro {Name}", info.Name);
        }

        return result;
    }

    /// <inheritdoc />
    public async Task<IEnumerable<RemoteSearchResult>> GetSearchResults(TInfo searchInfo, CancellationToken cancellationToken)
    {
        var results = new List<RemoteSearchResult>();
        var id = CsfdClient.NormalizeId(searchInfo.GetProviderId(Plugin.ProviderKey));
        if (id is not null)
        {
            var film = await _client.GetFilmAsync(id, cancellationToken).ConfigureAwait(false);
            if (film is not null)
            {
                results.Add(ToRemote(film.Id, film.Title, film.Year));
            }

            return results;
        }

        var found = await _client.SearchAsync(searchInfo.Name, IsSeries, cancellationToken).ConfigureAwait(false);
        results.AddRange(found
            .Where(r => searchInfo.Year is null || r.Year is null || Math.Abs(r.Year.Value - searchInfo.Year.Value) <= 1)
            .Select(r => ToRemote(r.Id, r.AlternativeTitle is null ? r.Title : $"{r.Title} ({r.AlternativeTitle})", r.Year)));
        return results;
    }

    /// <inheritdoc />
    public Task<HttpResponseMessage> GetImageResponse(string url, CancellationToken cancellationToken)
        => throw new NotSupportedException("ČSFD plugin neposkytuje obrázky.");

    private RemoteSearchResult ToRemote(string id, string title, int? year)
    {
        var r = new RemoteSearchResult
        {
            Name = title,
            ProductionYear = year,
            SearchProviderName = Plugin.ProviderName
        };
        r.SetProviderId(Plugin.ProviderKey, id);
        return r;
    }
}

/// <summary>
/// ČSFD pro filmy.
/// </summary>
public class CsfdMovieProvider : CsfdMetadataProviderBase<Movie, MovieInfo>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="CsfdMovieProvider"/> class.
    /// </summary>
    /// <param name="client">ČSFD client.</param>
    /// <param name="logger">Logger.</param>
    public CsfdMovieProvider(CsfdClient client, ILogger<CsfdMovieProvider> logger)
        : base(client, logger)
    {
    }

    /// <inheritdoc />
    protected override bool IsSeries => false;
}

/// <summary>
/// ČSFD pro seriály.
/// </summary>
public class CsfdSeriesProvider : CsfdMetadataProviderBase<Series, SeriesInfo>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="CsfdSeriesProvider"/> class.
    /// </summary>
    /// <param name="client">ČSFD client.</param>
    /// <param name="logger">Logger.</param>
    public CsfdSeriesProvider(CsfdClient client, ILogger<CsfdSeriesProvider> logger)
        : base(client, logger)
    {
    }

    /// <inheritdoc />
    protected override bool IsSeries => true;

    /// <inheritdoc />
    protected override bool Enabled => Plugin.Instance?.Configuration.EnableForSeries ?? true;
}
