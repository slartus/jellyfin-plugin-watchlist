using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data.Events;
using Jellyfin.Plugin.Watchlist.Tmdb;
using MediaBrowser.Controller.BaseItemManager;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Entities;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Watchlist.Providers
{
    /// <summary>
    /// The plugin's own "missing episode" fetcher. When enabled for a library, it populates virtual
    /// seasons and episodes (with air dates) for a series from TMDb, mirroring the role of TheTVDB's
    /// Missing Episode Fetcher but sourcing data from TMDb.
    /// </summary>
    public class WatchlistMissingEpisodeProvider : IHostedService
    {
        private readonly IProviderManager _providerManager;
        private readonly ILibraryManager _libraryManager;
        private readonly IBaseItemManager _baseItemManager;
        private readonly TmdbClient _tmdbClient;
        private readonly ILogger<WatchlistMissingEpisodeProvider> _logger;

        /// <summary>
        /// Initializes a new instance of the <see cref="WatchlistMissingEpisodeProvider"/> class.
        /// </summary>
        /// <param name="providerManager">The provider manager.</param>
        /// <param name="libraryManager">The library manager.</param>
        /// <param name="baseItemManager">The base item manager.</param>
        /// <param name="tmdbClient">The TMDb client.</param>
        /// <param name="logger">The logger.</param>
        public WatchlistMissingEpisodeProvider(
            IProviderManager providerManager,
            ILibraryManager libraryManager,
            IBaseItemManager baseItemManager,
            TmdbClient tmdbClient,
            ILogger<WatchlistMissingEpisodeProvider> logger)
        {
            _providerManager = providerManager;
            _libraryManager = libraryManager;
            _baseItemManager = baseItemManager;
            _tmdbClient = tmdbClient;
            _logger = logger;
        }

        /// <inheritdoc />
        public Task StartAsync(CancellationToken cancellationToken)
        {
            _providerManager.RefreshCompleted += OnRefreshComplete;
            _libraryManager.ItemAdded += OnItemAdded;
            return Task.CompletedTask;
        }

        /// <inheritdoc />
        public Task StopAsync(CancellationToken cancellationToken)
        {
            _providerManager.RefreshCompleted -= OnRefreshComplete;
            _libraryManager.ItemAdded -= OnItemAdded;
            return Task.CompletedTask;
        }

        private void OnItemAdded(object? sender, ItemChangeEventArgs eventArgs)
        {
            var item = eventArgs.Item;
            if (item.IsVirtualItem)
            {
                return;
            }

            var series = item switch
            {
                Series s => s,
                Episode e => e.Series,
                _ => null
            };

            if (series is null || !IsEnabledForLibrary(series))
            {
                return;
            }

            try
            {
                HandleSeriesAsync(series, CancellationToken.None).GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to populate episodes for {SeriesName}", series.Name);
            }
        }

        private void OnRefreshComplete(object? sender, GenericEventArgs<MediaBrowser.Controller.Entities.BaseItem> eventArgs)
        {
            if (eventArgs.Argument is not Series series)
            {
                return;
            }

            if (!IsEnabledForLibrary(series))
            {
                return;
            }

            try
            {
                HandleSeriesAsync(series, CancellationToken.None).GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to populate episodes for {SeriesName}", series.Name);
            }
        }

        private bool IsEnabledForLibrary(Series series)
        {
            var libraryOptions = _libraryManager.GetLibraryOptions(series);
            var typeOptions = libraryOptions.GetTypeOptions(nameof(Series));
            return _baseItemManager.IsMetadataFetcherEnabled(series, typeOptions, WatchlistMissingEpisodeStub.ProviderName);
        }

        private async Task HandleSeriesAsync(Series series, CancellationToken cancellationToken)
        {
            var tmdbIdString = series.GetProviderId(MetadataProvider.Tmdb);
            if (string.IsNullOrEmpty(tmdbIdString)
                || !int.TryParse(tmdbIdString, NumberStyles.Integer, CultureInfo.InvariantCulture, out var tmdbId))
            {
                return;
            }

            var detail = await _tmdbClient.GetSeriesAsync(tmdbId, "ru-RU", cancellationToken).ConfigureAwait(false);
            if (detail is null)
            {
                return;
            }

            var existingSeasons = series.Children.OfType<Season>().ToList();

            foreach (var tmdbSeason in detail.Seasons.Where(s => s.SeasonNumber > 0))
            {
                var season = existingSeasons.FirstOrDefault(s => s.IndexNumber == tmdbSeason.SeasonNumber)
                    ?? AddVirtualSeason(series, tmdbSeason);

                var seasonDetail = await _tmdbClient
                    .GetSeasonAsync(tmdbId, tmdbSeason.SeasonNumber, "ru-RU", cancellationToken)
                    .ConfigureAwait(false);
                if (seasonDetail is null)
                {
                    continue;
                }

                var existingNumbers = season.GetEpisodes()
                    .OfType<Episode>()
                    .Where(e => e.IndexNumber.HasValue)
                    .Select(e => e.IndexNumber!.Value)
                    .ToHashSet();

                foreach (var episode in seasonDetail.Episodes)
                {
                    if (!existingNumbers.Contains(episode.EpisodeNumber))
                    {
                        AddVirtualEpisode(series, season, episode);
                    }
                }
            }
        }

        private Season AddVirtualSeason(Series series, TmdbSeasonBrief tmdbSeason)
        {
            var seasonName = string.IsNullOrEmpty(tmdbSeason.Name)
                ? string.Concat("Season ", tmdbSeason.SeasonNumber.ToString(CultureInfo.InvariantCulture))
                : tmdbSeason.Name;

            var season = new Season
            {
                Name = seasonName,
                IndexNumber = tmdbSeason.SeasonNumber,
                Id = _libraryManager.GetNewItemId(
                    string.Concat(series.Id.ToString("N", CultureInfo.InvariantCulture), "season", tmdbSeason.SeasonNumber.ToString(CultureInfo.InvariantCulture)),
                    typeof(Season)),
                IsVirtualItem = true,
                SeriesId = series.Id,
                SeriesName = series.Name,
                SeriesPresentationUniqueKey = series.GetPresentationUniqueKey()
            };

            series.AddChild(season);
            _logger.LogDebug("Created virtual season {Season} for {Series}", season.IndexNumber, series.Name);
            return season;
        }

        private void AddVirtualEpisode(Series series, Season season, TmdbEpisode tmdbEpisode)
        {
            var idKey = string.Concat(
                series.Id.ToString("N", CultureInfo.InvariantCulture),
                "s",
                tmdbEpisode.SeasonNumber.ToString(CultureInfo.InvariantCulture),
                "e",
                tmdbEpisode.EpisodeNumber.ToString(CultureInfo.InvariantCulture));

            var episode = new Episode
            {
                Name = tmdbEpisode.Name,
                IndexNumber = tmdbEpisode.EpisodeNumber,
                ParentIndexNumber = tmdbEpisode.SeasonNumber,
                Id = _libraryManager.GetNewItemId(idKey, typeof(Episode)),
                IsVirtualItem = true,
                SeasonId = season.Id,
                SeriesId = series.Id,
                SeriesName = series.Name,
                SeasonName = season.Name,
                SeriesPresentationUniqueKey = series.GetPresentationUniqueKey(),
                Overview = tmdbEpisode.Overview
            };

            if (DateTime.TryParse(tmdbEpisode.AirDate, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var airDate))
            {
                episode.PremiereDate = airDate;
                episode.ProductionYear = airDate.Year;
            }

            if (tmdbEpisode.VoteAverage > 0)
            {
                episode.CommunityRating = tmdbEpisode.VoteAverage;
            }

            episode.PresentationUniqueKey = episode.GetPresentationUniqueKey();
            season.AddChild(episode);
        }
    }
}
