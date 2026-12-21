using System;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Teamspeak6Overlay.Core;

namespace Teamspeak6Overlay.Tests;

internal static partial class Program
{
    private static void CheckLocalizations()
    {
        Check(L.FromCulture("ko-KR") == "ko-KR" && L.FromCulture("zh-HK") == "zh-TW" &&
            L.FromCulture("es-MX") == "es-ES" && L.FromCulture("ja-JP") == "en-US", "locale mapping and fallback");
        L.Select("en-US");
        var reference = L.Items;
        foreach (var (code, _) in L.Languages)
        {
            L.Select(code);
            Check(L.Items.Keys.Order().SequenceEqual(reference.Keys.Order()), "complete language " + code);
            foreach (var (key, text) in L.Items)
            {
                Check(text.Length != 0 && !text.Contains('\uFFFD') && L.T(key, 42).Length > 0 &&
                    Regex.Matches(text, @"\{\d+\}").Select(m => m.Value).Order().SequenceEqual(
                        Regex.Matches(reference[key], @"\{\d+\}").Select(m => m.Value).Order()), code + "/" + key);
            }
        }
        L.Select("zh-CN");
        var corrected = new Options
        {
            VoiceX = int.MinValue, ChatY = int.MaxValue, Output = (OutputMode)200, Language = "xx"
        }.Normalize();
        Check(corrected is { VoiceX: -Options.OffsetLimit, ChatY: Options.OffsetLimit, Language: "", Output: OutputMode.Desktop },
            "safe settings");
    }

    private static void TestRtss()
    {
        string name = @"Local\Teamspeak6Overlay.Tests." + Guid.NewGuid().ToString("N");
        var writer = new RtssChannel(name);
        Check(writer.Publish("", 0) == RtssState.Missing, "missing host");
        const int stride = 256 + 256 + 4096 + 262144 + 32768;
        const int osd = 1024;
        const int owner = osd + 2 * stride + 256;
        const int ex = osd + 2 * stride + 512;
        const int big = ex + 4096 + 262144;
        const uint pid = 1717;
        using var map = MemoryMappedFile.CreateNew(name, osd + 3 * stride);
        using var view = map.CreateViewAccessor();
        Check(writer.Publish("bad header", pid) == RtssState.Unsupported, "reject missing signature");
        view.Write(0, 0x52545353);
        view.Write(4, 0x20014);
        view.Write(8, 400);
        view.Write(12, 128);
        view.Write(16, 2);
        view.Write(20, stride);
        view.Write(24, osd);
        view.Write(28, 3);
        view.Write(128, pid);
        view.Write(36, 2);
        view.Write(osd + 256, (byte)'R');
        view.Write(osd + stride + 256, (byte)'O');
        Check(writer.Publish("abc", 44) == RtssState.Standby && view.ReadInt32(32) == 0, "background game skipped");
        Check(writer.Publish("abc", pid) == RtssState.Published && view.ReadInt32(32) == 1 &&
            view.ReadByte(owner) == 'T' && view.ReadByte(big) == 'a' && view.ReadByte(ex) == 0, "v2.20 large slot");
        Check(view.ReadInt32(36) == 2 && writer.PendingClear, "preserve other lock bits");
        writer.Publish("abc", pid);
        Check(view.ReadInt32(32) == 1, "no idle redraw");
        view.Write(36, 3);
        Check(writer.Publish("def", pid) == RtssState.Busy && view.ReadByte(big) == 'a' && view.ReadInt32(36) == 3,
            "never break existing lock");
        view.Write(36, 2);
        writer.Publish("", pid);
        Check(view.ReadByte(owner) == 0 && view.ReadByte(big) == 0 && view.ReadInt32(32) == 2, "release and scrub on hide");
        Check(view.ReadByte(osd + 256) == 'R' && view.ReadByte(osd + stride + 256) == 'O', "preserve reserved and third-party slots");
        view.Write(owner, (byte)'Z');
        Check(writer.Publish("abc", pid) == RtssState.NoSlot, "no overwrite on full");
        view.Write(owner, (byte)0);
        view.Write(4, 0x2000e);
        Check(writer.Publish("def", pid) == RtssState.Published && view.ReadByte(ex) == 'd', "v2.14 extended slot");
        writer.Publish("d", pid);
        Check(view.ReadByte(ex + 1) == 0 && view.ReadByte(ex + 2) == 0, "short updates leave no old text");
        writer.Publish("Q", 12);
        Check(view.ReadByte(owner) == 0 && !writer.PendingClear, "foreground change clears");
        writer.Publish("abc\n" + new string('Z', 6000), pid);
        Check(view.ReadByte(ex + 3) == 0 && view.ReadByte(ex + 2) == 'c', "limit to complete lines");
        writer.Clear();
        Check(view.ReadByte(ex) == 0 && view.ReadByte(owner) == 0, "clear on exit");
        view.Write(28, int.MaxValue);
        Check(writer.Publish("bad", pid) == RtssState.Unsupported, "invalid dimensions");
        view.Write(28, 3);
        view.Write(24, 128);
        Check(writer.Publish("bad", pid) == RtssState.Unsupported, "reject overlaps with applications");
        view.Write(24, osd);
        view.Write(4, 0x20007);
        Check(writer.Publish("bad", pid) == RtssState.Unsupported, "skip non-locking versions");

        // A separate v2.21 table contains a full app record with real offsets.
        const int game = 128, data = 12800;
        using var gameMap = MemoryMappedFile.CreateNew(name + "-target", data + 2 * stride);
        using var info = gameMap.CreateViewAccessor();
        info.Write(0, 0x52545353);
        info.Write(4, 0x20015);
        info.Write(8, 12416);
        info.Write(12, game);
        info.Write(16, 1);
        info.Write(20, stride);
        info.Write(24, data);
        info.Write(28, 2);
        info.Write(game, pid);
        info.Write(game + 316, 1);
        info.Write(game + 320, 1);
        info.Write(game + 324, 2);
        info.Write(game + 9224, 2560);
        info.Write(game + 9228, 1440);
        var current = new RtssChannel(name + "-target");
        Check(current.Publish(0, _ => throw new Exception("Not a game")) == RtssState.Standby &&
              current.Publish(900, _ => throw new Exception("Not a game")) == RtssState.Standby, "no render for unknown apps");
        Check(current.Publish(pid, t =>
        {
            Check(t == new RtssTarget(2560, 1440, 2, 1, 1, true), "render size, origin, zoom");
            Check(info.ReadInt32(36) == 0, "do not render under the host lock");
            return "valid";
        }) == RtssState.Published, "host dimensions");
        info.Write(game + 324, -42);
        info.Write(game + 9228, int.MaxValue);
        Check(current.Publish(pid, t =>
        {
            Check(t.Width == 0 && t.Height == 0 && t.Zoom == 1, "invalid game dimensions rejected");
            info.Write(game, 0);
            return "stale";
        }) == RtssState.Standby && info.ReadByte(data + stride + 256) == 0, "no stale frame after game exit");
        var state = new Snapshot(new(1, 1, "s", "c", 2), [],
            [new(1, "Nova<C=DEAD>", true), new(2, "Idle%TIME%", false)],
            [new("Fox", true, Time)], [new("A", "hey<P=999,1>\r\nend", Time)]);
        var opts = new Options { FineTune = true, VoiceX = 12, VoiceY = -10 };
        string Format(Options p, int age = 0) => RtssText.Format(
            Display.Select(state, p, Time.AddSeconds(age), false), p, "c", false, 1920, 1080);
        var text = Format(opts);
        Check(text.Contains("<P=40,18>") && text.Contains(">> Nova") && text.Contains("Fox") && text.Contains("hey") &&
            !text.Contains("Idle") && !text.Contains("<C=DEAD>") && !text.Contains("<P=999") && !text.Contains('\r'), "mode 1 and safe markup");
        var everyone = Format(opts with { Mode = VoiceMode.Everyone });
        Check(everyone.Contains("<C=5EE0E4F2>") && everyone.Contains("Idle") && !everyone.Contains("%"), "mode 2 opacity and macro safety");
        Check(!Format(opts, 15).Contains("Fox") && !Format(opts, 15).Contains("hey") &&
            Format(opts with { Visible = false }) == "", "expired messages and hidden display");
    }

