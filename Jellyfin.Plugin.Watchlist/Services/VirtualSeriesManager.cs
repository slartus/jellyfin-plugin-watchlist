using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data.Enums;
using Jellyfin.Plugin.Watchlist.Api.Dtos;
using Jellyfin.Plugin.Watchlist.Configuration;
using Jellyfin.Plugin.Watchlist.Tmdb;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.IO;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Watchlist.Services
{
    /// <inheritdoc />
    public class VirtualSeriesManager : IVirtualSeriesManager
    {
        private const string PlaceholderStrmContent = "# Watchlist placeholder - replace when the real episode is downloaded";
        private const string MetadataLanguage = "ru-RU";

        private static readonly object ConfigLock = new object();

        private readonly ILibraryManager _libraryManager;
        private readonly IProviderManager _providerManager;
        private readonly IFileSystem _fileSystem;
        private readonly TmdbClient _tmdbClient;
        private readonly ILogger<VirtualSeriesManager> _logger;

        /// <summary>
        /// Initializes a new instance of the <see cref="VirtualSeriesManager"/> class.
        /// </summary>
        /// <param name="libraryManager">The library manager.</param>
        /// <param name="providerManager">The provider manager.</param>
        /// <param name="fileSystem">The file system.</param>
        /// <param name="tmdbClient">The TMDb client.</param>
        /// <param name="logger">The logger.</param>
        public VirtualSeriesManager(
            ILibraryManager libraryManager,
            IProviderManager providerManager,
            IFileSystem fileSystem,
            TmdbClient tmdbClient,
            ILogger<VirtualSeriesManager> logger)
        {
            _libraryManager = libraryManager;
            _providerManager = providerManager;
            _fileSystem = fileSystem;
            _tmdbClient = tmdbClient;
            _logger = logger;
        }

        /// <inheritdoc />
        public async Task<IReadOnlyList<WatchlistSearchResult>> SearchAsync(string name, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return Array.Empty<WatchlistSearchResult>();
            }

            var hasKey = TmdbClient.HasApiKey;
            var includeProviders = Plugin.Instance?.Configuration.SearchInstalledProviders ?? false;

            var results = new List<WatchlistSearchResult>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (hasKey)
            {
                var found = await _tmdbClient.SearchSeriesAsync(name, MetadataLanguage, cancellationToken).ConfigureAwait(false);
                foreach (var item in found)
                {
                    AddUnique(results, seen, ToSearchResult(item));
                }
            }

            if (includeProviders || !hasKey)
            {
                var query = new RemoteSearchQuery<SeriesInfo>
                {
                    SearchInfo = new SeriesInfo { Name = name }
                };
                var providerResults = await _providerManager
                    .GetRemoteSearchResults<Series, SeriesInfo>(query, cancellationToken)
                    .ConfigureAwait(false);
                foreach (var r in providerResults)
                {
                    AddUnique(results, seen, new WatchlistSearchResult
                    {
                        Name = r.Name ?? string.Empty,
                        ProductionYear = r.ProductionYear,
                        ImageUrl = r.ImageUrl,
                        Overview = r.Overview,
                        SearchProviderName = r.SearchProviderName,
                        ProviderIds = NormalizeProviderIds(r.ProviderIds)
                    });
                }
            }

            // Rank by how well the title matches the query so loose provider hits sink to the bottom.
            // OrderByDescending is stable, so equal-score ties keep insertion order (TMDb first).
            return results
                .OrderByDescending(r => Math.Max(Relevance(r.Name, name), Relevance(r.OriginalName, name)))
                .ToList();
        }

        internal static int Relevance(string? name, string? query)
        {
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(query))
            {
                return 0;
            }

            var trimmedName = name.Trim();
            var trimmedQuery = query.Trim();

            if (trimmedName.Equals(trimmedQuery, StringComparison.OrdinalIgnoreCase))
            {
                return 100;
            }

            if (trimmedName.StartsWith(trimmedQuery, StringComparison.OrdinalIgnoreCase))
            {
                return 80;
            }

            if (trimmedName.Contains(trimmedQuery, StringComparison.OrdinalIgnoreCase))
            {
                return 60;
            }

            var queryTokens = trimmedQuery.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (queryTokens.Length == 0)
            {
                return 0;
            }

            var matched = queryTokens.Count(token => trimmedName.Contains(token, StringComparison.OrdinalIgnoreCase));
            if (matched == queryTokens.Length)
            {
                return 40;
            }

            return matched * 5;
        }

        private static Dictionary<string, string> NormalizeProviderIds(IReadOnlyDictionary<string, string>? providerIds)
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (providerIds is null)
            {
                return result;
            }

            foreach (var pair in providerIds)
            {
                if (string.IsNullOrEmpty(pair.Value))
                {
                    continue;
                }

                var key = pair.Key.ToUpperInvariant() switch
                {
                    "TMDB" => "Tmdb",
                    "IMDB" => "Imdb",
                    "TVDB" => "Tvdb",
                    "TVRAGE" => "TvRage",
                    "KINOPOISK" => "Kinopoisk",
                    _ => pair.Key
                };
                result[key] = pair.Value;
            }

            return result;
        }

        private static void AddUnique(List<WatchlistSearchResult> results, HashSet<string> seen, WatchlistSearchResult candidate)
        {
            var key = candidate.ProviderIds.TryGetValue("Tmdb", out var tmdbId) && !string.IsNullOrEmpty(tmdbId)
                ? string.Concat("tmdb:", tmdbId)
                : string.Concat(
                    "ny:",
                    candidate.Name.ToUpperInvariant(),
                    "|",
                    candidate.ProductionYear?.ToString(CultureInfo.InvariantCulture) ?? "0");

            if (seen.Add(key))
            {
                results.Add(candidate);
            }
        }

        /// <inheritdoc />
        public async Task<AddSeriesResult> AddAsync(AddSeriesRequest request, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(request);

            var config = Plugin.Instance?.Configuration;
            if (config is null)
            {
                return Fail("Plugin is not initialized.");
            }

            if (string.IsNullOrWhiteSpace(request.Name) || string.IsNullOrWhiteSpace(Sanitize(request.Name)))
            {
                return Fail("A series name is required.");
            }

            request.ProviderIds = NormalizeProviderIds(request.ProviderIds);

            if (string.IsNullOrWhiteSpace(config.TargetLibraryName))
            {
                return Fail("Target library is not configured. Set it on the plugin page first.");
            }

            var libraryPath = ResolveTargetLibraryPath(config.TargetLibraryName, out var resolveError);
            if (libraryPath is null)
            {
                return Fail(resolveError);
            }

            var tags = ResolveTags(request.Tags, config.DefaultTags);

            var existing = FindExistingByProviderIds(request.ProviderIds);
            if (existing is not null)
            {
                // Only re-tag series this plugin tracks; never touch a real, downloaded series
                // that merely shares provider ids.
                if (tags.Length > 0 && existing is Series existingSeries && IsTracked(existingSeries.ContainingFolderPath))
                {
                    var previous = GetStoredTags(existingSeries.ContainingFolderPath) ?? Array.Empty<string>();
                    StoreTags(existingSeries.ContainingFolderPath, tags);
                    await ApplyManagedTagsAsync(existingSeries, previous, tags, authoritative: true, cancellationToken).ConfigureAwait(false);
                }

                _logger.LogInformation("Skip add of {Name}: already present as {ExistingName}", request.Name, existing.Name);
                return new AddSeriesResult
                {
                    Created = false,
                    Id = existing.Id.ToString("N", CultureInfo.InvariantCulture),
                    Message = "Already present in the library."
                };
            }

            var folderName = BuildFolderName(request);
            if (string.IsNullOrWhiteSpace(folderName))
            {
                return Fail("Could not build a valid folder name for this series.");
            }

            var seriesFolder = Path.Combine(libraryPath, folderName);
            try
            {
                WriteAnchor(seriesFolder, request);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                _logger.LogError(ex, "Failed to write placeholder for {Name}", request.Name);
                return Fail("Failed to write placeholder files. Check library path permissions.");
            }

            Track(seriesFolder);
            if (tags.Length > 0)
            {
                StoreTags(seriesFolder, tags);
            }

            _libraryManager.QueueLibraryScan();

            _logger.LogInformation("Added watchlist series {Name} at {Folder}", request.Name, seriesFolder);

            return new AddSeriesResult
            {
                Created = true,
                Id = null,
                Message = "Added. The library is scanning; seasons and episodes will appear shortly."
            };
        }

        /// <inheritdoc />
        public async Task<AddSeriesResult> AddByNameAsync(string name, int? year, string[]? tags, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return Fail("A series name is required.");
            }

            var results = await SearchAsync(name, cancellationToken).ConfigureAwait(false);

            // The fetcher needs a TMDb id, so prefer TMDb matches (optionally year-disambiguated).
            bool HasTmdb(WatchlistSearchResult r) => r.ProviderIds.ContainsKey("Tmdb");
            var match = results.FirstOrDefault(r => HasTmdb(r) && (year is null || r.ProductionYear is null || r.ProductionYear == year))
                ?? results.FirstOrDefault(HasTmdb)
                ?? results.FirstOrDefault(r => r.ProviderIds.Count > 0);

            if (match is null)
            {
                return Fail(string.Concat("No usable match found for '", name, "'."));
            }

            return await AddAsync(
                new AddSeriesRequest
                {
                    Name = match.Name,
                    ProductionYear = match.ProductionYear,
                    ProviderIds = match.ProviderIds,
                    Tags = tags ?? Array.Empty<string>()
                },
                cancellationToken).ConfigureAwait(false);
        }

        /// <inheritdoc />
        public IReadOnlyList<WatchlistItem> GetItems()
        {
            var config = Plugin.Instance?.Configuration;
            if (config is null)
            {
                return Array.Empty<WatchlistItem>();
            }

            var snapshot = config.AddedFolders;
            var items = new List<WatchlistItem>();
            var surviving = new List<string>();
            foreach (var folder in snapshot)
            {
                if (_libraryManager.FindByPath(folder, true) is not Series series)
                {
                    // No item yet can mean the scan is still running (anchor folder present) or the
                    // series was actually removed (folder gone). Only drop tracking in the latter case,
                    // so an in-flight scan never loses its pending tags.
                    if (Directory.Exists(folder))
                    {
                        surviving.Add(folder);
                    }

                    continue;
                }

                surviving.Add(folder);

                var children = series.GetRecursiveChildren();
                items.Add(new WatchlistItem
                {
                    Id = series.Id.ToString("N", CultureInfo.InvariantCulture),
                    Name = series.Name,
                    ProductionYear = series.ProductionYear,
                    SeasonCount = children.Count(c => c is Season),
                    EpisodeCount = children.Count(c => c is Episode),
                    Exists = true,
                    Tags = series.Tags ?? Array.Empty<string>()
                });
            }

            if (surviving.Count != snapshot.Length)
            {
                var survivingSet = new HashSet<string>(surviving, StringComparer.Ordinal);
                var originalSet = new HashSet<string>(snapshot, StringComparer.Ordinal);
                lock (ConfigLock)
                {
                    // Keep survivors plus any folder added concurrently since this method started.
                    var kept = config.AddedFolders
                        .Where(f => survivingSet.Contains(f) || !originalSet.Contains(f))
                        .ToArray();
                    if (kept.Length != config.AddedFolders.Length)
                    {
                        config.AddedFolders = kept;
                        var keptSet = new HashSet<string>(kept, StringComparer.Ordinal);
                        config.SeriesTags = config.SeriesTags
                            .Where(e => keptSet.Contains(e.Path))
                            .ToArray();
                        Plugin.Instance?.SaveConfiguration();
                    }
                }
            }

            return items;
        }

        /// <inheritdoc />
        public bool Remove(Guid id)
        {
            if (_libraryManager.GetItemById(id) is not Series series)
            {
                return false;
            }

            var folder = series.ContainingFolderPath;
            DeleteFolderSafe(folder);
            Untrack(folder);
            RemoveStoredTags(folder);

            _libraryManager.DeleteItem(series, new DeleteOptions { DeleteFileLocation = false }, true);
            _logger.LogInformation("Removed watchlist series {Id} ({Folder})", id, folder);
            return true;
        }

        /// <inheritdoc />
        public async Task<bool> SetTagsAsync(Guid id, string[] tags, CancellationToken cancellationToken)
        {
            if (_libraryManager.GetItemById(id) is not Series series)
            {
                return false;
            }

            var folder = series.ContainingFolderPath;
            if (!IsTracked(folder))
            {
                return false;
            }

            var previous = GetStoredTags(folder) ?? Array.Empty<string>();
            var normalized = NormalizeTags(tags);
            if (normalized.Length == 0)
            {
                RemoveStoredTags(folder);
            }
            else
            {
                StoreTags(folder, normalized);
            }

            await ApplyManagedTagsAsync(series, previous, normalized, authoritative: true, cancellationToken).ConfigureAwait(false);
            return true;
        }

        /// <inheritdoc />
        public async Task ReconcileTagsAsync(Series series, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(series);

            var folder = series.ContainingFolderPath;
            if (string.IsNullOrEmpty(folder))
            {
                return;
            }

            var desired = GetStoredTags(folder);
            if (desired is null)
            {
                return;
            }

            await ApplyManagedTagsAsync(series, Array.Empty<string>(), desired, authoritative: false, cancellationToken).ConfigureAwait(false);
        }

        /// <inheritdoc />
        public Task RefreshAllAsync(IProgress<double>? progress, CancellationToken cancellationToken)
        {
            var config = Plugin.Instance?.Configuration;
            var folders = config?.AddedFolders ?? Array.Empty<string>();
            if (folders.Length == 0)
            {
                progress?.Report(100);
                return Task.CompletedTask;
            }

            for (var i = 0; i < folders.Length; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (_libraryManager.FindByPath(folders[i], true) is Series series)
                {
                    _providerManager.QueueRefresh(
                        series.Id,
                        new MetadataRefreshOptions(new DirectoryService(_fileSystem))
                        {
                            MetadataRefreshMode = MetadataRefreshMode.FullRefresh,
                            ImageRefreshMode = MetadataRefreshMode.Default
                        },
                        RefreshPriority.Normal);
                }

                progress?.Report((i + 1) * 100.0 / folders.Length);
            }

            return Task.CompletedTask;
        }

        internal static string BuildFolderName(AddSeriesRequest request)
        {
            var name = Sanitize(request.Name);
            return request.ProductionYear is null
                ? name
                : string.Concat(name, " (", request.ProductionYear.Value.ToString(CultureInfo.InvariantCulture), ")");
        }

        internal string? ResolveTargetLibraryPath(string libraryName, out string error)
        {
            var virtualFolder = _libraryManager.GetVirtualFolders()
                .FirstOrDefault(f => string.Equals(f.Name, libraryName, StringComparison.Ordinal));

            if (virtualFolder is null)
            {
                error = string.Concat("Library '", libraryName, "' was not found.");
                return null;
            }

            if (virtualFolder.CollectionType != CollectionTypeOptions.tvshows)
            {
                error = string.Concat("Library '", libraryName, "' is not a Shows library.");
                return null;
            }

            if (virtualFolder.Locations.Length == 0)
            {
                error = string.Concat("Library '", libraryName, "' has no physical location.");
                return null;
            }

            error = string.Empty;
            return virtualFolder.Locations[0];
        }

        internal BaseItem? FindExistingByProviderIds(Dictionary<string, string> providerIds)
        {
            if (providerIds.Count == 0)
            {
                return null;
            }

            var matches = _libraryManager.GetItemList(new InternalItemsQuery
            {
                IncludeItemTypes = new[] { BaseItemKind.Series },
                HasAnyProviderId = new Dictionary<string, string>(providerIds, StringComparer.OrdinalIgnoreCase)
            });

            return matches.Count > 0 ? matches[0] : null;
        }

        private static WatchlistSearchResult ToSearchResult(TmdbSeriesBrief brief)
        {
            var providerIds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["Tmdb"] = brief.Id.ToString(CultureInfo.InvariantCulture)
            };

            return new WatchlistSearchResult
            {
                Name = string.IsNullOrEmpty(brief.Name) ? brief.OriginalName ?? string.Empty : brief.Name,
                OriginalName = brief.OriginalName,
                ProductionYear = ParseYear(brief.FirstAirDate),
                ImageUrl = string.IsNullOrEmpty(brief.PosterPath) ? null : string.Concat(TmdbClient.PosterBaseUrl, brief.PosterPath),
                Overview = brief.Overview,
                SearchProviderName = "TMDb",
                ProviderIds = providerIds
            };
        }

        private static int? ParseYear(string? date)
        {
            if (!string.IsNullOrEmpty(date) && date.Length >= 4
                && int.TryParse(date.AsSpan(0, 4), NumberStyles.Integer, CultureInfo.InvariantCulture, out var year))
            {
                return year;
            }

            return null;
        }

        private static string Sanitize(string name)
        {
            var invalid = Path.GetInvalidFileNameChars();
            var builder = new StringBuilder(name.Length);
            foreach (var ch in name)
            {
                builder.Append(Array.IndexOf(invalid, ch) >= 0 ? ' ' : ch);
            }

            return builder.ToString().Trim();
        }

        private static void WriteAnchor(string seriesFolder, AddSeriesRequest request)
        {
            var seasonFolder = Path.Combine(seriesFolder, "Season 01");
            Directory.CreateDirectory(seasonFolder);

            File.WriteAllText(Path.Combine(seriesFolder, "tvshow.nfo"), BuildNfo(request), Encoding.UTF8);

            var episodeFile = Path.Combine(seasonFolder, string.Concat(Sanitize(request.Name), " S01E01.strm"));
            File.WriteAllText(episodeFile, PlaceholderStrmContent, Encoding.UTF8);
        }

        private static string BuildNfo(AddSeriesRequest request)
        {
            var builder = new StringBuilder();
            builder.Append("<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<tvshow>\n");
            builder.Append("  <title>").Append(Escape(request.Name)).Append("</title>\n");
            if (request.ProductionYear is not null)
            {
                builder.Append("  <year>").Append(request.ProductionYear.Value.ToString(CultureInfo.InvariantCulture)).Append("</year>\n");
            }

            foreach (var providerId in request.ProviderIds)
            {
                var tag = providerId.Key switch
                {
                    "Tmdb" => "tmdbid",
                    "Tvdb" => "tvdbid",
                    "Imdb" => "imdbid",
                    _ => null
                };
                if (tag is not null && !string.IsNullOrEmpty(providerId.Value))
                {
                    builder.Append("  <").Append(tag).Append('>').Append(Escape(providerId.Value)).Append("</").Append(tag).Append(">\n");
                }
            }

            builder.Append("</tvshow>\n");
            return builder.ToString();
        }

        private static string Escape(string value) =>
            value.Replace("&", "&amp;", StringComparison.Ordinal)
                .Replace("<", "&lt;", StringComparison.Ordinal)
                .Replace(">", "&gt;", StringComparison.Ordinal);

        private void DeleteFolderSafe(string folder)
        {
            try
            {
                if (!string.IsNullOrEmpty(folder) && Directory.Exists(folder))
                {
                    Directory.Delete(folder, true);
                }
            }
            catch (IOException ex)
            {
                _logger.LogWarning(ex, "Could not delete folder {Folder}", folder);
            }
        }

        private static AddSeriesResult Fail(string message) =>
            new AddSeriesResult { Created = false, Message = message };

        private void Track(string folder)
        {
            var plugin = Plugin.Instance;
            if (plugin is null)
            {
                return;
            }

            lock (ConfigLock)
            {
                var current = plugin.Configuration.AddedFolders;
                if (current.Contains(folder, StringComparer.Ordinal))
                {
                    return;
                }

                plugin.Configuration.AddedFolders = current.Append(folder).ToArray();
                plugin.SaveConfiguration();
            }
        }

        private void Untrack(string folder)
        {
            var plugin = Plugin.Instance;
            if (plugin is null || string.IsNullOrEmpty(folder))
            {
                return;
            }

            lock (ConfigLock)
            {
                var current = plugin.Configuration.AddedFolders;
                if (!current.Contains(folder, StringComparer.Ordinal))
                {
                    return;
                }

                plugin.Configuration.AddedFolders = current
                    .Where(x => !string.Equals(x, folder, StringComparison.Ordinal))
                    .ToArray();
                plugin.SaveConfiguration();
            }
        }

        private static string[] ResolveTags(string[]? requestTags, string[]? defaultTags)
        {
            var tags = NormalizeTags(requestTags);
            return tags.Length > 0 ? tags : NormalizeTags(defaultTags);
        }

        internal static string[] NormalizeTags(IEnumerable<string>? tags)
        {
            if (tags is null)
            {
                return Array.Empty<string>();
            }

            var result = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var raw in tags)
            {
                if (string.IsNullOrEmpty(raw))
                {
                    continue;
                }

                foreach (var part in raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    if (seen.Add(part))
                    {
                        result.Add(part);
                    }
                }
            }

            return result.ToArray();
        }

        // Merges the plugin's own tags into Series.Tags without discarding tags owned by other sources
        // (e.g. TMDb keywords). When authoritative (a user edit), tags the plugin previously applied but
        // that are no longer desired are removed; foreign tags are always kept. When not authoritative
        // (a post-refresh reconcile), tags are only added back, never removed.
        private async Task ApplyManagedTagsAsync(
            Series series,
            string[] previousOwn,
            string[] desiredOwn,
            bool authoritative,
            CancellationToken cancellationToken)
        {
            var set = new HashSet<string>(series.Tags ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
            var changed = false;

            if (authoritative)
            {
                foreach (var tag in previousOwn)
                {
                    if (!desiredOwn.Contains(tag, StringComparer.OrdinalIgnoreCase) && set.Remove(tag))
                    {
                        changed = true;
                    }
                }
            }

            foreach (var tag in desiredOwn)
            {
                if (set.Add(tag))
                {
                    changed = true;
                }
            }

            if (!changed)
            {
                return;
            }

            series.Tags = set.ToArray();
            await series.UpdateToRepositoryAsync(ItemUpdateType.MetadataEdit, cancellationToken).ConfigureAwait(false);
            _logger.LogInformation("Reconciled managed tags for {Series}; tags are now [{Tags}]", series.Name, string.Join(", ", series.Tags));
        }

        private static bool IsTracked(string folder)
        {
            var plugin = Plugin.Instance;
            return plugin is not null
                && !string.IsNullOrEmpty(folder)
                && plugin.Configuration.AddedFolders.Contains(folder, StringComparer.Ordinal);
        }

        private static string[]? GetStoredTags(string folder)
        {
            var plugin = Plugin.Instance;
            if (plugin is null)
            {
                return null;
            }

            var entry = plugin.Configuration.SeriesTags
                .FirstOrDefault(e => string.Equals(e.Path, folder, StringComparison.Ordinal));
            return entry?.Tags;
        }

        private static void StoreTags(string folder, string[] tags)
        {
            var plugin = Plugin.Instance;
            if (plugin is null || string.IsNullOrEmpty(folder))
            {
                return;
            }

            lock (ConfigLock)
            {
                var entries = plugin.Configuration.SeriesTags
                    .Where(e => !string.Equals(e.Path, folder, StringComparison.Ordinal))
                    .Append(new TagEntry { Path = folder, Tags = tags })
                    .ToArray();
                plugin.Configuration.SeriesTags = entries;
                plugin.SaveConfiguration();
            }
        }

        private static void RemoveStoredTags(string folder)
        {
            var plugin = Plugin.Instance;
            if (plugin is null || string.IsNullOrEmpty(folder))
            {
                return;
            }

            lock (ConfigLock)
            {
                var current = plugin.Configuration.SeriesTags;
                var kept = current
                    .Where(e => !string.Equals(e.Path, folder, StringComparison.Ordinal))
                    .ToArray();
                if (kept.Length != current.Length)
                {
                    plugin.Configuration.SeriesTags = kept;
                    plugin.SaveConfiguration();
                }
            }
        }
    }
}
