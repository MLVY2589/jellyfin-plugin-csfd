using System.Net.Mime;
using System.Reflection;
using Jellyfin.Plugin.Csfd.Api;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Csfd.Web;

/// <summary>
/// Hodnocení ČSFD pro webový odznak.
/// </summary>
/// <param name="CsfdId">ČSFD ID.</param>
/// <param name="Url">Link to ČSFD.</param>
/// <param name="Rating">Rating 0–100 or null.</param>
/// <param name="RatingCount">Number of ratings.</param>
/// <param name="HideCriticRating">Whether the client should hide the critic rating (it duplicates ČSFD).</param>
/// <param name="ReplaceMediaBarRating">Whether the Media Bar plugin should show ČSFD instead of the critic rating.</param>
public sealed record CsfdRatingDto(string CsfdId, string Url, int? Rating, int? RatingCount, bool HideCriticRating, bool ReplaceMediaBarRating);

/// <summary>
/// API pluginu ČSFD.
/// </summary>
[ApiController]
[Route("Csfd")]
public class CsfdController : ControllerBase
{
    private readonly ILibraryManager _libraryManager;
    private readonly CsfdClient _client;
    private readonly ILogger<CsfdController> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="CsfdController"/> class.
    /// </summary>
    /// <param name="libraryManager">Library manager.</param>
    /// <param name="client">ČSFD client.</param>
    /// <param name="logger">Logger.</param>
    public CsfdController(ILibraryManager libraryManager, CsfdClient client, ILogger<CsfdController> logger)
    {
        _libraryManager = libraryManager;
        _client = client;
        _logger = logger;
    }

    /// <summary>
    /// Klientský skript s odznakem.
    /// </summary>
    /// <returns>JavaScript.</returns>
    [HttpGet("ClientScript")]
    [AllowAnonymous]
    [Produces("application/javascript")]
    public ActionResult GetClientScript()
    {
        var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(typeof(Plugin).Namespace + ".Web.csfd.js");
        if (stream is null)
        {
            return NotFound();
        }

        Response.Headers.CacheControl = "public, max-age=3600";
        return File(stream, "application/javascript; charset=utf-8");
    }

    /// <summary>
    /// Hodnocení ČSFD pro položku knihovny.
    /// </summary>
    /// <param name="itemId">Item id.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Rating info, or 204 when the item has no ČSFD match.</returns>
    [HttpGet("Items/{itemId}")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CsfdRatingDto>> GetItemRating([FromRoute] Guid itemId, CancellationToken cancellationToken)
    {
        var config = Plugin.Instance!.Configuration;
        var item = GetItemForCurrentUser(itemId);
        if (item is null)
        {
            return NotFound();
        }

        if (item is not Movie && !(item is Series && config.EnableForSeries))
        {
            return NoContent();
        }

        var id = CsfdClient.NormalizeId(item.GetProviderId(Plugin.ProviderKey));
        if (id is null && config.LiveLookup)
        {
            var match = await _client.FindBestMatchAsync(new[] { item.Name, item.OriginalTitle }, item.ProductionYear, item is Series, cancellationToken).ConfigureAwait(false);
            if (match is not null)
            {
                id = match.Id;
                try
                {
                    item.SetProviderId(Plugin.ProviderKey, id);
                    await _libraryManager.UpdateItemAsync(item, item.GetParent(), ItemUpdateType.MetadataEdit, cancellationToken).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "ČSFD: nepodařilo se uložit ID k položce {Name}", item.Name);
                }
            }
        }

        if (id is null)
        {
            return NoContent();
        }

        var film = await _client.GetFilmAsync(id, cancellationToken).ConfigureAwait(false);
        var rating = film?.Rating;
        var hide = config.HideDuplicateCriticRating && rating.HasValue && item.CriticRating.HasValue
                   && Math.Abs(item.CriticRating.Value - rating.Value) < 0.5f;

        return new CsfdRatingDto(id, Plugin.GetCsfdUrl(id), rating, film?.RatingCount, hide, config.ReplaceMediaBarRating);
    }

    private BaseItem? GetItemForCurrentUser(Guid itemId)
    {
        var claim = User.FindFirst("Jellyfin-UserId")?.Value;
        if (Guid.TryParse(claim, out var userId) && userId != Guid.Empty)
        {
            return _libraryManager.GetItemById<BaseItem>(itemId, userId);
        }

        return null;
    }
}
