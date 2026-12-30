namespace Refedle.App.Cli.Commands.Update;

/// <summary>
/// <see cref="IHttpClient"/> implementation that returns redirect responses as received
/// instead of following them.
/// </summary>
internal sealed class NoRedirectHttpClient : IHttpClient, IDisposable
{
    // Auto-redirect must stay off so the redirect response itself is observable.
    private readonly SocketsHttpHandler _handler = new() { AllowAutoRedirect = false };

    private readonly HttpClient _client;

    public NoRedirectHttpClient()
    {
        _client = new HttpClient(_handler);
    }

    /// <inheritdoc/>
    public Task<HttpResponseMessage> GetAsync(Uri requestUri, CancellationToken cancellationToken)
        => _client.GetAsync(requestUri, cancellationToken);

    /// <inheritdoc/>
    public void Dispose()
    {
        _client.Dispose();
        _handler.Dispose();
    }
}
