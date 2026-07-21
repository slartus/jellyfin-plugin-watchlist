using Jellyfin.Plugin.Watchlist.Providers;
using Jellyfin.Plugin.Watchlist.Services;
using Jellyfin.Plugin.Watchlist.Tmdb;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.Watchlist
{
    /// <summary>
    /// Registers plugin services with the DI container.
    /// </summary>
    public class PluginServiceRegistrator : IPluginServiceRegistrator
    {
        /// <inheritdoc />
        public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
        {
            serviceCollection.AddSingleton<TmdbClient>();
            serviceCollection.AddSingleton<IVirtualSeriesManager, VirtualSeriesManager>();
            serviceCollection.AddHostedService<WatchlistMissingEpisodeProvider>();
        }
    }
}
