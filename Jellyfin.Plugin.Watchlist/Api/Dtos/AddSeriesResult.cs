namespace Jellyfin.Plugin.Watchlist.Api.Dtos
{
    /// <summary>
    /// Outcome of an add request.
    /// </summary>
    public class AddSeriesResult
    {
        /// <summary>
        /// Gets or sets a value indicating whether a new virtual series was created.
        /// False when the request was a duplicate of an existing library item.
        /// </summary>
        public bool Created { get; set; }

        /// <summary>
        /// Gets or sets the created (or existing) item id, if any.
        /// </summary>
        public string? Id { get; set; }

        /// <summary>
        /// Gets or sets a human readable status message.
        /// </summary>
        public string Message { get; set; } = string.Empty;
    }
}
