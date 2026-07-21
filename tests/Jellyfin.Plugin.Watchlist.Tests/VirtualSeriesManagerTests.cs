using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.Watchlist.Api.Dtos;
using Jellyfin.Plugin.Watchlist.Services;
using Jellyfin.Plugin.Watchlist.Tmdb;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.IO;
using MediaBrowser.Model.Providers;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Jellyfin.Plugin.Watchlist.Tests
{
    public class VirtualSeriesManagerTests
    {
        private readonly Mock<ILibraryManager> _libraryManager = new();
        private readonly Mock<IProviderManager> _providerManager = new();
        private readonly Mock<IFileSystem> _fileSystem = new();
        private readonly TmdbClient _tmdbClient = new(Mock.Of<IHttpClientFactory>(), NullLogger<TmdbClient>.Instance);

        private VirtualSeriesManager CreateSut() => new(
            _libraryManager.Object,
            _providerManager.Object,
            _fileSystem.Object,
            _tmdbClient,
            NullLogger<VirtualSeriesManager>.Instance);

        [Fact]
        public async Task SearchAsync_WithoutApiKey_FallsBackToProviderSearch()
        {
            _providerManager
                .Setup(p => p.GetRemoteSearchResults<Series, SeriesInfo>(
                    It.IsAny<RemoteSearchQuery<SeriesInfo>>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[]
                {
                    new RemoteSearchResult
                    {
                        Name = "House of the Dragon",
                        ProductionYear = 2022,
                        ProviderIds = new Dictionary<string, string> { ["Tvdb"] = "371572" }
                    }
                });

            var results = await CreateSut().SearchAsync("dragon", CancellationToken.None);

            var item = Assert.Single(results);
            Assert.Equal("House of the Dragon", item.Name);
            Assert.Equal("371572", item.ProviderIds["Tvdb"]);
        }

        [Fact]
        public async Task SearchAsync_EmptyName_ReturnsEmpty()
        {
            var results = await CreateSut().SearchAsync("  ", CancellationToken.None);
            Assert.Empty(results);
        }

        [Theory]
        [InlineData("House of the Dragon", 2022, "House of the Dragon (2022)")]
        [InlineData("Silo", null, "Silo")]
        [InlineData("A/B", 2020, "A B (2020)")]
        public void BuildFolderName_FormatsAndSanitizes(string name, int? year, string expected)
        {
            var request = new AddSeriesRequest { Name = name, ProductionYear = year };
            Assert.Equal(expected, VirtualSeriesManager.BuildFolderName(request));
        }

        [Theory]
        [InlineData("Дом Дракона", "дом дракона", 100)]
        [InlineData("Дом Дракона: Начало", "дом дракона", 80)]
        [InlineData("Как приручить дракона 2", "дом дракона", 5)]
        [InlineData("Совсем другое", "дом дракона", 0)]
        public void Relevance_RanksByTitleMatch(string name, string query, int expected)
        {
            Assert.Equal(expected, VirtualSeriesManager.Relevance(name, query));
        }

        [Fact]
        public void ResolveTargetLibraryPath_NotFound_ReturnsNull()
        {
            _libraryManager.Setup(l => l.GetVirtualFolders()).Returns(new List<VirtualFolderInfo>());

            var path = CreateSut().ResolveTargetLibraryPath("Shows", out var error);

            Assert.Null(path);
            Assert.Contains("was not found", error, StringComparison.Ordinal);
        }

        [Fact]
        public void ResolveTargetLibraryPath_NotShowsLibrary_ReturnsNull()
        {
            _libraryManager.Setup(l => l.GetVirtualFolders()).Returns(new List<VirtualFolderInfo>
            {
                new() { Name = "Movies", CollectionType = CollectionTypeOptions.movies, Locations = new[] { "/m" } }
            });

            var path = CreateSut().ResolveTargetLibraryPath("Movies", out var error);

            Assert.Null(path);
            Assert.Contains("not a Shows library", error, StringComparison.Ordinal);
        }

        [Fact]
        public void ResolveTargetLibraryPath_Resolved_ReturnsPhysicalPath()
        {
            _libraryManager.Setup(l => l.GetVirtualFolders()).Returns(new List<VirtualFolderInfo>
            {
                new() { Name = "Shows", CollectionType = CollectionTypeOptions.tvshows, Locations = new[] { "/media/shows" } }
            });

            var path = CreateSut().ResolveTargetLibraryPath("Shows", out var error);

            Assert.Equal("/media/shows", path);
            Assert.Empty(error);
        }

        [Fact]
        public void FindExistingByProviderIds_EmptyDictionary_ReturnsNull()
        {
            var result = CreateSut().FindExistingByProviderIds(new Dictionary<string, string>());

            Assert.Null(result);
            _libraryManager.Verify(l => l.GetItemList(It.IsAny<InternalItemsQuery>()), Times.Never);
        }

        [Fact]
        public void FindExistingByProviderIds_Match_ReturnsItem()
        {
            var existing = new Series { Name = "Existing" };
            _libraryManager
                .Setup(l => l.GetItemList(It.IsAny<InternalItemsQuery>()))
                .Returns(new List<BaseItem> { existing });

            var result = CreateSut().FindExistingByProviderIds(new Dictionary<string, string> { ["Tvdb"] = "1" });

            Assert.Same(existing, result);
        }

        [Fact]
        public void Remove_ItemMissing_ReturnsFalse()
        {
            _libraryManager.Setup(l => l.GetItemById(It.IsAny<Guid>())).Returns((BaseItem?)null);

            var removed = CreateSut().Remove(Guid.NewGuid());

            Assert.False(removed);
            _libraryManager.Verify(
                l => l.DeleteItem(It.IsAny<BaseItem>(), It.IsAny<DeleteOptions>(), It.IsAny<bool>()),
                Times.Never);
        }

        [Fact]
        public async Task RefreshAllAsync_NothingTracked_CompletesWithFullProgress()
        {
            var progress = new Mock<IProgress<double>>();

            await CreateSut().RefreshAllAsync(progress.Object, CancellationToken.None);

            progress.Verify(p => p.Report(100), Times.Once);
        }

        [Fact]
        public void NormalizeTags_Null_ReturnsEmpty()
        {
            Assert.Empty(VirtualSeriesManager.NormalizeTags(null));
        }

        [Fact]
        public void NormalizeTags_TrimsAndDropsEmpty()
        {
            var result = VirtualSeriesManager.NormalizeTags(new[] { "  Хочу посмотреть  ", "", "   ", "Приоритет" });

            Assert.Equal(new[] { "Хочу посмотреть", "Приоритет" }, result);
        }

        [Fact]
        public void NormalizeTags_SplitsCommaSeparatedValues()
        {
            var result = VirtualSeriesManager.NormalizeTags(new[] { "a, b ,c", "d" });

            Assert.Equal(new[] { "a", "b", "c", "d" }, result);
        }

        [Fact]
        public void NormalizeTags_DeduplicatesCaseInsensitiveKeepingFirst()
        {
            var result = VirtualSeriesManager.NormalizeTags(new[] { "Tag", "tag", "TAG", "Other" });

            Assert.Equal(new[] { "Tag", "Other" }, result);
        }

        [Fact]
        public async Task AddAsync_PluginNotInitialized_Fails()
        {
            var result = await CreateSut().AddAsync(
                new AddSeriesRequest { Name = "X" },
                CancellationToken.None);

            Assert.False(result.Created);
            Assert.Null(result.Id);
        }
    }
}
