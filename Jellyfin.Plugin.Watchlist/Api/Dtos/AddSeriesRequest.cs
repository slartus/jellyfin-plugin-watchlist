using System;
using System.Collections.Generic;

namespace Jellyfin.Plugin.Watchlist.Api.Dtos
{
    /// <summary>
    /// Request body describing the series to add as a virtual item.
    /// </summary>
    public class AddSeriesRequest
    {
        /// <summary>
        /// Gets or sets the series name.
        /// </summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the production year.
        /// </summary>
        public int? ProductionYear { get; set; }

        /// <summary>
        /// Gets or sets the external provider ids (e.g. Tvdb, Tmdb, Imdb) to seed the series with.
        /// </summary>
        public Dictionary<string, string> ProviderIds { get; set; } = new Dictionary<string, string>();

        /// <summary>
        /// Gets or sets the tags to keep applied to the series (used only to separate the added
        /// series into filterable groups; they do not affect episode population).
        /// </summary>
        public string[] Tags { get; set; } = Array.Empty<string>();
    }
}
