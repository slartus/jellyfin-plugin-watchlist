using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.Watchlist.Api.Dtos;
using MediaBrowser.Controller.Entities.TV;

namespace Jellyfin.Plugin.Watchlist.Services
{
    /// <summary>
    /// Creates and manages virtual "coming soon" TV series.
    /// </summary>
    public interface IVirtualSeriesManager
    {
        /// <summary>
        /// Searches for a series using the installed metadata providers.
        /// </summary>
        /// <param name="name">The series name to search for.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The projected search results.</returns>
        Task<IReadOnlyList<WatchlistSearchResult>> SearchAsync(string name, CancellationToken cancellationToken);

        /// <summary>
        /// Creates a virtual series in the configured target library and triggers a metadata refresh.
        /// </summary>
        /// <param name="request">The series to add.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The outcome of the operation.</returns>
        Task<AddSeriesResult> AddAsync(AddSeriesRequest request, CancellationToken cancellationToken);

        /// <summary>
        /// Searches by name, picks the best match and adds it as a virtual series in one step.
        /// Intended for external callers (e.g. a bot) that only have a title.
        /// </summary>
        /// <param name="name">The series name.</param>
        /// <param name="year">Optional production year to disambiguate.</param>
        /// <param name="tags">Optional tags to apply to the series; falls back to the configured default tags when null or empty.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The outcome of the operation.</returns>
        Task<AddSeriesResult> AddByNameAsync(string name, int? year, string[]? tags, CancellationToken cancellationToken);

        /// <summary>
        /// Gets the virtual series currently managed by the plugin.
        /// </summary>
        /// <returns>The managed items.</returns>
        IReadOnlyList<WatchlistItem> GetItems();

        /// <summary>
        /// Removes a managed virtual series from the library.
        /// </summary>
        /// <param name="id">The item id.</param>
        /// <returns><c>true</c> if the item was found and removed.</returns>
        bool Remove(Guid id);

        /// <summary>
        /// Replaces the tags applied to a tracked virtual series and persists them.
        /// </summary>
        /// <param name="id">The item id.</param>
        /// <param name="tags">The tags to apply (normalized: trimmed, split on commas, de-duplicated).</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns><c>true</c> if the series is tracked and its tags were updated.</returns>
        Task<bool> SetTagsAsync(Guid id, string[] tags, CancellationToken cancellationToken);

        /// <summary>
        /// Applies the persisted tags for a series to <c>Series.Tags</c> if they differ. Called once
        /// the item exists (e.g. after a scan or refresh) so tags survive metadata refreshes.
        /// </summary>
        /// <param name="series">The series to reconcile.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>A task representing the operation.</returns>
        Task ReconcileTagsAsync(Series series, CancellationToken cancellationToken);

        /// <summary>
        /// Queues a metadata refresh for every managed virtual series.
        /// </summary>
        /// <param name="progress">Progress reporter (0-100).</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>A task representing the operation.</returns>
        Task RefreshAllAsync(IProgress<double>? progress, CancellationToken cancellationToken);
    }
}
