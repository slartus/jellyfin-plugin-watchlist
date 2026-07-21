using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Watchlist.Tmdb
{
    /// <summary>
    /// Minimal TMDb v3 API client used by the plugin's own missing-episode fetcher.
    /// </summary>
    public class TmdbClient
    {
        private const string BaseUrl = "https://api.themoviedb.org/3";

        /// <summary>
        /// The base url for TMDb poster images (append a poster path).
        /// </summary>
        public const string PosterBaseUrl = "https://image.tmdb.org/t/p/w342";

        private const string NamedHttpClient = "Default";

        private static readonly JsonSerializerOptions _jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);

        private readonly IHttpClientFactory _httpClientFactory;
        private readonly ILogger<TmdbClient> _logger;

        /// <summary>
        /// Initializes a new instance of the <see cref="TmdbClient"/> class.
        /// </summary>
        /// <param name="httpClientFactory">The http client factory.</param>
        /// <param name="logger">The logger.</param>
        public TmdbClient(IHttpClientFactory httpClientFactory, ILogger<TmdbClient> logger)
        {
            _httpClientFactory = httpClientFactory;
            _logger = logger;
        }

        /// <summary>
        /// Gets a value indicating whether an API key is configured.
        /// </summary>
        public static bool HasApiKey =>
            !string.IsNullOrWhiteSpace(Plugin.Instance?.Configuration.TmdbApiKey);

        /// <summary>
        /// Searches TMDb for tv series.
        /// </summary>
        /// <param name="query">The query.</param>
        /// <param name="language">The metadata language (e.g. "ru-RU").</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The search results.</returns>
        public async Task<IReadOnlyList<TmdbSeriesBrief>> SearchSeriesAsync(string query, string language, CancellationToken cancellationToken)
        {
            var url = string.Concat(
                BaseUrl,
                "/search/tv?language=",
                Uri.EscapeDataString(language),
                "&query=",
                Uri.EscapeDataString(query));

            var response = await GetAsync<TmdbSearchResponse>(url, cancellationToken).ConfigureAwait(false);
            return response?.Results ?? Array.Empty<TmdbSeriesBrief>();
        }

        /// <summary>
        /// Gets the full series detail (including season list).
        /// </summary>
        /// <param name="tmdbId">The TMDb id.</param>
        /// <param name="language">The metadata language.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The series detail or null.</returns>
        public Task<TmdbSeriesDetail?> GetSeriesAsync(int tmdbId, string language, CancellationToken cancellationToken)
        {
            var url = string.Concat(
                BaseUrl,
                "/tv/",
                tmdbId.ToString(CultureInfo.InvariantCulture),
                "?language=",
                Uri.EscapeDataString(language));
            return GetAsync<TmdbSeriesDetail>(url, cancellationToken);
        }

        /// <summary>
        /// Gets a season with its episodes.
        /// </summary>
        /// <param name="tmdbId">The TMDb series id.</param>
        /// <param name="seasonNumber">The season number.</param>
        /// <param name="language">The metadata language.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The season detail or null.</returns>
        public Task<TmdbSeasonDetail?> GetSeasonAsync(int tmdbId, int seasonNumber, string language, CancellationToken cancellationToken)
        {
            var url = string.Concat(
                BaseUrl,
                "/tv/",
                tmdbId.ToString(CultureInfo.InvariantCulture),
                "/season/",
                seasonNumber.ToString(CultureInfo.InvariantCulture),
                "?language=",
                Uri.EscapeDataString(language));
            return GetAsync<TmdbSeasonDetail>(url, cancellationToken);
        }

        /// <summary>
        /// Gets the external ids (IMDb, TheTVDB) for a series.
        /// </summary>
        /// <param name="tmdbId">The TMDb series id.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The external ids or null.</returns>
        public Task<TmdbExternalIds?> GetExternalIdsAsync(int tmdbId, CancellationToken cancellationToken)
        {
            var url = string.Concat(
                BaseUrl,
                "/tv/",
                tmdbId.ToString(CultureInfo.InvariantCulture),
                "/external_ids");
            return GetAsync<TmdbExternalIds>(url, cancellationToken);
        }

        private async Task<T?> GetAsync<T>(string url, CancellationToken cancellationToken)
            where T : class
        {
            var apiKey = Plugin.Instance?.Configuration.TmdbApiKey;
            if (string.IsNullOrWhiteSpace(apiKey))
            {
                _logger.LogWarning("TMDb API key is not configured.");
                return null;
            }

            var separator = url.Contains('?', StringComparison.Ordinal) ? "&" : "?";
            var requestUrl = string.Concat(url, separator, "api_key=", apiKey);

            try
            {
                var client = _httpClientFactory.CreateClient(NamedHttpClient);
                using var response = await client.GetAsync(new Uri(requestUrl), cancellationToken).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogWarning("TMDb request failed with status {Status}", (int)response.StatusCode);
                    return null;
                }

                await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
                return await JsonSerializer.DeserializeAsync<T>(stream, _jsonOptions, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "TMDb request errored");
                return null;
            }
        }
    }
}
