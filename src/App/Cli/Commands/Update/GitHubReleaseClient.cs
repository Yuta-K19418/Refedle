using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Refedle.Engine;

namespace Refedle.App.Cli.Commands.Update;

/// <summary>
/// <see cref="IReleaseClient"/> implementation backed by the GitHub releases of
/// <c>Yuta-K19418/Refedle</c>.
/// </summary>
/// <param name="latestClient">
/// Requests the latest release page. It must not follow redirects, because the tag is read from
/// the redirect's <c>Location</c> header.
/// </param>
internal sealed partial class GitHubReleaseClient(IHttpClient latestClient) : IReleaseClient, IDisposable
{
    private const string BaseUrl = "https://github.com/Yuta-K19418/Refedle";

    private static readonly Uri _latestReleaseUri = new($"{BaseUrl}/releases/latest");

    private readonly HttpClient _downloadClient = new();

    /// <summary>
    /// Extracts the release tag from a <c>releases/latest</c> redirect target.
    /// </summary>
    /// <param name="location">The <c>Location</c> header value, absolute or relative.</param>
    /// <param name="tag">The extracted tag (e.g. <c>v0.3.0</c>) when successful.</param>
    /// <returns><c>true</c> when a tag could be extracted; otherwise <c>false</c>.</returns>
    public static bool TryExtractTag(string location, out string tag)
    {
        Match match = TagRegex().Match(location);
        if (!match.Success)
        {
            tag = string.Empty;
            return false;
        }

        tag = match.Groups["tag"].Value;
        return true;
    }

    /// <inheritdoc/>
    public async ValueTask<Result<string>> GetLatestTagAsync(CancellationToken cancellationToken)
    {
        using HttpResponseMessage response = await latestClient.GetAsync(_latestReleaseUri, cancellationToken)
            .ConfigureAwait(false);

        string? location = response.Headers.Location?.ToString();
        if ((int)response.StatusCode is not (>= 300 and < 400)
            || location is null
            || !TryExtractTag(location, out string tag))
        {
            string message = string.Create(
                CultureInfo.InvariantCulture, $"Could not resolve the latest release tag (status: {(int)response.StatusCode}).");
            return Results.Failure<string>(message);
        }

        return Results.Success(tag);
    }

    /// <inheritdoc/>
    public async ValueTask<Result> DownloadAssetAsync(string tag, string fileName, string destinationPath, CancellationToken cancellationToken)
    {
        Uri url = new($"{BaseUrl}/releases/download/{tag}/{fileName}");
        using HttpResponseMessage response = await _downloadClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            string message = string.Create(
                CultureInfo.InvariantCulture, $"Could not download '{fileName}' (status: {(int)response.StatusCode} {response.StatusCode}).");
            return Results.Failure(message);
        }

        Stream source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using ConfiguredAsyncDisposable sourceDisposer = source.ConfigureAwait(false);
        FileStream destination = new(
            destinationPath, FileMode.Create, FileAccess.Write, FileShare.None, bufferSize: 8192, useAsync: true);
        await using ConfiguredAsyncDisposable destinationDisposer = destination.ConfigureAwait(false);
        await source.CopyToAsync(destination, cancellationToken).ConfigureAwait(false);

        return Results.Success();
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _downloadClient.Dispose();
    }

    [GeneratedRegex("releases/tag/(?<tag>[^/]+)$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex TagRegex();
}
