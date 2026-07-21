using System;

namespace Jellyfin.Plugin.Watchlist.Configuration
{
    /// <summary>
    /// Persisted association between a tracked series folder and the tags the plugin should keep
    /// applied to that series. Stored in the plugin configuration so tags survive restarts and can
    /// be re-applied after a metadata refresh clears them.
    /// </summary>
    public class TagEntry
    {
        /// <summary>
        /// Gets or sets the physical folder path of the series this entry describes.
        /// </summary>
        public string Path { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the tags to keep applied to the series.
        /// </summary>
        public string[] Tags { get; set; } = Array.Empty<string>();
    }
}
