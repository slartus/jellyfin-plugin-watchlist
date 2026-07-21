using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Jellyfin.Data.Events;
using Jellyfin.Plugin.Watchlist.Services;
using Jellyfin.Plugin.Watchlist.Tmdb;
using MediaBrowser.Controller.BaseItemManager;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.IO;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Watchlist.Providers
{
    /// <summary>
    /// The plugin's own "missing episode" fetcher. When enabled for a library, it populates virtual
    /// seasons and episodes (with air dates, ratings and TMDb ids) for a series from TMDb.
    /// Series refreshes and additions are coalesced onto a single background worker so the library
    /// scan thread is never blocked on network I/O and a given series is only populated once at a time.
    /// </summary>
    public class WatchlistMissingEpisodeProvider : IHostedService, IDisposable
    {
        private const string MetadataLanguage = "ru-RU";

        private readonly IProviderManager _providerManager;
        private readonly ILibraryManager _libraryManager;
        private readonly IBaseItemManager _baseItemManager;
        private readonly IFileSystem _fileSystem;
        private readonly TmdbClient _tmdbClient;
        private readonly IVirtualSeriesManager _seriesManager;
        private readonly ILogger<WatchlistMissingEpisodeProvider> _logger;

        private readonly Channel<Guid> _queue = Channel.CreateUnbounded<Guid>(new UnboundedChannelOptions
        {
            SingleReader = true
        });

        private readonly ConcurrentDictionary<Guid, byte> _pending = new ConcurrentDictionary<Guid, byte>();
        private readonly CancellationTokenSource _stopTokenSource = new CancellationTokenSource();
        private Task? _worker;

        /// <summary>
        /// Initializes a new instance of the <see cref="WatchlistMissingEpisodeProvider"/> class.
        /// </summary>
        /// <param name="providerManager">The provider manager.</param>
        /// <param name="libraryManager">The library manager.</param>
        /// <param name="baseItemManager">The base item manager.</param>
        /// <param name="fileSystem">The file system.</param>
        /// <param name="tmdbClient">The TMDb client.</param>
        /// <param name="seriesManager">The virtual series manager used to reconcile tags.</param>
        /// <param name="logger">The logger.</param>
        public WatchlistMissingEpisodeProvider(
            IProviderManager providerManager,
            ILibraryManager libraryManager,
            IBaseItemManager baseItemManager,
            IFileSystem fileSystem,
            TmdbClient tmdbClient,
            IVirtualSeriesManager seriesManager,
            ILogger<WatchlistMissingEpisodeProvider> logger)
        {
            _providerManager = providerManager;
            _libraryManager = libraryManager;
            _baseItemManager = baseItemManager;
            _fileSystem = fileSystem;
            _tmdbClient = tmdbClient;
            _seriesManager = seriesManager;
            _logger = logger;
        }

        /// <inheritdoc />
        public Task StartAsync(CancellationToken cancellationToken)
        {
            _providerManager.RefreshCompleted += OnRefreshComplete;
            _libraryManager.ItemAdded += OnItemAdded;
            _worker = Task.Run(() => ProcessQueueAsync(_stopTokenSource.Token), CancellationToken.None);
            return Task.CompletedTask;
        }

        /// <inheritdoc />
        public async Task StopAsync(CancellationToken cancellationToken)
        {
            _providerManager.RefreshCompleted -= OnRefreshComplete;
            _libraryManager.ItemAdded -= OnItemAdded;
            _queue.Writer.TryComplete();
            await _stopTokenSource.CancelAsync().ConfigureAwait(false);

            if (_worker is not null)
            {
                try
                {
                    await _worker.ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    // expected on shutdown
                }
            }
        }

        /// <inheritdoc />
        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        /// <summary>
        /// Releases resources.
        /// </summary>
        /// <param name="disposing">Whether managed resources should be released.</param>
        protected virtual void Dispose(bool disposing)
        {
            if (disposing)
            {
                _stopTokenSource.Dispose();
            }
        }

        private void OnRefreshComplete(object? sender, GenericEventArgs<BaseItem> eventArgs)
        {
            if (eventArgs.Argument is Series series)
            {
                Enqueue(series);
            }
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

            if (series is not null)
            {
                Enqueue(series);
            }
        }

        private void Enqueue(Series series)
        {
            if (!IsEnabledForLibrary(series))
            {
                return;
            }

            // Coalesce: only queue a series that is not already waiting to be processed.
            if (_pending.TryAdd(series.Id, 0))
            {
                _queue.Writer.TryWrite(series.Id);
            }
        }

        private async Task ProcessQueueAsync(CancellationToken cancellationToken)
        {
            try
            {
                await foreach (var seriesId in _queue.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
                {
                    _pending.TryRemove(seriesId, out _);

                    if (_libraryManager.GetItemById(seriesId) is not Series series || !IsEnabledForLibrary(series))
                    {
                        continue;
                    }

                    try
                    {
                        await HandleSeriesAsync(series, cancellationToken).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, "Failed to populate episodes for {SeriesName}", series.Name);
                    }

                    try
                    {
                        await _seriesManager.ReconcileTagsAsync(series, cancellationToken).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, "Failed to reconcile tags for {SeriesName}", series.Name);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // expected on shutdown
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

            var detail = await _tmdbClient.GetSeriesAsync(tmdbId, MetadataLanguage, cancellationToken).ConfigureAwait(false);
            if (detail is null)
            {
                return;
            }

            var existingSeasons = series.Children.OfType<Season>().ToList();

            foreach (var tmdbSeason in detail.Seasons.Where(s => s.SeasonNumber > 0))
            {
                cancellationToken.ThrowIfCancellationRequested();

                var season = existingSeasons.FirstOrDefault(s => s.IndexNumber == tmdbSeason.SeasonNumber)
                    ?? AddVirtualSeason(series, tmdbSeason);

                var seasonDetail = await _tmdbClient
                    .GetSeasonAsync(tmdbId, tmdbSeason.SeasonNumber, MetadataLanguage, cancellationToken)
                    .ConfigureAwait(false);
                if (seasonDetail is null)
                {
                    continue;
                }

                var existingByNumber = season.GetEpisodes()
                    .OfType<Episode>()
                    .Where(e => e.IndexNumber.HasValue)
                    .GroupBy(e => e.IndexNumber!.Value)
                    .ToDictionary(g => g.Key, g => g.First());

                foreach (var tmdbEpisode in seasonDetail.Episodes)
                {
                    existingByNumber.TryGetValue(tmdbEpisode.EpisodeNumber, out var existing);
                    await UpsertEpisodeAsync(series, season, tmdbEpisode, existing, cancellationToken).ConfigureAwait(false);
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
                Overview = tmdbSeason.Overview,
                SeriesId = series.Id,
                SeriesName = series.Name,
                SeriesPresentationUniqueKey = series.GetPresentationUniqueKey()
            };

            if (tmdbSeason.Id > 0)
            {
                season.SetProviderId(MetadataProvider.Tmdb, tmdbSeason.Id.ToString(CultureInfo.InvariantCulture));
            }

            if (DateTime.TryParse(tmdbSeason.AirDate, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var airDate))
            {
                season.PremiereDate = airDate;
                season.ProductionYear = airDate.Year;
            }

            season.PresentationUniqueKey = season.GetPresentationUniqueKey();
            series.AddChild(season);
            QueueImageRefresh(season.Id);
            _logger.LogDebug("Created virtual season {Season} for {Series}", season.IndexNumber, series.Name);
            return season;
        }

        private async Task UpsertEpisodeAsync(Series series, Season season, TmdbEpisode tmdbEpisode, Episode? existing, CancellationToken cancellationToken)
        {
            // Never overwrite a real (downloaded) episode.
            if (existing is not null && !existing.IsVirtualItem)
            {
                return;
            }

            var isNew = existing is null;
            var episode = existing ?? new Episode
            {
                IndexNumber = tmdbEpisode.EpisodeNumber,
                ParentIndexNumber = tmdbEpisode.SeasonNumber,
                Id = _libraryManager.GetNewItemId(
                    string.Concat(
                        series.Id.ToString("N", CultureInfo.InvariantCulture),
                        "s",
                        tmdbEpisode.SeasonNumber.ToString(CultureInfo.InvariantCulture),
                        "e",
                        tmdbEpisode.EpisodeNumber.ToString(CultureInfo.InvariantCulture)),
                    typeof(Episode)),
                IsVirtualItem = true,
                SeasonId = season.Id,
                SeriesId = series.Id,
                SeriesName = series.Name,
                SeasonName = season.Name,
                SeriesPresentationUniqueKey = series.GetPresentationUniqueKey()
            };

            var changed = ApplyEpisodeFields(episode, tmdbEpisode);

            if (isNew)
            {
                episode.PresentationUniqueKey = episode.GetPresentationUniqueKey();
                season.AddChild(episode);
                QueueImageRefresh(episode.Id);
            }
            else if (changed)
            {
                await episode.UpdateToRepositoryAsync(ItemUpdateType.MetadataDownload, cancellationToken).ConfigureAwait(false);
            }
        }

        /// <summary>
        /// Applies TMDb fields to the episode, returning whether any managed field actually changed.
        /// </summary>
        private static bool ApplyEpisodeFields(Episode episode, TmdbEpisode tmdbEpisode)
        {
            var changed = false;

            if (!string.Equals(episode.Name, tmdbEpisode.Name, StringComparison.Ordinal))
            {
                episode.Name = tmdbEpisode.Name;
                changed = true;
            }

            if (tmdbEpisode.Id > 0)
            {
                var tmdbIdString = tmdbEpisode.Id.ToString(CultureInfo.InvariantCulture);
                if (!string.Equals(episode.GetProviderId(MetadataProvider.Tmdb), tmdbIdString, StringComparison.Ordinal))
                {
                    episode.SetProviderId(MetadataProvider.Tmdb, tmdbIdString);
                    changed = true;
                }
            }

            DateTime? premiereDate = null;
            if (DateTime.TryParse(tmdbEpisode.AirDate, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var airDate))
            {
                premiereDate = airDate;
                if (episode.PremiereDate != airDate)
                {
                    episode.PremiereDate = airDate;
                    changed = true;
                }

                if (episode.ProductionYear != airDate.Year)
                {
                    episode.ProductionYear = airDate.Year;
                    changed = true;
                }
            }

            var overview = BuildOverview(tmdbEpisode.Overview, premiereDate);
            if (!string.Equals(episode.Overview, overview, StringComparison.Ordinal))
            {
                episode.Overview = overview;
                changed = true;
            }

            if (tmdbEpisode.VoteAverage > 0 && episode.CommunityRating != tmdbEpisode.VoteAverage)
            {
                episode.CommunityRating = tmdbEpisode.VoteAverage;
                changed = true;
            }

            if (tmdbEpisode.Runtime is > 0)
            {
                var ticks = TimeSpan.FromMinutes(tmdbEpisode.Runtime.Value).Ticks;
                if (episode.RunTimeTicks != ticks)
                {
                    episode.RunTimeTicks = ticks;
                    changed = true;
                }
            }

            return changed;
        }

        // Prepends a Russian air-date line for unaired episodes. Re-evaluated on every upsert,
        // so the prefix disappears automatically once the episode has aired.
        private static string? BuildOverview(string? overview, DateTime? premiereDate)
        {
            if (premiereDate is null || premiereDate.Value.Date <= DateTime.UtcNow.Date)
            {
                return overview;
            }

            var culture = CultureInfo.GetCultureInfo(MetadataLanguage);
            var line = string.Concat("Выйдет ", premiereDate.Value.ToString("d MMMM yyyy", culture));
            return string.IsNullOrEmpty(overview) ? line : string.Concat(line, "\n\n", overview);
        }

        private void QueueImageRefresh(Guid itemId)
        {
            _providerManager.QueueRefresh(
                itemId,
                new MetadataRefreshOptions(new DirectoryService(_fileSystem))
                {
                    MetadataRefreshMode = MetadataRefreshMode.Default,
                    ImageRefreshMode = MetadataRefreshMode.Default
                },
                RefreshPriority.Low);
        }
    }
}
