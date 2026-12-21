using System.Buffers;
using System.Net.WebSockets;
using System.Text.Json;

namespace Teamspeak6Overlay.Core;

public enum LinkStatus { Connecting, Authorizing, Ready, Disconnected, WrongEndpoint, Rejected, KeyError }

/// <summary>A single connection. Reconnection and persistence live in the desktop host.</summary>
public static class RemoteClient
{
    public const int MaxPacket = 32 * 1024 * 1024;

    public static Task Listen(int port, string key, Action<LinkStatus> report,
        Action<JsonElement> receive, CancellationToken token) =>
        ListenCore(port, key, report, receive, SocketPeer.Connect, token);

    internal static async Task ListenCore(int port, string key, Action<LinkStatus> report, Action<JsonElement> receive,
        Func<SocketsHttpConnectionContext, CancellationToken, ValueTask<Stream>>? connector, CancellationToken token)
    {
        using var handler = new SocketsHttpHandler
        {
            UseCookies = false, UseProxy = false, AllowAutoRedirect = false,
            ConnectTimeout = TimeSpan.FromSeconds(4), ConnectCallback = connector
        };
        using var http = new HttpMessageInvoker(handler, disposeHandler: false);
        using var ws = new ClientWebSocket();
        ws.Options.KeepAliveInterval = TimeSpan.FromSeconds(20);
        ws.Options.KeepAliveTimeout = TimeSpan.FromSeconds(12);
        try
        {
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                timeout.CancelAfter(TimeSpan.FromSeconds(8));
                await ws.ConnectAsync(new Uri($"ws://127.0.0.1:{port}/"), http, timeout.Token).ConfigureAwait(false);
                await ws.SendAsync(Wire.Authenticate(key).AsMemory(), WebSocketMessageType.Text, true, timeout.Token)
                    .ConfigureAwait(false);
            }

            report(LinkStatus.Authorizing);
            bool authenticated = false;
            var buffer = new ArrayBufferWriter<byte>(16384);
            while (!token.IsCancellationRequested && ws.State == WebSocketState.Open)
            {
                ValueWebSocketReceiveResult part;
                do
                {
                    part = await ws.ReceiveAsync(buffer.GetMemory(8192), token).ConfigureAwait(false);
                    if (part.MessageType == WebSocketMessageType.Close)
                    {
                        if (ws.State == WebSocketState.CloseReceived)
                            await ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", token).ConfigureAwait(false);
                        report(authenticated ? LinkStatus.Disconnected : LinkStatus.Rejected);
                        return;
                    }
                    if (buffer.WrittenCount + part.Count > MaxPacket) throw new InvalidDataException();
                    buffer.Advance(part.Count);
                } while (!part.EndOfMessage);

                try
                {
                    using var document = JsonDocument.Parse(buffer.WrittenMemory);
                    var root = document.RootElement;
                    if (root.Str("type") == "auth")
                    {
                        if (root.Field("status").Id("code") != 0)
                        {
                            report(LinkStatus.Rejected);
                            return;
                        }
                        authenticated = true;
                    }
                    if (authenticated) receive(root);
                }
                catch (JsonException) { /* Ignore malformed event frames, keep the live session. */ }
                finally
                {
                    if (buffer.Capacity > 262144) buffer = new(16384);
                    else buffer.Clear();
                }
            }
        }
        catch (Exception ex) when (ex is WebSocketException or OperationCanceledException or HttpRequestException
                                     or IOException or InvalidDataException or UnauthorizedAccessException)
        {
            if (token.IsCancellationRequested) return;
            report(ex.GetBaseException() is UnauthorizedAccessException ? LinkStatus.WrongEndpoint : LinkStatus.Disconnected);
        }
    }
}
