using System.Globalization;

namespace Teamspeak6Overlay;

internal sealed record Plate(DrawingGroup Art, double Width, double Height);
internal sealed record Layer(Plate Plate, Rect Bounds, double Zoom);
internal sealed record Layout(Layer? Voice, Layer? Chat);

internal static class HudPainter
{
    private static readonly Typeface Normal = Typeface(FontWeights.Normal);
    private static readonly Typeface Medium = Typeface(FontWeights.SemiBold);
    private static Typeface Typeface(FontWeight weight) => new(new FontFamily("Segoe UI Variable Text, Microsoft YaHei UI, Segoe UI"),
        FontStyles.Normal, weight, FontStretches.Normal);
    private static readonly Brush White = Hex("#F9FBFF");
    private static readonly Brush Mint = Hex("#63FFD0");
    private static readonly Brush Violet = Hex("#C1BCFF");
    private static readonly Brush Muted = Hex("#B3BACC");
    private static readonly Brush Dark = Hex("#DF101421");
    private static readonly Brush Idle = Hex("#DE111522");
    private static readonly Brush Outline = Hex("#32FFFFFF");
    private static readonly Brush Coral = Hex("#FFAB96");
    private static readonly Brush ActiveEdge = Hex("#A963FFD0");
    private static readonly Brush SelfBadge = Hex("#28FFFFFF");
    private static readonly Brush NoticeBackground = Hex("#D0121624");
    private static readonly Brush ChatBackground = Hex("#E0101421");
    private static readonly int[] Levels = [5, 11, 17, 8, 12];
    private static readonly Brush[] Names = [Violet, Hex("#8CD7FF"), Hex("#FFCA98"), Hex("#F8AADE"), Mint];

