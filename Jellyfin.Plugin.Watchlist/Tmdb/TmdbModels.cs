using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Jellyfin.Plugin.Watchlist.Tmdb
{
    /// <summary>
    /// TMDb tv search response.
    /// </summary>
    public class TmdbSearchResponse
    {
        /// <summary>
        /// Gets or sets the results.
        /// </summary>
        [JsonPropertyName("results")]
        public IReadOnlyList<TmdbSeriesBrief> Results { get; set; } = new List<TmdbSeriesBrief>();
    }

    /// <summary>
    /// A TMDb tv series as returned by search.
    /// </summary>
    public class TmdbSeriesBrief
    {
        /// <summary>
        /// Gets or sets the TMDb id.
        /// </summary>
        [JsonPropertyName("id")]
        public int Id { get; set; }

        /// <summary>
        /// Gets or sets the localized name.
        /// </summary>
        [JsonPropertyName("name")]
        public string? Name { get; set; }

        /// <summary>
        /// Gets or sets the original-language name.
        /// </summary>
        [JsonPropertyName("original_name")]
        public string? OriginalName { get; set; }

        /// <summary>
        /// Gets or sets the first air date (yyyy-MM-dd).
        /// </summary>
        [JsonPropertyName("first_air_date")]
        public string? FirstAirDate { get; set; }

        /// <summary>
        /// Gets or sets the poster path.
        /// </summary>
        [JsonPropertyName("poster_path")]
        public string? PosterPath { get; set; }

        /// <summary>
        /// Gets or sets the overview.
        /// </summary>
        [JsonPropertyName("overview")]
        public string? Overview { get; set; }
    }

    /// <summary>
    /// Full TMDb tv series detail.
    /// </summary>
    public class TmdbSeriesDetail
    {
        /// <summary>
        /// Gets or sets the TMDb id.
        /// </summary>
        [JsonPropertyName("id")]
        public int Id { get; set; }

        /// <summary>
        /// Gets or sets the localized name.
        /// </summary>
        [JsonPropertyName("name")]
        public string? Name { get; set; }

        /// <summary>
        /// Gets or sets the seasons.
        /// </summary>
        [JsonPropertyName("seasons")]
        public IReadOnlyList<TmdbSeasonBrief> Seasons { get; set; } = new List<TmdbSeasonBrief>();
    }

    /// <summary>
    /// A TMDb season summary.
    /// </summary>
    public class TmdbSeasonBrief
    {
        /// <summary>
        /// Gets or sets the TMDb season id.
        /// </summary>
        [JsonPropertyName("id")]
        public int Id { get; set; }

        /// <summary>
        /// Gets or sets the season number.
        /// </summary>
        [JsonPropertyName("season_number")]
        public int SeasonNumber { get; set; }

        /// <summary>
        /// Gets or sets the episode count.
        /// </summary>
        [JsonPropertyName("episode_count")]
        public int EpisodeCount { get; set; }

        /// <summary>
        /// Gets or sets the season name.
        /// </summary>
        [JsonPropertyName("name")]
        public string? Name { get; set; }

        /// <summary>
        /// Gets or sets the season overview.
        /// </summary>
        [JsonPropertyName("overview")]
        public string? Overview { get; set; }

        /// <summary>
        /// Gets or sets the air date (yyyy-MM-dd).
        /// </summary>
        [JsonPropertyName("air_date")]
        public string? AirDate { get; set; }

        /// <summary>
        /// Gets or sets the poster path.
        /// </summary>
        [JsonPropertyName("poster_path")]
        public string? PosterPath { get; set; }
    }

    /// <summary>
    /// A TMDb season with its episodes.
    /// </summary>
    public class TmdbSeasonDetail
    {
        /// <summary>
        /// Gets or sets the season number.
        /// </summary>
        [JsonPropertyName("season_number")]
        public int SeasonNumber { get; set; }

        /// <summary>
        /// Gets or sets the season name.
        /// </summary>
        [JsonPropertyName("name")]
        public string? Name { get; set; }

        /// <summary>
        /// Gets or sets the episodes.
        /// </summary>
        [JsonPropertyName("episodes")]
        public IReadOnlyList<TmdbEpisode> Episodes { get; set; } = new List<TmdbEpisode>();
    }

    /// <summary>
    /// A TMDb episode.
    /// </summary>
    public class TmdbEpisode
    {
        /// <summary>
        /// Gets or sets the TMDb episode id.
        /// </summary>
        [JsonPropertyName("id")]
        public int Id { get; set; }

        /// <summary>
        /// Gets or sets the episode number.
        /// </summary>
        [JsonPropertyName("episode_number")]
        public int EpisodeNumber { get; set; }

        /// <summary>
        /// Gets or sets the season number.
        /// </summary>
        [JsonPropertyName("season_number")]
        public int SeasonNumber { get; set; }

        /// <summary>
        /// Gets or sets the episode name.
        /// </summary>
        [JsonPropertyName("name")]
        public string? Name { get; set; }

        /// <summary>
        /// Gets or sets the overview.
        /// </summary>
        [JsonPropertyName("overview")]
        public string? Overview { get; set; }

        /// <summary>
        /// Gets or sets the air date (yyyy-MM-dd).
        /// </summary>
        [JsonPropertyName("air_date")]
        public string? AirDate { get; set; }

        /// <summary>
        /// Gets or sets the TMDb community rating (0-10).
        /// </summary>
        [JsonPropertyName("vote_average")]
        public float VoteAverage { get; set; }

        /// <summary>
        /// Gets or sets the runtime in minutes.
        /// </summary>
        [JsonPropertyName("runtime")]
        public int? Runtime { get; set; }
    }
}
