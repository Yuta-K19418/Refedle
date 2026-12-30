using System.Net;
using AwesomeAssertions;
using Refedle.App.Cli.Commands.Update;

namespace Refedle.Tests.App.Cli.Commands.Update;

public sealed class NoRedirectHttpClientTests
{
    [Fact]
    public async Task GetAsync_WithRedirectResponse_ReturnsItWithoutFollowing()
    {
        // Arrange
        await using LoopbackRedirectServer server = new();
        using NoRedirectHttpClient client = new();

        // Act
        using HttpResponseMessage response = await client.GetAsync(server.RequestUri, CancellationToken.None);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Found);
        response.Headers.Location.Should().Be(server.RedirectTarget);
    }

    [Fact]
    public async Task GetAsync_WithCancelledToken_ThrowsOperationCanceledException()
    {
        // Arrange
        await using LoopbackRedirectServer server = new();
        using NoRedirectHttpClient client = new();
        using CancellationTokenSource cancellationTokenSource = new();
        cancellationTokenSource.Cancel();

        // Act
        Func<Task> act = async () => await client.GetAsync(server.RequestUri, cancellationTokenSource.Token);

        // Assert
        await act.Should().ThrowAsync<OperationCanceledException>();
    }
}