    private static SolidColorBrush Hex(string color)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color)!);
        brush.Freeze();
        return brush;
    }

    private static FormattedText Text(string label, double font, Brush brush, double max = 400,
        bool bold = false, int lines = 1) =>
        new(label, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, bold ? Medium : Normal, font, brush, 1)
        {
            MaxTextWidth = Math.Max(1, max), MaxLineCount = lines, Trimming = TextTrimming.CharacterEllipsis
        };

    private static Brush Accent(string name)
    {
        uint hash = 0;
        foreach (var ch in name) hash = hash * 31 + ch;
        return Names[hash % Names.Length];
    }

    private static void CenterLine(DrawingContext dc, FormattedText text, double x, double center) =>
        dc.DrawText(text, new Point(x, Math.Round(center - text.Height / 2)));

    private static void Back(DrawingContext dc, double x, double y, double w, double h, Brush bg, Brush? edge = null) =>
        dc.DrawRoundedRectangle(bg, new Pen(edge ?? Outline, 1), new Rect(x + .5, y + .5, w - 1, h - 1), 9, 9);

    private static void Wave(DrawingContext dc, double x, double y)
    {
        for (int i = 0; i < Levels.Length; i++)
            dc.DrawRoundedRectangle(Mint, null, new(x + i * 3.6, y - Levels[i] / 2d, 2.2, Levels[i]), 1.1, 1.1);
    }

    private static void MutedIcon(DrawingContext dc, double x, double y, bool sound)
    {
        dc.PushTransform(new TranslateTransform(x, y));
        var p = new Pen(White, 1.5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        dc.DrawGeometry(null, p, Geometry.Parse(sound
            ? "M2,11 L2,8 C2,-1 16,-1 16,8 L16,12 M2,9 H5 V15 H2 Z M16,9 H13 V15 H16 Z"
            : "M6,5 L6,4 C6,0 12,0 12,4 L12,9 M3,8 C3,16 15,16 15,8 M9,14 V17 M6,17 H12"));
        dc.DrawLine(p, new(1, 1), new(17, 17));
        dc.Pop();
    }

    private static void Person(DrawingContext dc, Member member, double x, double y, double width, double idle)
    {
        bool on = member.Talking;
        if (!on) dc.PushOpacity(idle);
        Back(dc, x, y, width, 36, on ? Dark : Idle, on ? ActiveEdge : Outline);
        Brush accent = on ? Mint : Accent(member.Name);
        if (on) dc.DrawRoundedRectangle(Mint, null, new(x + 1, y + 9, 3, 18), 1.5, 1.5);
        dc.PushOpacity(.18);
        dc.DrawEllipse(accent, null, new(x + 22, y + 18), 11.5, 11.5);
        dc.Pop();
        var initial = member.Name.Length == 0 ? "?" : StringInfo.GetNextTextElement(member.Name).ToUpperInvariant();
        var glyph = Text(initial, 12, accent, 21, true);
        CenterLine(dc, glyph, x + 22 - glyph.Width / 2, y + 17.5);
        var badge = Text(L.T("Self"), 10.5, White, 27);
        double badgeWidth = Math.Ceiling(badge.Width) + 8;
        var nick = Text(member.Name, 14.5, White, width - (member.IsSelf ? 86 + badgeWidth : 78), true);
        CenterLine(dc, nick, x + 42, y + 17.5);
        if (member.IsSelf)
        {
            double badgeX = Math.Min(x + width - 37 - badgeWidth, x + 49 + nick.Width);
            dc.DrawRoundedRectangle(SelfBadge, null, new(badgeX, y + 10, badgeWidth, 16), 4, 4);
            CenterLine(dc, badge, badgeX + 4, y + 18);
        }
        if (on) Wave(dc, x + width - 28, y + 18);
        else if (member.MicrophoneMuted || member.SoundMuted)
            MutedIcon(dc, x + width - 28, y + 9, member.SoundMuted);
        else
            dc.DrawEllipse(Muted, null, new(x + width - 19, y + 18), 2.5, 2.5);
        if (!on) dc.Pop();
    }

    private static void Notice(DrawingContext dc, Move move, double x, double y, double width)
    {
        Back(dc, x, y, width, 29, NoticeBackground);
        var accent = move.Joined ? Mint : Coral;
        dc.PushTransform(new TranslateTransform(x + 10, y + 6));
        var pen = new Pen(accent, 1.7) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        dc.DrawGeometry(null, pen, Geometry.Parse(move.Joined
            ? "M10,2 H15 V15 H10 M1,8 H11 M7,4 L11,8 7,12"
            : "M10,2 H15 V15 H10 M1,8 H11 M5,4 L1,8 5,12"));
        dc.Pop();
        var verb = Text(L.T(move.Joined ? "Joined" : "Left"), 12, accent, Math.Min(110, width - 80));
        var nick = Text(move.Name, 12.5, White, width - 50 - verb.Width, true);
        CenterLine(dc, nick, x + 33, y + 14);
        CenterLine(dc, verb, x + nick.Width + 41, y + 14);
    }

    private static Plate? Voice(Display display, Options options, double maxWidth, double maxHeight)
    {
        if (display.Members.Length + display.Moves.Length == 0) return null;
        double width = 188;
        foreach (var item in display.Members)
        {
            width = Math.Max(width, Math.Ceiling(Text(item.Name, 14.5, White, 200, true).Width) + (item.IsSelf ? 111 : 82));
            if (width >= 254) { width = 254; break; }
        }
        width = Math.Min(width, Math.Max(145, maxWidth));
        double notices = display.Moves.Length * 33;
        int rows = Math.Max(1, (int)((maxHeight - notices + 4) / 40));
        int cols = Math.Max(1, (int)((maxWidth + 6) / (width + 6)));
        int capacity = rows * cols;
        int count = display.Members.Length;
        bool overflow = count > capacity;
        var shown = overflow ? display.Members.OrderByDescending(m => m.Talking).Take(Math.Max(1, capacity - 1)).ToArray() : display.Members;
        int occupied = Math.Max(1, (int)Math.Ceiling(Math.Min(capacity, count) / (double)rows));
        double totalWidth = occupied * (width + 6) - 6;
        double listHeight = Math.Min(count, rows) * 40;
        double height = listHeight + notices - 4;
        var art = new DrawingGroup();
        using (var dc = art.Open())
        {
            for (int i = 0; i < shown.Length; i++)
                Person(dc, shown[i], i / rows * (width + 6), i % rows * 40, width, options.IdlePercent / 100d);
            if (overflow && capacity > 1)
            {
                int n = shown.Length;
                double x = n / rows * (width + 6), y = n % rows * 40;
                Back(dc, x, y, width, 36, Idle);
                CenterLine(dc, Text(L.T("Overflow", count - n), 13, Muted, width - 25), x + 14, y + 18);
            }
            bool right = options.VoiceCorner is Corner.TopRight or Corner.BottomRight;
            for (int i = 0; i < display.Moves.Length; i++)
                Notice(dc, display.Moves[i], right ? totalWidth - width : 0, listHeight + i * 33, width);
        }
        art.Freeze();
        return new(art, totalWidth, height);
    }

    private static Plate? Chat(Display display, Options options, string channel, bool history, double maxWidth, double maxHeight)
    {
        if (!options.ShowChat || display.Messages.Length == 0 && !history) return null;
        double width = Math.Clamp(maxWidth, 205, 324);
        var lines = new List<(FormattedText Sender, FormattedText Stamp, FormattedText Content)>();
        double height = 36;
        foreach (var item in display.Messages.Reverse())
        {
            var body = Text(item.Text, 13.5, White, width - 30, false, history ? 4 : 3);
            if (height + 31 + body.Height > maxHeight && lines.Count > 0) break;
            lines.Add((Text(item.Name, 12.5, Accent(item.Name), width - 92, true),
                Text(item.Time.ToLocalTime().ToString("HH:mm"), 11, Muted), body));
            height += 31 + Math.Ceiling(body.Height);
        }
        if (lines.Count == 0) height += 36;
        height += 4;
        var art = new DrawingGroup();
        using (var dc = art.Open())
        {
            Back(dc, 0, 0, width, height, ChatBackground);
            CenterLine(dc, Text("#", 16, Violet, 18, true), 13, 16);
            var tag = Text(L.T(history ? "History" : "Chat"), 11, Muted, 92);
            CenterLine(dc, Text(channel.Length > 0 ? channel : L.T("Chat"), 12.5, White, width - 57 - tag.Width, true), 31, 17);
            CenterLine(dc, tag, width - 14 - tag.Width, 17);
            dc.DrawLine(new Pen(Outline, 1), new(13, 33.5), new(width - 13, 33.5));
            double y = 40;
            if (lines.Count == 0) dc.DrawText(Text(L.T("Empty"), 13, Muted, width - 28), new(14, y + 3));
            foreach (var line in lines.AsEnumerable().Reverse())
            {
                dc.DrawText(line.Sender, new(14, y));
                dc.DrawText(line.Stamp, new(width - 14 - line.Stamp.Width, y + 1));
                dc.DrawText(line.Content, new(14, y + 18));
                y += Math.Ceiling(line.Content.Height) + 31;
            }
        }
        art.Freeze();
        return new(art, width, height);
    }

    public static Layout Compose(Display display, Options options, string channel, bool history, Size area)
    {
        double margin = Math.Min(options.Margin, Math.Min(area.Width, area.Height) / 6);
        // Even the most constrained layout needs one speaker, an overflow row,
        // three notices, and one four-line message with its channel header.
        bool hasChat = options.ShowChat && (display.Messages.Length > 0 || history);
        double voiceMinimum = display.Moves.Length * 33 + Math.Min(display.Members.Length, 2) * 40;
        double minHeight = Math.Max(185, voiceMinimum + (hasChat ? 170 : 0));
        double zoom = Math.Min(options.Scale / 100d, Math.Min((area.Width - 2 * margin) / 210, (area.Height - 2 * margin) / minHeight));
        if (zoom < .1) return new(null, null);
        double width = (area.Width - margin * 2) / zoom, height = (area.Height - margin * 2) / zoom;
        bool sameSide = Right(options.VoiceCorner) == Right(options.TextCorner);
        bool sameCorner = options.VoiceCorner == options.TextCorner;
        bool narrow = width < 324 + 188 + 12;
        double chatBudget = Math.Min(height * (history ? .65 : .49), height - (sameSide || narrow ? voiceMinimum + 12 : 0));
        var chat = Chat(display, options, channel, history, width, chatBudget);
        double reserve = chat == null ? 0 : chat.Height + 10;
        double maxVoiceWidth = chat == null || sameSide ? width : width - chat.Width - 12;
        bool stack = sameSide || maxVoiceWidth < 188;
        var voice = Voice(display, options, stack ? width : maxVoiceWidth, height - (stack ? reserve : 0));
        Layer? Place(Plate? plate, Corner corner, double offset)
        {
            if (plate == null) return null;
            var w = plate.Width * zoom;
            var h = plate.Height * zoom;
            double x = Right(corner) ? area.Width - w - margin : margin;
            double y = corner is Corner.BottomLeft or Corner.BottomRight ? area.Height - h - margin - offset : margin + offset;
            return new(plate, new Rect(Math.Max(0, Math.Floor(x)), Math.Max(0, Math.Floor(y)), w, h), zoom);
        }
        bool sameEdge = (options.VoiceCorner is Corner.TopLeft or Corner.TopRight) ==
                        (options.TextCorner is Corner.TopLeft or Corner.TopRight);
        var shift = (sameCorner || stack && sameEdge) && voice != null ? (voice.Height + 10) * zoom : 0;
        var first = Place(voice, options.VoiceCorner, 0);
        var second = Place(chat, options.TextCorner, shift);
        static Box Region(Layer? l) => l is null ? default : new(l.Bounds.X, l.Bounds.Y, l.Bounds.Width, l.Bounds.Height);
        static Layer? At(Layer? l, Box b) => l is null ? null : l with { Bounds = new Rect(b.X, b.Y, b.W, b.H) };
        var boxes = Placement.Adjust(options, area.Width, area.Height, Region(first), Region(second));
        return new(At(first, boxes.Voice), At(second, boxes.Chat));
    }

    private static bool Right(Corner corner) => corner is Corner.TopRight or Corner.BottomRight;

    public static void Draw(DrawingContext dc, Layer? layer, bool atOrigin = false)
    {
        if (layer == null) return;
        if (!atOrigin) dc.PushTransform(new TranslateTransform(layer.Bounds.X, layer.Bounds.Y));
        dc.PushTransform(new ScaleTransform(layer.Zoom, layer.Zoom));
        dc.DrawDrawing(layer.Plate.Art);
        dc.Pop();
        if (!atOrigin) dc.Pop();
    }
}
