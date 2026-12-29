using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Refedle.Tests.App.Cli.Commands.Update;

/// <summary>
/// Minimal loopback HTTP server for <see cref="Refedle.App.Cli.Commands.Update.NoRedirectHttpClient"/>
/// tests: answers the first request with a 302 redirect and every later request with 200, so a
/// client that wrongly follows redirects fails on its own with a non-redirect status instead of
/// hanging the test. Requests are read up to the end of the headers, and responses have no body.
/// </summary>
internal sealed class LoopbackRedirectServer : IAsyncDisposable
{
    private readonly CancellationTokenSource _cancellationTokenSource = new();
    private readonly TcpListener _listener;
    private readonly Task _acceptLoop;
    private int _requestCount;

    public Uri RequestUri { get; }

    public Uri RedirectTarget { get; }

    public LoopbackRedirectServer()
    {
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start();
        int port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        RequestUri = new Uri($"http://127.0.0.1:{port}/latest");
        RedirectTarget = new Uri($"http://127.0.0.1:{port}/redirected");
        _acceptLoop = AcceptRequestsAsync(_cancellationTokenSource.Token);
    }

    public async ValueTask DisposeAsync()
    {
        _cancellationTokenSource.Cancel();
        // The loop must end before the listener stops: accepting on a stopped listener throws.
        await _acceptLoop.ConfigureAwait(false);
        _listener.Dispose();
        _cancellationTokenSource.Dispose();
    }

    private async Task AcceptRequestsAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            try
            {
                using TcpClient connection = await _listener.AcceptTcpClientAsync(cancellationToken)
                    .ConfigureAwait(false);
                await RespondAsync(connection, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // The cancelled token ends the pending accept or response on shutdown.
                return;
            }
        }
    }

    private async Task RespondAsync(TcpClient connection, CancellationToken cancellationToken)
    {
        NetworkStream stream = connection.GetStream();
        await ReadRequestAsync(stream, cancellationToken).ConfigureAwait(false);
        byte[] response = Encoding.ASCII.GetBytes(BuildResponse());
        await stream.WriteAsync(response, cancellationToken).ConfigureAwait(false);
    }

    private static async Task ReadRequestAsync(NetworkStream stream, CancellationToken cancellationToken)
    {
        // Only the request headers matter, and a GET request fits well below the buffer size.
        byte[] buffer = new byte[4096];
        int totalReceived = 0;
        while (totalReceived < buffer.Length && !ContainsHeaderEnd(buffer.AsSpan(0, totalReceived)))
        {
            int received = await stream.ReadAsync(buffer.AsMemory(totalReceived), cancellationToken)
                .ConfigureAwait(false);
            if (received == 0)
            {
                return;
            }

            totalReceived += received;
        }
    }

    private string BuildResponse() => Interlocked.Increment(ref _requestCount) == 1
        ? $"HTTP/1.1 302 Found\r\nLocation: {RedirectTarget}\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"
        : "HTTP/1.1 200 OK\r\nContent-Length: 0\r\nConnection: close\r\n\r\n";

    private static bool ContainsHeaderEnd(ReadOnlySpan<byte> received)
        => received.IndexOf("\r\n\r\n"u8) >= 0;
}
