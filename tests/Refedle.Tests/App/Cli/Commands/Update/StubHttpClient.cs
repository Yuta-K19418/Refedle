using System.Net;
using Refedle.App.Cli.Commands.Update;

namespace Refedle.Tests.App.Cli.Commands.Update;

/// <summary>
/// <see cref="IHttpClient"/> that answers every request with a fixed status, plus a
/// <c>Location</c> header when one is given, and records what was requested, so
/// <c>GitHubReleaseClient</c> tests can inspect the requested URI and the received
/// cancellation token.
/// </summary>
internal sealed class StubHttpClient(HttpStatusCode statusCode, Uri? location = null) : IHttpClient
{
    private readonly List<Uri> _requestUris = [];

    public IReadOnlyList<Uri> RequestUris => _requestUris;

    public CancellationToken CancellationToken { get; private set; }

    public Task<HttpResponseMessage> GetAsync(Uri requestUri, CancellationToken cancellationToken)
    {
        _requestUris.Add(requestUri);
        CancellationToken = cancellationToken;

        // The caller disposes each response, so every call gets a fresh instance.
        HttpResponseMessage response = new(statusCode);
        response.Headers.Location = location;
        return Task.FromResult(response);
    }
}
