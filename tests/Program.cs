using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Teamspeak6Overlay.Core;

namespace Teamspeak6Overlay.Tests;

internal static partial class Program
{
    private static int checks;
    private static readonly DateTimeOffset Time = DateTimeOffset.FromUnixTimeSeconds(1790000000);

    [STAThread]
    private static void Main(string[] args)
    {
        if (args is ["--installer-ui", var path]) { SetupUi(path); return; }
        if (args is ["--game-window"] or ["--game-fullscreen"])
        {
            Environment.ExitCode = TestGame.Run(args[0] == "--game-fullscreen");
            return;
        }
        if (args is ["--browser-demo"]) { BrowserDemo(); return; }
        RunCore();
        CheckLocalizations();
        TestRtss();
        BrowserTests().GetAwaiter().GetResult();
        WireTest().GetAwaiter().GetResult();
        if (args.Contains("--live")) Live().GetAwaiter().GetResult();
        if (args.Contains("--ui")) RunUi(args.Contains("--windows"));
        Console.WriteLine($"PASS: {checks} checks");
    }

    private static void Check(bool condition, string name)
    {
        if (!condition) throw new InvalidOperationException("FAILED: " + name);
        ++checks;
    }

    private const string Auth = """
        {"type":"auth","status":{"code":0},"payload":{"currentConnectionId":0,"connections":[
          {"id":8,"clientId":1,"status":4,"properties":{"name":"One"},
           "channelInfos":{"rootChannels":[{"id":"9","properties":{"name":"Outside"}}],
            "subChannels":{"9":[{"id":"15","properties":{"name":"二队"}}]}},
           "clientInfos":[{"id":1,"channelId":"15","properties":{"nickname":"我","type":0}},
             {"id":2,"channelId":"15","properties":{"nickname":"小明","flagTalking":true}},
             {"id":3,"channelId":"9","properties":{"nickname":"梅","flagTalking":true}},
             {"id":4,"channelId":"15","properties":{"nickname":"Query","type":1}}]},
          {"id":12,"clientId":1,"clientInfos":[{"id":1,"channelId":2,"properties":{"nickname":"Other"}}]}
        ]}}
        """;

    private static bool Feed(ChannelState s, string json)
    {
        using var doc = JsonDocument.Parse(json);
        return s.Apply(doc.RootElement, Time);
    }