    private static async Task BrowserTests()
    {
        const string token = "123456789012345678901234567890123456789012345678";
        using var feed = new BrowserFeed(token, 0);
        var address = new Uri(feed.Link);
        using var http = new HttpClient(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false })
        {
            BaseAddress = address, Timeout = TimeSpan.FromSeconds(4)
        };
        using var page = await http.GetAsync("/");
        string html = await page.Content.ReadAsStringAsync();
        using var launch = new HttpRequestMessage(HttpMethod.Get, "/");
        launch.Headers.Add("Sec-Fetch-Site", "cross-site");
        using var shell = await http.SendAsync(launch);
        Check(shell.IsSuccessStatusCode && !feed.Paired, "external navigation can load only the empty shell");
        Check(address.IsLoopback && page.IsSuccessStatusCode && html.Contains("X-Overlay") && !html.Contains(token) &&
            !html.Contains("innerHTML") && page.Headers.Contains("Content-Security-Policy"), "browser page, no credential or HTML interpolation");
        static HttpRequestMessage Frame(string? key = token)
        {
            var req = new HttpRequestMessage(HttpMethod.Get, "/frame");
            if (key != null) req.Headers.Add("X-Overlay", key);
            return req;
        }
        feed.Publish("""{"data":"synthetic"}"""u8.ToArray());
        foreach (string? bad in new string?[] { null, token[..^1], "invalid" })
        {
            using var request = Frame(bad);
            using var denied = await http.SendAsync(request);
            Check(denied.StatusCode == HttpStatusCode.Forbidden && !feed.Paired, "deny invalid display token");
        }
        foreach (var attack in new[] { "Host", "Origin", "Sec-Fetch-Site" })
        {
            using var request = Frame();
            request.Headers.Add(attack, attack == "Host" ? "other.invalid" : attack == "Origin" ? "https://other.invalid" : "cross-site");
            using var denied = await http.SendAsync(request);
            Check(denied.StatusCode == HttpStatusCode.Forbidden && !feed.Paired, "deny other origins " + attack);
        }
        using var auth = Frame();
        auth.Headers.Add("X-Viewport", "640x480");
        using var response = await http.SendAsync(auth);
        Check(response.IsSuccessStatusCode && (await response.Content.ReadAsStringAsync()).Contains("synthetic") &&
              response.Headers.CacheControl?.NoStore == true && feed.Paired && feed.Size == (640, 480), "actual HTTP frame and pairing");
        using var repeated = Frame();
        repeated.Headers.Add("X-Last", response.Headers.GetValues("X-Frame-Id").Single());
        repeated.Headers.Add("X-Viewport", "999999x1");
        using var same = await http.SendAsync(repeated);
        Check(same.StatusCode == HttpStatusCode.NoContent && feed.Size == (2560, 180), "no repeat frames and safe viewport");
        feed.Clear();
        using var cleared = await http.SendAsync(Frame());
        Check(await cleared.Content.ReadAsStringAsync() == "{}", "no stale messages");
    }
}
