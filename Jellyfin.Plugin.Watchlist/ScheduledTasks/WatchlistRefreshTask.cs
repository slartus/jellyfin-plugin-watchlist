using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.Watchlist.Services;
using MediaBrowser.Model.Tasks;

namespace Jellyfin.Plugin.Watchlist.ScheduledTasks
{
    /// <summary>
    /// Periodically re-queues a metadata refresh for every virtual series added by the plugin,
    /// so newly aired episodes and updated air dates are pulled in by the metadata providers.
    /// </summary>
    public class WatchlistRefreshTask : IScheduledTask, IConfigurableScheduledTask
    {
        private readonly IVirtualSeriesManager _manager;

        /// <summary>
        /// Initializes a new instance of the <see cref="WatchlistRefreshTask"/> class.
        /// </summary>
        /// <param name="manager">The virtual series manager.</param>
        public WatchlistRefreshTask(IVirtualSeriesManager manager)
        {
            _manager = manager;
        }

        /// <inheritdoc />
        public string Name => "Refresh watchlist virtual series";

        /// <inheritdoc />
        public string Key => "WatchlistRefreshVirtualSeries";

        /// <inheritdoc />
        public string Description => "Re-scans virtual series added via the Watchlist plugin to pull newly aired episodes and air dates.";

        /// <inheritdoc />
        public string Category => "Watchlist";

        /// <inheritdoc />
        public bool IsHidden => false;

        /// <inheritdoc />
        public bool IsEnabled => true;

        /// <inheritdoc />
        public bool IsLogged => true;

        /// <inheritdoc />
        public Task ExecuteAsync(IProgress<double> progress, CancellationToken cancellationToken)
        {
            return _manager.RefreshAllAsync(progress, cancellationToken);
        }

        /// <inheritdoc />
        public IEnumerable<TaskTriggerInfo> GetDefaultTriggers()
        {
            var hours = Plugin.Instance?.Configuration.RefreshIntervalHours ?? 24;
            return new[]
            {
                new TaskTriggerInfo
                {
                    Type = TaskTriggerInfoType.IntervalTrigger,
                    IntervalTicks = TimeSpan.FromHours(hours).Ticks
                }
            };
        }
    }
}
