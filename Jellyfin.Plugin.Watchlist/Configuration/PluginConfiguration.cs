using System;
using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.Watchlist.Configuration
{
    /// <summary>
    /// Plugin configuration.
    /// </summary>
    public class PluginConfiguration : BasePluginConfiguration
    {
        private int _refreshIntervalHours = 24;

        /// <summary>
        /// Gets or sets the name of the target library that virtual series are added to.
        /// Must be an existing "Shows" (tvshows) library.
        /// </summary>
        public string TargetLibraryName { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the TMDb API key (v3) used by the plugin's own missing-episode fetcher.
        /// </summary>
        public string TmdbApiKey { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets a value indicating whether search also queries the installed Jellyfin
        /// metadata providers (KinoPoisk, OMDb, etc.) in addition to TMDb.
        /// </summary>
        public bool SearchInstalledProviders { get; set; }

        /// <summary>
        /// Gets or sets how often, in hours, the refresh scheduled task re-scans added virtual series.
        /// Minimum one hour.
        /// </summary>
        public int RefreshIntervalHours
        {
            get => _refreshIntervalHours;
            set => _refreshIntervalHours = value < 1 ? 1 : value;
        }

        /// <summary>
        /// Gets or sets the physical folder paths of the series created by this plugin.
        /// Used for the managed list, manual removal and the periodic refresh task.
        /// </summary>
        public string[] AddedFolders { get; set; } = Array.Empty<string>();

        /// <summary>
        /// Gets or sets the tags the plugin keeps applied to each tracked series, keyed by folder path.
        /// Tags are applied to <c>Series.Tags</c> once the item exists and re-applied after refreshes.
        /// </summary>
        public TagEntry[] SeriesTags { get; set; } = Array.Empty<TagEntry>();

        /// <summary>
        /// Gets or sets the tags pre-filled in the add form and used as a fallback when a series is
        /// added without any explicit tags (e.g. an external caller that omits them).
        /// </summary>
        public string[] DefaultTags { get; set; } = Array.Empty<string>();
    }
}
