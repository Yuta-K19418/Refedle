namespace Refedle.App.Cli.Commands.Update;

/// <summary>
/// Sends HTTP requests.
/// </summary>
internal interface IHttpClient
{
    /// <summary>
    /// Sends a GET request to <paramref name="requestUri"/>.
    /// </summary>
    /// <param name="requestUri">The URI to request.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The response, which the caller must dispose.</returns>
    Task<HttpResponseMessage> GetAsync(Uri requestUri, CancellationToken cancellationToken);
}
