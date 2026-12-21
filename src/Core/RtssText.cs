using System.Globalization;
using System.Text;

namespace Teamspeak6Overlay.Core;

internal static class RtssText
{
    internal readonly record struct Line(int X, int Y, string Color, string Text);
    internal sealed record Plan(Box Voice, Box Chat, List<Line> Lines);

    // Replace the RTSS markup and macro delimiters in ALL external strings.
    // Encoding uses replacement fallback, never Windows best-fit conversion.
    internal static string Plain(string value, int cells)
    {
        StringBuilder result = new();
        foreach (var ch in Wire.Label(value, 150).EnumerateRunes())
        {
            cells -= ch.Value switch { '%' => 4, >= 0x2e80 => 2, _ => 1 };
            if (cells < 0) { result.Append(".."); break; }
            result.Append(ch.Value switch { '<' => "(", '>' => ")", '%' => " pct", _ => ch.ToString() });
        }
        return result.ToString();
    }

    internal static string Format(Display display, Options p, string channel, bool history, int width, int height,
        int zoom = 1, int originX = 0, int originY = 0)
    {
        var plan = Compose(display, p, channel, history, width, height);
        var result = new StringBuilder();
        foreach (var row in plan.Lines)
        {
            if (result.Length > 0) result.Append('\n');
            int x = Math.Max(0, row.X / zoom - originX), y = Math.Max(0, row.Y / zoom - originY);
            int size = Math.Clamp(p.Scale * 2 / zoom, 20, 300);
            result.Append(CultureInfo.InvariantCulture,
                $"<P={x},{y}><S={size}><C={row.Color}>{row.Text}<C><S>");
        }
        return result.ToString();
    }

    internal static Plan Compose(Display display, Options p, string channel, bool history, int width, int height)
    {
        if (!p.Visible || width < 120 || height < 90) return new(default, default, []);
        int margin = Math.Min(p.Margin, Math.Min(width, height) / 6);
        int line = Math.Max(14, (int)Math.Ceiling(21 * p.Scale / 100d));
        int cell = Math.Max(7, (int)Math.Ceiling(10 * p.Scale / 100d));
        int rows = Math.Max(2, (height - margin * 2 - 10) / line);
        int chatCells = Math.Max(8, Math.Min(54, (width - margin * 2) / cell - 2));
        var chat = new List<(string Color, string Content)>();
        if (p.ShowChat && (display.Messages.Length > 0 || history))
        {
            chat.Add(("FFC1BCFF", "# " + Plain(channel.Length > 0 ? channel : L.T("Chat"), chatCells - 2)));
            if (display.Messages.Length == 0) chat.Add(("FFB3BACC", Plain(L.T("Empty"), chatCells)));
            int budget = Math.Min(rows / 2, display.Messages.Length);
            foreach (var message in display.Messages.TakeLast(budget))
            {
                string sender = Plain(message.Name, Math.Min(14, chatCells / 3));
                chat.Add(("FFF9FBFF", Plain(sender + "  " + message.Text, chatCells)));
            }
        }
        if (chat.Count > rows - 1) chat.RemoveRange(rows - 1, chat.Count - rows + 1);
        int perColumn = Math.Max(1, rows - chat.Count);
        int maxWidth = width - margin * 2;
        int colWidth = Math.Min(maxWidth, 26 * cell);
        int cols = Math.Max(1, maxWidth / colWidth);
        int nameCells = Math.Max(4, colWidth / cell - 6);
        int maxItems = Math.Min(160, cols * perColumn);
        int moves = Math.Min(display.Moves.Length, Math.Max(0, maxItems - Math.Min(1, display.Members.Length)));
        int capacity = maxItems - moves;
        bool overflow = display.Members.Length > capacity;
        int count = overflow ? Math.Max(1, capacity - 1) : display.Members.Length;
        var voice = new List<(string Color, string Content)>();
        int alpha = (p.IdlePercent * 255 + 50) / 100;
        foreach (var m in overflow ? display.Members.OrderByDescending(m => m.Talking).Take(count) : display.Members.AsEnumerable())
        {
            string prefix = m.Talking ? ">> " : m.MicrophoneMuted || m.SoundMuted ? "x  " : "-  ";
            voice.Add((m.Talking ? "FF63FFD0" : $"{alpha:X2}E0E4F2", prefix + Plain(m.Name, nameCells)));
        }
        if (overflow && capacity > 1) voice.Add(("FFB3BACC", "+ " + (display.Members.Length - count)));
        foreach (var move in display.Moves.TakeLast(moves))
            voice.Add((move.Joined ? "FF63FFD0" : "FFFFAB96", (move.Joined ? "+  " : "-  ") +
                Plain(move.Name + " " + L.T(move.Joined ? "Joined" : "Left"), nameCells)));
        Box Anchor(Corner corner, int w, int h) => new(
            corner is Corner.TopRight or Corner.BottomRight ? width - margin - w : margin,
            corner is Corner.BottomLeft or Corner.BottomRight ? height - margin - h : margin, w, h);
        var (v, c) = Placement.Adjust(p, width, height,
            Anchor(p.VoiceCorner, ((voice.Count + perColumn - 1) / perColumn) * colWidth, line * Math.Min(perColumn, voice.Count)),
            Anchor(p.TextCorner, Math.Min(maxWidth, (chatCells + 2) * cell), line * chat.Count));
        List<Line> result = [];
        void Write(List<(string Color, string Content)> entries, Box box, int limit)
        {
            for (int i = 0; i < entries.Count; ++i)
            {
                var item = entries[i];
                result.Add(new((int)box.X + i / limit * colWidth, (int)box.Y + i % limit * line, item.Color, item.Content));
            }
        }
        Write(voice, v, perColumn);
        Write(chat, c, Math.Max(1, chat.Count));
        return new(v, c, result);
    }
}
