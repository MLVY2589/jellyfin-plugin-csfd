using Jellyfin.Plugin.Csfd.Api;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Entities;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Csfd.Providers;

/// <summary>
/// Doplní k položce ČSFD ID a hodnocení.
/// Záměrně jde o <see cref="ICustomMetadataProvider{TItemType}"/>, ne o vzdálený zdroj metadat: běží až po
/// TheMovieDb/OMDb nad hotovou položkou, takže jejich názvy, popisy, ID ani obrázky neovlivní, a nenabízí se
/// v dialogu „Identifikovat“ (výběr výsledku ČSFD by tam smazal TMDB/IMDb ID, a tím i obrázky).
/// </summary>
public class CsfdMetadataProvider : ICustomMetadataProvider<Movie>, ICustomMetadataProvider<Series>
{
    private readonly CsfdClient _client;
    private readonly ILogger<CsfdMetadataProvider> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="CsfdMetadataProvider"/> class.
    /// </summary>
    /// <param name="client">ČSFD client.</param>
    /// <param name="logger">Logger.</param>
    public CsfdMetadataProvider(CsfdClient client, ILogger<CsfdMetadataProvider> logger)
    {
        _client = client;
        _logger = logger;
    }

    /// <inheritdoc />
    public string Name => Plugin.ProviderName;

    /// <inheritdoc />
    public Task<ItemUpdateType> FetchAsync(Movie item, MetadataRefreshOptions options, CancellationToken cancellationToken)
        => UpdateAsync(item, false, cancellationToken);

    /// <inheritdoc />
    public Task<ItemUpdateType> FetchAsync(Series item, MetadataRefreshOptions options, CancellationToken cancellationToken)
        => Plugin.Instance?.Configuration.EnableForSeries ?? true
            ? UpdateAsync(item, true, cancellationToken)
            : Task.FromResult(ItemUpdateType.None);

    private async Task<ItemUpdateType> UpdateAsync(BaseItem item, bool series, CancellationToken cancellationToken)
    {
        var changed = false;
        try
        {
            var id = CsfdClient.NormalizeId(item.GetProviderId(Plugin.ProviderKey));
            if (id is null)
            {
                var match = await _client.FindBestMatchAsync(new[] { item.Name, item.OriginalTitle }, item.ProductionYear, series, cancellationToken).ConfigureAwait(false);
                if (match is null)
                {
                    _logger.LogInformation("ČSFD: {Name} ({Year}) nenalezeno", item.Name, item.ProductionYear);
                    return ItemUpdateType.None;
                }

                id = match.Id;
                item.SetProviderId(Plugin.ProviderKey, id);
                changed = true;
            }

            if (Plugin.Instance?.Configuration.SetCriticRating ?? true)
            {
                var film = await _client.GetFilmAsync(id, cancellationToken).ConfigureAwait(false);
                if (film?.Rating is int rating && item.CriticRating != rating)
                {
                    item.CriticRating = rating;
                    changed = true;
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Výpadek ČSFD nesmí ovlivnit metadata z ostatních zdrojů.
            _logger.LogWarning(ex, "ČSFD: nepodařilo se doplnit {Name}", item.Name);
        }

        return changed ? ItemUpdateType.MetadataDownload : ItemUpdateType.None;
    }
}
