using System.Collections.Generic;

namespace Jellyfin.Plugin.Watchlist.Api.Dtos
{
    /// <summary>
    /// A single remote-search result for a series, projected for the config UI.
    /// </summary>
    public class WatchlistSearchResult
    {
        /// <summary>
        /// Gets or sets the series name.
        /// </summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the original-language name, when available.
        /// </summary>
        public string? OriginalName { get; set; }

        /// <summary>
        /// Gets or sets the production year.
        /// </summary>
        public int? ProductionYear { get; set; }

        /// <summary>
        /// Gets or sets the poster image url, if any.
        /// </summary>
        public string? ImageUrl { get; set; }

        /// <summary>
        /// Gets or sets the overview text.
        /// </summary>
        public string? Overview { get; set; }

        /// <summary>
        /// Gets or sets the name of the provider that produced this result.
        /// </summary>
        public string? SearchProviderName { get; set; }

        /// <summary>
        /// Gets or sets the external provider ids (e.g. Tvdb, Tmdb, Imdb).
        /// </summary>
        public Dictionary<string, string> ProviderIds { get; set; } = new Dictionary<string, string>();
    }
}
