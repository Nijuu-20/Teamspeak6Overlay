namespace Teamspeak6Overlay.Core;

internal readonly record struct Box(double X, double Y, double W, double H)
{
    public bool Overlaps(Box b) => W > 0 && H > 0 && b.W > 0 && b.H > 0 &&
        X < b.X + b.W && X + W > b.X && Y < b.Y + b.H && Y + H > b.Y;
}

internal static class Placement
{
    internal static (Box Voice, Box Chat) Adjust(Options prefs, double width, double height, Box voice, Box chat)
    {
        static double Within(double a, double max) => Math.Clamp(a, 0, Math.Max(0, Math.Floor(max)));
        Box Clamp(Box r, int dx, int dy) => r with
        {
            X = Within(Math.Floor(r.X) + (prefs.FineTune ? dx : 0), width - r.W),
            Y = Within(Math.Floor(r.Y) + (prefs.FineTune ? dy : 0), height - r.H)
        };
        var v = Clamp(voice, prefs.VoiceX, prefs.VoiceY);
        var c = Clamp(chat, prefs.ChatX, prefs.ChatY);
        if (!v.Overlaps(c)) return (v, c);

        // Prefer the requested voice position. If neither side can fit the
        // chat, move the pair just enough to keep both inside the screen.
        (Box Voice, Box Chat) result = (Clamp(voice, 0, 0), Clamp(chat, 0, 0));
        double min = double.PositiveInfinity;
        void Try(Box a, Box b)
        {
            if (a.Overlaps(b)) return;
            double score = 3 * (Math.Abs(a.X - v.X) + Math.Abs(a.Y - v.Y)) +
                Math.Abs(b.X - c.X) + Math.Abs(b.Y - c.Y);
            if (score < min) { min = score; result = (a, b); }
        }
        double dx = Math.Min(8, Math.Floor(width - Math.Ceiling(v.W) - Math.Ceiling(c.W)));
        double dy = Math.Min(8, Math.Floor(height - Math.Ceiling(v.H) - Math.Ceiling(c.H)));
        if (dy >= 1)
        {
            double top = Math.Min(v.Y, height - Math.Ceiling(v.H) - Math.Ceiling(c.H) - dy);
            double bottom = Math.Max(v.Y, Math.Ceiling(c.H) + dy);
            Try(v with { Y = Math.Floor(top) }, c with { Y = Math.Floor(top) + Math.Ceiling(v.H) + dy });
            Try(v with { Y = bottom }, c with { Y = bottom - Math.Ceiling(c.H) - dy });
        }
        if (dx >= 1)
        {
            double left = Math.Min(v.X, width - Math.Ceiling(v.W) - Math.Ceiling(c.W) - dx);
            double right = Math.Max(v.X, Math.Ceiling(c.W) + dx);
            Try(v with { X = Math.Floor(left) }, c with { X = Math.Floor(left) + Math.Ceiling(v.W) + dx });
            Try(v with { X = right }, c with { X = right - Math.Ceiling(c.W) - dx });
        }
        return result;
    }
}
