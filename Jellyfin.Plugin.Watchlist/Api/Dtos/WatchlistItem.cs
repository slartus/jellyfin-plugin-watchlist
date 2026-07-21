using System;

namespace Jellyfin.Plugin.Watchlist.Api.Dtos
{
    /// <summary>
    /// A virtual series currently managed by the plugin, projected for the config UI.
    /// </summary>
    public class WatchlistItem
    {
        /// <summary>
        /// Gets or sets the Jellyfin item id ("N"-format GUID string).
        /// </summary>
        public string Id { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the series name.
        /// </summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the production year.
        /// </summary>
        public int? ProductionYear { get; set; }

        /// <summary>
        /// Gets or sets the number of seasons currently known (including virtual).
        /// </summary>
        public int SeasonCount { get; set; }

        /// <summary>
        /// Gets or sets the number of episodes currently known (including virtual).
        /// </summary>
        public int EpisodeCount { get; set; }

        /// <summary>
        /// Gets or sets a value indicating whether the underlying item still exists in the library.
        /// </summary>
        public bool Exists { get; set; }

        /// <summary>
        /// Gets or sets the tags currently applied to the series.
        /// </summary>
        public string[] Tags { get; set; } = Array.Empty<string>();
    }
}
