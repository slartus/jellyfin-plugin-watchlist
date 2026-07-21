using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.Watchlist.Api.Dtos;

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
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The outcome of the operation.</returns>
        Task<AddSeriesResult> AddByNameAsync(string name, int? year, CancellationToken cancellationToken);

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
        /// Queues a metadata refresh for every managed virtual series.
        /// </summary>
        /// <param name="progress">Progress reporter (0-100).</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>A task representing the operation.</returns>
        Task RefreshAllAsync(IProgress<double>? progress, CancellationToken cancellationToken);
    }
}
