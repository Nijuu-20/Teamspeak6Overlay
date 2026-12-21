using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Teamspeak6Overlay;

internal sealed class RemoteSession(Dispatcher dispatcher) : IDisposable
{
    private readonly object gate = new();
    private ChannelState model = new();
    private CancellationTokenSource? cancel;
    private bool capture;
    private ulong? pinned;
    private volatile bool keyProblem;

    public event Action<LinkStatus, Snapshot>? Changed;
    public ulong? Pinned => pinned;
    public bool KeyProblem => keyProblem;

    public void Start(Options options)
    {
        cancel?.Cancel();
        var current = cancel = new CancellationTokenSource();
        lock (gate)
        {
            capture = options.ShowChat;
            pinned = null;
            model = new() { CaptureMessages = capture };
        }
        keyProblem = false;
        Changed?.Invoke(LinkStatus.Connecting, Snapshot.Empty);
        _ = Task.Run(() => Listen(options.Port, current));
    }

    public void SetCapture(bool value)
    {
        lock (gate)
        {
            if (capture == value) return;
            model.CaptureMessages = capture = value;
            if (!value) model.ClearMessages();
        }
    }

    public Snapshot Select(ulong? id)
    {
        lock (gate)
        {
            pinned = id;
            model.Pin(id);
            return model.Read();
        }
    }

    private async Task Listen(int port, CancellationTokenSource owner)
    {
        var token = owner.Token;
        try
        {
            string key = File.Exists(Files.Key) ? ReadKey() : "";
            int delay = 1;
            while (!token.IsCancellationRequested)
            {
                var state = new ChannelState();
                lock (gate)
                {
                    if (token.IsCancellationRequested) return;
                    state.CaptureMessages = capture;
                    model = state;
                }
                LinkStatus status = LinkStatus.Connecting;
                bool snapshotQueued = false;
                void Report(LinkStatus value)
                {
                    status = value;
                    dispatcher.BeginInvoke(() =>
                    {
                        if (owner != cancel || token.IsCancellationRequested) return;
                        pinned = null;
                        if (value is LinkStatus.Disconnected or LinkStatus.Rejected)
                        {
                            lock (gate)
                            {
                                if (model == state) model = new() { CaptureMessages = capture };
                            }
                        }
                        Changed?.Invoke(value, Snapshot.Empty);
                    });
                }

                void Receive(JsonElement packet)
                {
                    if (token.IsCancellationRequested) return;
                    bool auth = packet.Str("type") == "auth";
                    if (auth)
                    {
                        var next = packet.Field("payload").Str("apiKey");
                        if (next.Length > 0 && next != key)
                        {
                            key = next;
                            try
                            {
                                Files.AtomicWrite(Files.Key, ProtectedData.Protect(Encoding.UTF8.GetBytes(next), null,
                                    DataProtectionScope.CurrentUser));
                                keyProblem = false;
                            }
                            catch (Exception e) when (e is CryptographicException or IOException or UnauthorizedAccessException)
                            {
                                keyProblem = true;
                            }
                        }
                        delay = 1;
                    }
                    lock (gate)
                    {
                        if (!state.Apply(packet, DateTimeOffset.UtcNow)) return;
                        status = LinkStatus.Ready;
                        // A single server join may deliver hundreds of clientMoved events.
                        // Only enqueue one paint at a time and keep the newest membership.
                        if (snapshotQueued) return;
                        snapshotQueued = true;
                    }
                    dispatcher.BeginInvoke(() =>
                    {
                        if (owner != cancel || token.IsCancellationRequested) return;
                        Snapshot snapshot;
                        lock (gate)
                        {
                            snapshotQueued = false;
                            if (model != state) return;
                            snapshot = state.Read();
                            if (pinned.HasValue && snapshot.Rooms.All(r => r.ConnectionId != pinned))
                            {
                                pinned = null;
                                state.Pin(null);
                            }
                        }
                        Changed?.Invoke(LinkStatus.Ready, snapshot);
                    });
                }

                await RemoteClient.Listen(port, key, Report, Receive, token).ConfigureAwait(false);
                if (token.IsCancellationRequested || status == LinkStatus.Rejected) return;
                if (status == LinkStatus.Ready) Report(LinkStatus.Disconnected);
                await Task.Delay(TimeSpan.FromSeconds(delay), token).ConfigureAwait(false);
                delay = Math.Min(delay * 2, 12);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException)
        {
            _ = dispatcher.BeginInvoke(() =>
            {
                if (cancel == owner && !token.IsCancellationRequested) Changed?.Invoke(LinkStatus.KeyError, Snapshot.Empty);
            });
        }
        catch (Exception e)
        {
            Diagnostics.Record(e);
            _ = dispatcher.BeginInvoke(() =>
            {
                if (cancel == owner && !token.IsCancellationRequested) Changed?.Invoke(LinkStatus.Disconnected, Snapshot.Empty);
            });
        }
    }

    private static string ReadKey() => Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(Files.Key),
        null, DataProtectionScope.CurrentUser));

    public void Dispose()
    {
        cancel?.Cancel();
        cancel = null;
    }
}
