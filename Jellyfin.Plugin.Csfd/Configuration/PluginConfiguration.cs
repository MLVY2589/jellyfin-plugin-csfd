using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.Csfd.Configuration;

/// <summary>
/// Nastavení pluginu ČSFD.
/// </summary>
public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>
    /// Gets or sets a value indicating whether the ČSFD rating (0–100) is stored into CriticRating.
    /// </summary>
    public bool SetCriticRating { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether series are handled too (ID, link and rating).
    /// </summary>
    public bool EnableForSeries { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether the ČSFD badge is injected into the web client
    /// (requires the File Transformation plugin).
    /// </summary>
    public bool ShowWebBadge { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether the web badge hides the Rotten Tomatoes critic rating
    /// when it holds the same value as ČSFD (i.e. it came from this plugin).
    /// </summary>
    public bool HideDuplicateCriticRating { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether the Media Bar plugin shows the ČSFD rating
    /// instead of Rotten Tomatoes.
    /// </summary>
    public bool ReplaceMediaBarRating { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether the web badge may look an item up on ČSFD live
    /// when it has no ČSFD ID yet (the found ID is saved to the item).
    /// </summary>
    public bool LiveLookup { get; set; } = true;

    /// <summary>
    /// Gets or sets how long (hours) fetched ČSFD data is cached in memory.
    /// </summary>
    public int CacheHours { get; set; } = 24;
}
