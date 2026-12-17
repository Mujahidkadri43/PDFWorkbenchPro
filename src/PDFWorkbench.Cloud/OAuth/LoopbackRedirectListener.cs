using System.Net;
using System.Net.Sockets;
using System.Text;

namespace PDFWorkbench.Cloud.OAuth;

internal sealed record LoopbackResult(string? Code, string? State, string? Error);

/// <summary>
/// Minimal one-shot HTTP listener on the loopback interface that captures the
/// OAuth redirect (?code=...&amp;state=...). Uses raw TCP so no Windows URL
/// reservation / administrator rights are needed.
/// </summary>
internal sealed class LoopbackRedirectListener : IDisposable
{
    private readonly TcpListener _listenerV4;
    private readonly TcpListener? _listenerV6;

    public int Port { get; }

    /// <param name="port">0 picks a free ephemeral port (Google); a fixed port is used for Dropbox.</param>
    public LoopbackRedirectListener(int port)
    {
        _listenerV4 = new TcpListener(IPAddress.Loopback, port);
        _listenerV4.Start();
        Port = ((IPEndPoint)_listenerV4.LocalEndpoint).Port;
        try
        {
            _listenerV6 = new TcpListener(IPAddress.IPv6Loopback, Port);
            _listenerV6.Start();
        }
        catch (SocketException)
        {
            _listenerV6 = null; // IPv6 loopback unavailable; IPv4 is enough for 127.0.0.1 redirects.
        }
    }

    public async Task<LoopbackResult> WaitForRedirectAsync(CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromMinutes(5));

        var acceptV4 = _listenerV4.AcceptTcpClientAsync(timeout.Token).AsTask();
        Task<TcpClient>? acceptV6 = _listenerV6?.AcceptTcpClientAsync(timeout.Token).AsTask();

        TcpClient client;
        if (acceptV6 != null)
        {
            var finished = await Task.WhenAny(acceptV4, acceptV6);
            client = await finished;
        }
        else
        {
            client = await acceptV4;
        }

        using (client)
        await using (var stream = client.GetStream())
        {
            var buffer = new byte[8192];
            var read = await stream.ReadAsync(buffer, timeout.Token);
            var request = Encoding.ASCII.GetString(buffer, 0, read);
            var firstLine = request.Split('\n')[0].Trim();
            // GET /?code=...&state=... HTTP/1.1
            var parts = firstLine.Split(' ');
            var pathAndQuery = parts.Length > 1 ? parts[1] : "/";
            var query = pathAndQuery.Contains('?') ? pathAndQuery[(pathAndQuery.IndexOf('?') + 1)..] : string.Empty;
            var values = ParseQuery(query);

            var ok = values.TryGetValue("code", out var code) && !string.IsNullOrEmpty(code);
            var html = ok
                ? "<html><body style=\"font-family:Segoe UI,sans-serif;text-align:center;padding-top:60px\">" +
                  "<h2>Connected</h2><p>You can close this tab and return to PDF Workbench Pro.</p></body></html>"
                : "<html><body style=\"font-family:Segoe UI,sans-serif;text-align:center;padding-top:60px\">" +
                  "<h2>Sign-in did not complete</h2><p>Please return to PDF Workbench Pro and try again.</p></body></html>";
            var response = Encoding.UTF8.GetBytes(
                $"HTTP/1.1 200 OK\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {Encoding.UTF8.GetByteCount(html)}\r\nConnection: close\r\n\r\n{html}");
            await stream.WriteAsync(response, timeout.Token);

            values.TryGetValue("state", out var state);
            values.TryGetValue("error", out var error);
            return new LoopbackResult(ok ? code : null, state, error);
        }
    }

    internal static Dictionary<string, string> ParseQuery(string query)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var idx = pair.IndexOf('=');
            if (idx < 0) result[Uri.UnescapeDataString(pair)] = string.Empty;
            else result[Uri.UnescapeDataString(pair[..idx])] =
                Uri.UnescapeDataString(pair[(idx + 1)..].Replace('+', ' '));
        }
        return result;
    }

    public void Dispose()
    {
        _listenerV4.Stop();
        _listenerV6?.Stop();
    }
}
