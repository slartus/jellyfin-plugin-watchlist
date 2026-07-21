using System;
using System.Collections.Generic;
using Jellyfin.Plugin.Watchlist.Configuration;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;

namespace Jellyfin.Plugin.Watchlist
{
    /// <summary>
    /// The Watchlist plugin: manually add "coming soon" TV series as virtual items so
    /// enabled metadata providers (e.g. TheTVDB Missing Episode Fetcher) fill their seasons and episodes.
    /// </summary>
    public class Plugin : BasePlugin<PluginConfiguration>, IHasWebPages
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="Plugin"/> class.
        /// </summary>
        /// <param name="applicationPaths">Instance of the <see cref="IApplicationPaths"/> interface.</param>
        /// <param name="xmlSerializer">Instance of the <see cref="IXmlSerializer"/> interface.</param>
        public Plugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer)
            : base(applicationPaths, xmlSerializer)
        {
            Instance = this;
        }

        /// <summary>
        /// Gets the current plugin instance.
        /// </summary>
        public static Plugin? Instance { get; private set; }

        /// <inheritdoc />
        public override string Name => "Watchlist";

        /// <inheritdoc />
        public override string Description =>
            "Manually add upcoming TV series as virtual items. Search uses your installed metadata providers; " +
            "TheTVDB then fills seasons and episodes with air dates.";

        /// <inheritdoc />
        public override Guid Id => Guid.Parse("933f23bf-ede9-46c1-b34a-4fa2b5e70f0e");

        /// <inheritdoc />
        public IEnumerable<PluginPageInfo> GetPages()
        {
            var prefix = GetType().Namespace;
            return new[]
            {
                new PluginPageInfo
                {
                    Name = Name,
                    EmbeddedResourcePath = prefix + ".Configuration.config.html"
                },
                new PluginPageInfo
                {
                    Name = "watchlist.js",
                    EmbeddedResourcePath = prefix + ".Configuration.config.js"
                }
            };
        }
    }
}
