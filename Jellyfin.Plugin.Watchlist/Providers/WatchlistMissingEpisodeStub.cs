using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Providers;

namespace Jellyfin.Plugin.Watchlist.Providers
{
    /// <summary>
    /// No-op metadata provider whose only purpose is to register the fetcher name so it can be
    /// enabled/disabled per library in the Jellyfin metadata-downloaders settings.
    /// The actual work is done by <see cref="WatchlistMissingEpisodeProvider"/>.
    /// </summary>
    public class WatchlistMissingEpisodeStub : IMetadataProvider<Series>, IRemoteMetadataProvider
    {
        /// <summary>
        /// The fetcher name shown in the library settings.
        /// </summary>
        public const string ProviderName = "Watchlist Missing Episodes (TMDb)";

        /// <inheritdoc />
        public string Name => ProviderName;
    }
}
