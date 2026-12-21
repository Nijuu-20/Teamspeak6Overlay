using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace Teamspeak6Overlay.Core;

/// <summary>
/// Read-only loopback endpoint for a pinned game browser. The fragment never
/// travels in a URL request. It is an independent display token, not a TS key.
/// The server accepts one bounded HTTP/1.1 GET per connection and no CORS.
/// </summary>
internal sealed class BrowserFeed : IDisposable
{
    private readonly TcpListener listener;
    private readonly CancellationTokenSource stop = new();
    private readonly SemaphoreSlim clients = new(6, 6);
    private readonly string host;
    private readonly string token;
    private readonly byte[] page;
    private volatile Frame current = new("0", "{}"u8.ToArray());
    private long sequence;
    private sealed record Frame(string Id, byte[] Json);
    private int viewport = (420 << 16) | 460;
    private long lastSeen = -10000;
    public (int Width, int Height) Size
    {
        get { var v = Volatile.Read(ref viewport); return (v >> 16, v & 65535); }
    }
    public bool Paired => Environment.TickCount64 - Interlocked.Read(ref lastSeen) < 3000;
    public string Link => $"http://{host}/#{token}";

    public BrowserFeed(string key, int port = 58993)
    {
        token = key;
        using var resource = typeof(BrowserFeed).Assembly.GetManifestResourceStream("Overlay.html")!;
        using var ms = new MemoryStream();
        resource.CopyTo(ms);
        page = ms.ToArray();
        listener = new TcpListener(IPAddress.Loopback, port) { ExclusiveAddressUse = true };
        listener.Start(8);
        host = "127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port;
        _ = Accept(stop.Token);
    }

    public void Publish(byte[] frame) =>
        current = new(Interlocked.Increment(ref sequence).ToString(System.Globalization.CultureInfo.InvariantCulture), frame);

    public void Clear() => Publish("{}"u8.ToArray());

    private async Task Accept(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                TcpClient client = await listener.AcceptTcpClientAsync(ct).ConfigureAwait(false);
                if (!clients.Wait(0)) { client.Dispose(); continue; }
                _ = Serve(client, ct);
            }
        }
        catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException or SocketException) { }
    }

    private async Task Serve(TcpClient client, CancellationToken ct)
    {
        using (client)
        using (var timer = CancellationTokenSource.CreateLinkedTokenSource(ct))
        try
        {
            timer.CancelAfter(2500);
            var deadline = timer.Token;
            var stream = client.GetStream();
            var request = new byte[8192];
            int at = 0;
            while (true)
            {
                int read = await stream.ReadAsync(request.AsMemory(at), deadline).ConfigureAwait(false);
                if (read == 0) return;
                at += read;
                if (request.AsSpan(0, at).IndexOf("\r\n\r\n"u8) >= 0) break;
                if (at == request.Length) return;
            }

            async Task Send(string status, string type, byte[] body, string version = "")
            {
                var header = Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nConnection: close\r\nCache-Control: no-store\r\n" +
                    "Content-Security-Policy: default-src 'none'; connect-src 'self'; img-src data:; style-src 'unsafe-inline'; script-src 'unsafe-inline'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'\r\n" +
                    "X-Content-Type-Options: nosniff\r\nReferrer-Policy: no-referrer\r\nCross-Origin-Resource-Policy: same-origin\r\n" +
                    $"Content-Type: {type}; charset=utf-8\r\nX-Frame-Id: {version}\r\n" +
                    (status.StartsWith("204", StringComparison.Ordinal) ? "" : $"Content-Length: {body.Length}\r\n") + "\r\n");
                await stream.WriteAsync(header, deadline).ConfigureAwait(false);
                if (body.Length > 0) await stream.WriteAsync(body, deadline).ConfigureAwait(false);
            }

            var lines = Encoding.ASCII.GetString(request, 0, at).Split("\r\n");
            var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string s in lines.Skip(1))
            {
                if (s.Length == 0) break;
                int split = s.IndexOf(':');
                if (split <= 0 || !headers.TryAdd(s[..split], s[(split + 1)..].Trim())) return;
            }
            if (headers.GetValueOrDefault("Host") != host || headers.ContainsKey("Transfer-Encoding") ||
                headers.GetValueOrDefault("Content-Length", "0") != "0")
            {
                await Send("403 Forbidden", "text/plain", []).ConfigureAwait(false);
                return;
            }
            // Opening a link from a game or another application may be a
            // cross-site navigation. The static shell contains no user data.
            if (lines[0] == "GET / HTTP/1.1")
            {
                await Send("200 OK", "text/html", page).ConfigureAwait(false);
                return;
            }
            if (lines[0] != "GET /frame HTTP/1.1" ||
                headers.TryGetValue("Origin", out var origin) && origin != "http://" + host ||
                headers.TryGetValue("Sec-Fetch-Site", out var site) && site is not ("same-origin" or "none") ||
                !headers.TryGetValue("X-Overlay", out string? presented) ||
                !CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(token), Encoding.ASCII.GetBytes(presented)))
            {
                await Send("403 Forbidden", "text/plain", []).ConfigureAwait(false);
                return;
            }
            if (headers.TryGetValue("X-Viewport", out var dims) && dims.Split('x') is [var w, var h] &&
                int.TryParse(w, out int width) && int.TryParse(h, out int height))
                Volatile.Write(ref viewport, (Math.Clamp(width, 240, 2560) << 16) | Math.Clamp(height, 180, 1600));
            Interlocked.Exchange(ref lastSeen, Environment.TickCount64);
            var data = current;
            if (headers.GetValueOrDefault("X-Last") == data.Id)
                await Send("204 No Content", "application/json", [], data.Id).ConfigureAwait(false);
            else await Send("200 OK", "application/json", data.Json, data.Id).ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or SocketException or ObjectDisposedException) { }
        finally { clients.Release(); }
    }

    public void Dispose()
    {
        Clear();
        stop.Cancel();
        listener.Stop();
        stop.Dispose();
    }
}
