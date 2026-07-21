using System;
using System.Collections.Generic;
using System.Net.Mime;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.Watchlist.Api.Dtos;
using Jellyfin.Plugin.Watchlist.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.Watchlist.Api
{
    /// <summary>
    /// Admin API backing the plugin configuration page.
    /// </summary>
    [ApiController]
    [Authorize(Policy = "RequiresElevation")]
    [Route("Plugin/Watchlist")]
    [Produces(MediaTypeNames.Application.Json)]
    public class WatchlistController : ControllerBase
    {
        private readonly IVirtualSeriesManager _manager;

        /// <summary>
        /// Initializes a new instance of the <see cref="WatchlistController"/> class.
        /// </summary>
        /// <param name="manager">The virtual series manager.</param>
        public WatchlistController(IVirtualSeriesManager manager)
        {
            _manager = manager;
        }

        /// <summary>
        /// Searches for a series using the installed metadata providers.
        /// </summary>
        /// <param name="name">The series name.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The matching series.</returns>
        [HttpGet("Search")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        public async Task<ActionResult<IReadOnlyList<WatchlistSearchResult>>> Search(
            [FromQuery] string name,
            CancellationToken cancellationToken)
        {
            var results = await _manager.SearchAsync(name, cancellationToken).ConfigureAwait(false);
            return Ok(results);
        }

        /// <summary>
        /// Adds a series as a virtual item to the configured target library.
        /// </summary>
        /// <param name="request">The series to add.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The outcome.</returns>
        [HttpPost("Add")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<ActionResult<AddSeriesResult>> Add(
            [FromBody] AddSeriesRequest request,
            CancellationToken cancellationToken)
        {
            var result = await _manager.AddAsync(request, cancellationToken).ConfigureAwait(false);
            if (!result.Created && result.Id is null)
            {
                return BadRequest(result);
            }

            return Ok(result);
        }

        /// <summary>
        /// Searches by name and adds the best match as a virtual series in a single call.
        /// Intended for external automation (e.g. a bot) authenticated with an API key.
        /// </summary>
        /// <param name="name">The series name.</param>
        /// <param name="year">Optional production year to disambiguate.</param>
        /// <param name="tags">Optional tags to apply (repeat the parameter or pass a comma-separated value).</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The outcome.</returns>
        [HttpPost("AddByName")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<ActionResult<AddSeriesResult>> AddByName(
            [FromQuery] string name,
            [FromQuery] int? year,
            [FromQuery] string[]? tags,
            CancellationToken cancellationToken)
        {
            var result = await _manager.AddByNameAsync(name, year, tags, cancellationToken).ConfigureAwait(false);
            if (!result.Created && result.Id is null)
            {
                return BadRequest(result);
            }

            return Ok(result);
        }

        /// <summary>
        /// Gets the virtual series currently managed by the plugin.
        /// </summary>
        /// <returns>The managed items.</returns>
        [HttpGet("Items")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        public ActionResult<IReadOnlyList<WatchlistItem>> GetItems()
        {
            return Ok(_manager.GetItems());
        }

        /// <summary>
        /// Removes a managed virtual series.
        /// </summary>
        /// <param name="id">The item id.</param>
        /// <returns>No content.</returns>
        [HttpDelete("Items/{id}")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public ActionResult Remove([FromRoute] Guid id)
        {
            return _manager.Remove(id) ? NoContent() : NotFound();
        }

        /// <summary>
        /// Replaces the tags applied to a tracked virtual series.
        /// </summary>
        /// <param name="id">The item id.</param>
        /// <param name="tags">The tags to apply.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>No content.</returns>
        [HttpPut("Items/{id}/Tags")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult> SetTags(
            [FromRoute] Guid id,
            [FromBody] string[] tags,
            CancellationToken cancellationToken)
        {
            var updated = await _manager.SetTagsAsync(id, tags ?? Array.Empty<string>(), cancellationToken).ConfigureAwait(false);
            return updated ? NoContent() : NotFound();
        }
    }
}