    private static void RunCore()
    {
        ChannelState state = new();
        bool Send(string type, object payload) => Feed(state, JsonSerializer.Serialize(new { type, payload }));
        Display View(VoiceMode mode = VoiceMode.Speakers, int elapsed = 0, bool history = false) =>
            Display.Select(state.Read(), new Options { Mode = mode }, Time.AddSeconds(elapsed), history);
        Check(!Send("talkStatusChanged", new { connectionId = 8, clientId = 2, status = 1 }), "events before auth");
        Feed(state, Auth);
        Check(state.Read().Current is { ConnectionId: 8, Channel: "二队", Count: 2 }, "server fallback, subchannel, query excluded");
        Check(View().Members.Single().Name == "小明" && View().Moves.Length == 0, "speakers only, no joins from snapshot");
        Check(View(VoiceMode.Everyone).Members.Length == 2, "everyone in same channel");
        Send("talkStatusChanged", new { connectionId = 8, clientId = 1, status = "1", isWhisper = false });
        Check(View().Members.Length == 2, "concurrent speakers including self");
        Send("talkStatusChanged", new { connectionId = 8, clientId = 1, status = 0 });
        Send("talkStatusChanged", new { connectionId = 8, clientId = 1, status = 1, isWhisper = true });
        Check(View().Members.Single().Id == 2, "stop, whisper excluded");
        Send("talkStatusChanged", new { connectionId = 8, clientId = 1, status = 2 });
        Check(View().Members.Single().Id == 2, "speech detected with microphone disabled");
        Send("talkStatusChanged", new { connectionId = 8, clientId = 1, status = true });
        Send("clientSelfPropertyUpdated", new { connectionId = 8, flag = "inputMuted", newValue = true });
        Check(View().Members.Single().Id == 2, "mute while talking");
        Send("clientPropertiesUpdated", new { connectionId = 8, clientId = 2, properties = new { inputMuted = true, nickname = "Luna" } });
        Check(View().Members.Single() is { Name: "Luna", MicrophoneMuted: true }, "partial property update");
        Send("clientSelfPropertyUpdated", new { connectionId = 8, flag = "outputMuted", newValue = true });
        Check(View(VoiceMode.Everyone).Members[0].SoundMuted, "self update");
        void Move(int who, int before, int next, int visibility = 1) =>
            Send("clientMoved", new { connectionId = 8, clientId = who, oldChannelId = before.ToString(),
                newChannelId = next, visibility });
        Move(3, 9, 15);
        Move(3, 9, 15);
        Check(View().Moves is [{ Name: "梅", Joined: true }], "unique move in");
        Check(View().Members.Length == 1, "previous talk state discarded on move");
        Move(3, 15, 9, 2);
        Check(View().Moves is [_, { Name: "梅", Joined: false }] && View(elapsed: 5).Moves.Length == 0, "move out expires");
        Send("clientMoved", new { connectionId = 8, clientId = 5, newChannelId = "15", oldChannelId = "0",
            visibility = 0, properties = new { nickname = "新成员" } });
        Check(View(VoiceMode.Everyone).Members.Length == 3, "newly visible client");
        Move(5, 15, 0);
        Check(View().Moves[^1] is { Name: "新成员", Joined: false } && View().Moves.Length == 3, "disconnect and move cap");
        foreach (int kind in new[] { 0, 1, 3 })
            Send("textMessage", new { connectionId = 8, targetMode = kind, message = "hidden" });
        Send("textMessage", new { connectionId = 8, message = "unspecified" });
        Send("textMessage", new { connectionId = 8, targetMode = 2, channelId = 87, message = "wrong" });
        Send("textMessage", new { connectionId = 12, targetMode = 2, message = "separate" });
        Check(View().Messages.Length == 0, "private, server, unknown, other channel and connection messages excluded");
        Send("textMessage", new { connectionId = 8, targetMode = 2, invoker = new { id = 2, name = "Luna" },
            message = "[b]集合[/b]\r\n[url=https://example.invalid]GO[/url]\u202e!" });
        Check(View().Messages is [{ Name: "Luna", Text: "集合 GO!" }], "channel message, plain text, bounded markup");
        Check(View(elapsed: 15).Messages.Length == 0 && View(elapsed: 100, history: true).Messages.Length == 1, "expiry and history");
        state.Pin(12);
        Check(View().Messages.Single().Text == "separate", "pinned server isolated");
        state.Pin(null);
        for (int i = 0; i < 112; i++) Send("textMessage", new { connectionId = 8, targetMode = "2", message = i.ToString() });
        Check(state.Read().Messages.Length == 100 && View().Messages.Length == 4 && View(history: true).Messages.Length == 8, "message caps");
        Move(1, 15, 9);
        Check(state.Read().Messages.Length == 0 && state.Read().Moves.Length == 0 && state.Read().Members.Length == 1, "own channel changed");
        Send("connectStatusChanged", new { connectionId = 8, status = 0 });
        Check(state.Read().Current?.ConnectionId == 12, "disconnect fallback");
        Send("connectStatusChanged", new { connectionId = 12, status = 0 });
        Check(state.Read().Current == null, "empty state");
        Send("connectStatusChanged", new { connectionId = 17, status = 2, info = new { clientId = 9, serverName = "Test" } });
        Send("clientMoved", new { connectionId = 17, clientId = 9, newChannelId = "42", properties = new { nickname = "我" } });
        Send("clientMoved", new { connectionId = 17, clientId = 2, newChannelId = "42", properties = new { nickname = "A" } });
        Send("channels", new { connectionId = 17, info = new { rootChannels = new[] { new { id = "42", properties = new { name = "房间" } } } } });
        Send("connectStatusChanged", new { connectionId = 17, status = 4 });
        Check(state.Read().Current is { Channel: "房间", Count: 2 } && View().Moves.Length == 0, "cold connect without fake joins");
        state.CaptureMessages = false;
        Send("textMessage", new { connectionId = 17, targetMode = 2, message = "discard" });
        Check(state.Read().Messages.Length == 0, "capture disabled");
        Feed(state, """{"type":"auth","status":{"code":3}}""");
        Check(!state.Authenticated && state.Read().Current == null, "denial clears model");
        var temp = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
        try
        {
            new Options { Mode = VoiceMode.Everyone, Port = -5, Scale = 666, IdlePercent = 1 }.Save(temp);
            Check(Options.Load(temp) is { Mode: VoiceMode.Everyone, Port: 5899, Scale: 165, IdlePercent: 15 }, "settings normalized");
            File.WriteAllText(temp, "{oops");
            Check(Options.Load(temp) == new Options(), "corrupt settings recovery");
        }
        finally { File.Delete(temp); }
    }

