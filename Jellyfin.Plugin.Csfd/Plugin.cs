using Jellyfin.Plugin.Csfd.Configuration;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;

namespace Jellyfin.Plugin.Csfd;

/// <summary>
/// ČSFD plugin.
/// </summary>
public class Plugin : BasePlugin<PluginConfiguration>, IHasWebPages
{
    /// <summary>
    /// Klíč, pod kterým je ČSFD ID uloženo v ProviderIds.
    /// </summary>
    public const string ProviderKey = "Csfd";

    /// <summary>
    /// Zobrazované jméno poskytovatele.
    /// </summary>
    public const string ProviderName = "ČSFD";

    /// <summary>
    /// Initializes a new instance of the <see cref="Plugin"/> class.
    /// </summary>
    /// <param name="applicationPaths">Application paths.</param>
    /// <param name="xmlSerializer">XML serializer.</param>
    public Plugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer)
        : base(applicationPaths, xmlSerializer)
    {
        Instance = this;
    }

    /// <summary>
    /// Gets the current plugin instance.
    /// </summary>
    public static Plugin? Instance { get; private set; }

    /// <inheritdoc />
    public override string Name => "ČSFD";

    /// <inheritdoc />
    public override Guid Id => Guid.Parse("8f2c7a4e-3b1d-4c6e-9a5f-2d0e1b7c4a93");

    /// <inheritdoc />
    public override string Description => "Odkazy na ČSFD a hodnocení ČSFD (0–100 %) u filmů a seriálů.";

    /// <inheritdoc />
    public IEnumerable<PluginPageInfo> GetPages()
    {
        yield return new PluginPageInfo
        {
            Name = Name,
            EmbeddedResourcePath = GetType().Namespace + ".Configuration.configPage.html"
        };
    }

    /// <summary>
    /// Builds the public ČSFD URL of a film/series.
    /// </summary>
    /// <param name="csfdId">Numeric ČSFD ID.</param>
    /// <returns>URL.</returns>
    public static string GetCsfdUrl(string csfdId) => $"https://www.csfd.cz/film/{csfdId}/prehled/";
}
