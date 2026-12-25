using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Nameless.InfoPhoenix.Tray.Web;

/// <summary>
///     Stand-in for the control API: a port that accepts connections but never answers, unless
///     <see cref="RespondAsync"/> is called.
/// </summary>
internal sealed class HttpStub : IDisposable {
    private readonly TcpListener _listener = new(IPAddress.Loopback, port: 0);

    public HttpStub() {
        _listener.Start();
    }

    public string Url => $"http://{_listener.LocalEndpoint}";

    /// <summary>
    ///     Answers one request without a body and returns its request line and headers.
    /// </summary>
    public async Task<string> RespondAsync(string status) {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await _listener.AcceptTcpClientAsync(cancellationToken);
        await using var stream = client.GetStream();
        using var reader = new StreamReader(stream, leaveOpen: true);
        var request = new List<string>();

        while (await reader.ReadLineAsync(cancellationToken) is { Length: > 0 } line) {
            request.Add(line);
        }

        await stream.WriteAsync(
            Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"), cancellationToken);

        return string.Join('\n', request);
    }

    public void Dispose() {
        _listener.Dispose();
    }
}