    private static async Task WireTest()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        var token = cts.Token;
        using var server = new TcpListener(IPAddress.Loopback, 0);
        server.Start();
        var port = ((IPEndPoint)server.LocalEndpoint).Port;
        var state = new ChannelState();
        var client = RemoteClient.ListenCore(port, "test-value", _ => { }, e => state.Apply(e, Time), null, token);
        using var peer = await server.AcceptTcpClientAsync(token);
        using var stream = peer.GetStream();
        using var reader = new StreamReader(stream, Encoding.ASCII, false, 4096, true);
        var key = "";
        while (await reader.ReadLineAsync(token) is { Length: > 0 } header)
            if (header.StartsWith("Sec-WebSocket-Key:", StringComparison.OrdinalIgnoreCase))
                key = header.Split(':')[1].Trim();
        var response = Convert.ToBase64String(SHA1.HashData(Encoding.ASCII.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
        await stream.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 101 Switching Protocols\r\nConnection: Upgrade\r\nUpgrade: websocket\r\nSec-WebSocket-Accept: " + response + "\r\n\r\n"), token);
        using var ws = WebSocket.CreateFromStream(stream, true, null, TimeSpan.FromSeconds(30));
        var buf = new byte[8192];
        var reply = await ws.ReceiveAsync(buf.AsMemory(), token);
        using var doc = JsonDocument.Parse(buf.AsMemory(0, reply.Count));
        Check(doc.RootElement.Field("payload").Field("content").Str("apiKey") == "test-value", "auth sent");
        var json = Encoding.UTF8.GetBytes(Auth + new string(' ', 48000));
        await ws.SendAsync(json.AsMemory(0, 30), WebSocketMessageType.Text, false, token);
        await ws.SendAsync(json.AsMemory(30), WebSocketMessageType.Text, true, token);
        await ws.SendAsync("{"u8.ToArray().AsMemory(), WebSocketMessageType.Text, true, token);
        await ws.SendAsync("""{"type":"talkStatusChanged","payload":{"connectionId":8,"clientId":1,"status":1}}"""u8.ToArray().AsMemory(), WebSocketMessageType.Text, true, token);
        await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "", token);
        await client;
        Check(state.Read().Members.Count(m => m.Talking) == 2, "fragmented, large, malformed and subsequent frames");
        LinkStatus? blocked = null;
        await RemoteClient.Listen(port, "fake-key", x => blocked = x, _ => { }, token);
        Check(blocked == LinkStatus.WrongEndpoint, "refuse unrelated local process");
    }

    private static async Task Live()
    {
        Check(TeamSpeakProcess.Find() != null, "installed TeamSpeak running");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var state = new ChannelState();
        var key = Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(Files.Key), null, DataProtectionScope.CurrentUser));
        await RemoteClient.Listen(Options.Load(Files.Settings).Port, key, x => Console.WriteLine("Remote: " + x), e =>
        {
            if (e.Str("type") != "auth") return;
            state.Apply(e, DateTimeOffset.Now);
            var next = e.Field("payload").Str("apiKey");
            if (next.Length > 0 && next != key)
                Files.AtomicWrite(Files.Key, ProtectedData.Protect(Encoding.UTF8.GetBytes(next), null, DataProtectionScope.CurrentUser));
            timeout.Cancel();
        }, timeout.Token);
        Check(state.Authenticated, "live auth");
        var snap = state.Read();
        Check(snap.Current == null || snap.Members.Count(x => x.IsSelf) == 1, "correct channel");
        Console.WriteLine($"Live auth OK, rooms={snap.Rooms.Length}, members={snap.Members.Length}, names resolved={snap.Members.All(m => !m.Name.StartsWith("用户 "))}");
    }
}
