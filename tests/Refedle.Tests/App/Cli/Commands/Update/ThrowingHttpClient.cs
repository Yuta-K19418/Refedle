using Refedle.App.Cli.Commands.Update;

namespace Refedle.Tests.App.Cli.Commands.Update;

/// <summary>
/// <see cref="IHttpClient"/> whose <see cref="GetAsync"/> always fails with a
/// preconfigured exception, so <c>GitHubReleaseClient</c> tests can verify that the
/// exception propagates to the caller.
/// </summary>
internal sealed class ThrowingHttpClient(Exception exception) : IHttpClient
{
    public Task<HttpResponseMessage> GetAsync(Uri requestUri, CancellationToken cancellationToken)
        => Task.FromException<HttpResponseMessage>(exception);
}
