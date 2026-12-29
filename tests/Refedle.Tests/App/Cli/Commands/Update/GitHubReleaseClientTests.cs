using System.Net;
using AwesomeAssertions;
using Refedle.App.Cli.Commands.Update;
using Refedle.Engine;

namespace Refedle.Tests.App.Cli.Commands.Update;

public sealed class GitHubReleaseClientTests
{
    private const string LatestReleaseUrl = "https://github.com/Yuta-K19418/Refedle/releases/latest";

    private const string ValidLocation = "https://github.com/Yuta-K19418/Refedle/releases/tag/v0.3.0";

    [Theory]
    [InlineData("https://github.com/Yuta-K19418/Refedle/releases/tag/v0.3.0", "v0.3.0")]
    [InlineData("/Yuta-K19418/Refedle/releases/tag/v1.2.3", "v1.2.3")]
    [InlineData("https://github.com/Yuta-K19418/Refedle/releases/tag/0.10.0", "0.10.0")]
    public void TryExtractTag_WithTagInLocation_ReturnsTrueAndTag(string location, string expectedTag)
    {
        // Arrange

        // Act
        bool extracted = GitHubReleaseClient.TryExtractTag(location, out string? tag);

        // Assert
        extracted.Should().BeTrue();
        tag.Should().Be(expectedTag);
    }

    [Theory]
    [InlineData("https://github.com/Yuta-K19418/Refedle/releases")]
    [InlineData("https://github.com/Yuta-K19418/Refedle/releases/latest")]
    [InlineData("https://github.com/Yuta-K19418/Refedle/releases/tag/v0.3.0/files")]
    [InlineData("")]
    public void TryExtractTag_WithoutTagSegment_ReturnsFalseAndEmpty(string location)
    {
        // Arrange

        // Act
        bool extracted = GitHubReleaseClient.TryExtractTag(location, out string? tag);

        // Assert
        extracted.Should().BeFalse();
        tag.Should().BeEmpty();
    }

    [Theory]
    [InlineData(302, ValidLocation, UriKind.Absolute)]
    [InlineData(302, "/Yuta-K19418/Refedle/releases/tag/v0.3.0", UriKind.Relative)]
    [InlineData(300, ValidLocation, UriKind.Absolute)]
    [InlineData(399, ValidLocation, UriKind.Absolute)]
    public async Task GetLatestTagAsync_WithRedirectToTag_ReturnsTag(int statusCode, string location, UriKind uriKind)
    {
        // Arrange
        using GitHubReleaseClient client = new(
            new StubHttpClient((HttpStatusCode)statusCode, new Uri(location, uriKind)));

        // Act
        Result<string> result = await client.GetLatestTagAsync(CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be("v0.3.0");
    }

    [Theory]
    [InlineData(200, "Could not resolve the latest release tag (status: 200).")]
    [InlineData(299, "Could not resolve the latest release tag (status: 299).")]
    [InlineData(400, "Could not resolve the latest release tag (status: 400).")]
    public async Task GetLatestTagAsync_WithStatusOutsideRedirectRange_ReturnsFailure(
        int statusCode, string expectedError)
    {
        // Arrange
        using GitHubReleaseClient client = new(
            new StubHttpClient((HttpStatusCode)statusCode, new Uri(ValidLocation, UriKind.Absolute)));

        // Act
        Result<string> result = await client.GetLatestTagAsync(CancellationToken.None);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(expectedError);
    }

    [Fact]
    public async Task GetLatestTagAsync_WithoutLocation_ReturnsFailure()
    {
        // Arrange
        using GitHubReleaseClient client = new(new StubHttpClient(HttpStatusCode.Found));

        // Act
        Result<string> result = await client.GetLatestTagAsync(CancellationToken.None);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be("Could not resolve the latest release tag (status: 302).");
    }

    [Fact]
    public async Task GetLatestTagAsync_WithoutTagInLocation_ReturnsFailure()
    {
        // Arrange
        using GitHubReleaseClient client = new(
            new StubHttpClient(HttpStatusCode.Found, new Uri("https://github.com/Yuta-K19418/Refedle/releases", UriKind.Absolute)));

        // Act
        Result<string> result = await client.GetLatestTagAsync(CancellationToken.None);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be("Could not resolve the latest release tag (status: 302).");
    }

    [Fact]
    public async Task GetLatestTagAsync_Always_RequestsLatestReleaseWithCallerToken()
    {
        // Arrange
        StubHttpClient latestClient = new(HttpStatusCode.Found, new Uri(ValidLocation, UriKind.Absolute));
        using GitHubReleaseClient client = new(latestClient);
        using CancellationTokenSource cancellationTokenSource = new();

        // Act
        await client.GetLatestTagAsync(cancellationTokenSource.Token);

        // Assert
        latestClient.RequestUris.Should().Equal(new Uri(LatestReleaseUrl));
        latestClient.CancellationToken.Should().Be(cancellationTokenSource.Token);
    }

    [Fact]
    public async Task GetLatestTagAsync_WhenRequestThrows_PropagatesException()
    {
        // Arrange
        HttpRequestException exception = new("boom");
        using GitHubReleaseClient client = new(new ThrowingHttpClient(exception));

        // Act
        Func<Task> act = async () => await client.GetLatestTagAsync(CancellationToken.None);

        // Assert
        (await act.Should().ThrowAsync<HttpRequestException>()).Which.Should().BeSameAs(exception);
    }
}
