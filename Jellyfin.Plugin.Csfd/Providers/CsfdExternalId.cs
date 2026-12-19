using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Providers;

namespace Jellyfin.Plugin.Csfd.Providers;

/// <summary>
/// ČSFD ID u filmů – objeví se v editoru metadat (pole "ČSFD Id").
/// </summary>
public class CsfdMovieExternalId : IExternalId
{
    /// <inheritdoc />
    public string ProviderName => Plugin.ProviderName;

    /// <inheritdoc />
    public string Key => Plugin.ProviderKey;

    /// <inheritdoc />
    public ExternalIdMediaType? Type => ExternalIdMediaType.Movie;

    /// <inheritdoc />
    public bool Supports(IHasProviderIds item) => item is Movie;
}

/// <summary>
/// ČSFD ID u seriálů.
/// </summary>
public class CsfdSeriesExternalId : IExternalId
{
    /// <inheritdoc />
    public string ProviderName => Plugin.ProviderName;

    /// <inheritdoc />
    public string Key => Plugin.ProviderKey;

    /// <inheritdoc />
    public ExternalIdMediaType? Type => ExternalIdMediaType.Series;

    /// <inheritdoc />
    public bool Supports(IHasProviderIds item) => item is Series && (Plugin.Instance?.Configuration.EnableForSeries ?? true);
}

/// <summary>
/// Odkaz "ČSFD" v detailu položky (vedle IMDb a TMDB).
/// </summary>
public class CsfdExternalUrlProvider : IExternalUrlProvider
{
    /// <inheritdoc />
    public string Name => Plugin.ProviderName;

    /// <inheritdoc />
    public IEnumerable<string> GetExternalUrls(BaseItem item)
    {
        if (item is Movie || (item is Series && (Plugin.Instance?.Configuration.EnableForSeries ?? true)))
        {
            var id = Api.CsfdClient.NormalizeId(item.GetProviderId(Plugin.ProviderKey));
            if (id is not null)
            {
                yield return Plugin.GetCsfdUrl(id);
            }
        }
    }
}
