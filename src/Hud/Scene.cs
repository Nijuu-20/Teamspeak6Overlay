using System.Globalization;
using System.Windows.Input;

namespace Teamspeak6Overlay;

/// <summary>Fictional alpine scene with the live overlay renderer, independent of actual room data.</summary>
public sealed class Scene : FrameworkElement
{
    internal Options Preferences { get; set; } = new();
    public bool Exact { get; set; }
    internal Size TargetSize { get; set; } = new(1920, 1080);
    private DrawingGroup? backdrop;
    private Size lastSize;
    private Rect voiceHit, chatHit;
    private Point origin;
    private double ratio = 1;
    private bool draggingVoice;
    private Vector startOffset;
    private Vector voiceOffset, chatOffset;
    internal event Action<bool, int, int>? Moved;

    private bool CanDrag => Exact && Preferences.FineTune;
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (!CanDrag) return;
        var point = e.GetPosition(this);
        bool voice = voiceHit.Contains(point);
        if (!voice && !chatHit.Contains(point)) return;
        startOffset = voice ? voiceOffset : chatOffset;
        draggingVoice = voice;
        origin = point;
        e.Handled = CaptureMouse();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var point = e.GetPosition(this);
        Cursor = CanDrag && (IsMouseCaptured || voiceHit.Contains(point) || chatHit.Contains(point)) ? Cursors.SizeAll : null;
        if (!IsMouseCaptured) return;
        if (!CanDrag || e.LeftButton != MouseButtonState.Pressed) { ReleaseMouseCapture(); return; }
        var delta = startOffset + (point - origin) / ratio;
        Moved?.Invoke(draggingVoice, (int)Math.Round(delta.X), (int)Math.Round(delta.Y));
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (IsMouseCaptured) { ReleaseMouseCapture(); e.Handled = true; }
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        var size = RenderSize;
        if (size.Width < 12 || size.Height < 12) return;
        if (backdrop == null || size != lastSize)
        {
            backdrop = Landscape(size);
            lastSize = size;
        }
        dc.PushClip(new RectangleGeometry(new Rect(size), 13, 13));
        dc.DrawDrawing(backdrop);
        var now = new DateTimeOffset(2026, 1, 10, 20, 46, 0, TimeZoneInfo.Local.GetUtcOffset(new DateTime(2026, 1, 10)));
        var state = Demo.Create(now);
        var prefs = Preferences with
        {
            Visible = true,
            Scale = Math.Clamp((int)Math.Round(Preferences.Scale * size.Width / 537), 47, 113),
            Margin = Math.Min(42, (int)Math.Round(Preferences.Margin * .48)),
            VoiceX = (int)(Preferences.VoiceX * size.Width / TargetSize.Width),
            VoiceY = (int)(Preferences.VoiceY * size.Height / TargetSize.Height),
            ChatX = (int)(Preferences.ChatX * size.Width / TargetSize.Width),
            ChatY = (int)(Preferences.ChatY * size.Height / TargetSize.Height)
        };
        Rect bounds = new(size);
        if (Exact)
        {
            prefs = Preferences with { Visible = true };
            ratio = Math.Min(size.Width / TargetSize.Width, size.Height / TargetSize.Height);
            bounds = new Rect((size.Width - TargetSize.Width * ratio) / 2, (size.Height - TargetSize.Height * ratio) / 2,
                TargetSize.Width * ratio, TargetSize.Height * ratio);
            var mask = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(new Rect(size)), new RectangleGeometry(bounds));
            dc.DrawGeometry(B("#BB0F111E"), null, mask);
            dc.DrawRectangle(null, new Pen(B("#74CAC7FF"), 1), bounds);
            dc.PushTransform(new TranslateTransform(bounds.X, bounds.Y));
            dc.PushTransform(new ScaleTransform(ratio, ratio));
        }
        var display = Display.Select(state, prefs, now, false);
        (Rect Voice, Rect Chat) Compose(Options p, bool draw)
        {
            if (Exact && p.Output == OutputMode.Rtss)
            {
                var plan = RtssText.Compose(display, p, state.Current!.Channel, false, (int)TargetSize.Width, (int)TargetSize.Height);
                if (draw)
                {
                    var face = new Typeface("Consolas, Microsoft YaHei UI, Segoe UI");
                    foreach (var row in plan.Lines)
                    {
                        var label = new FormattedText(row.Text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                            face, 16 * p.Scale / 100d, B("#" + row.Color), 1);
                        dc.DrawText(label, new Point(row.X, row.Y));
                    }
                }
                static Rect ToRect(Box box) => box.W > 0 && box.H > 0 ? new(box.X, box.Y, box.W, box.H) : Rect.Empty;
                return (ToRect(plan.Voice), ToRect(plan.Chat));
            }
            var layout = HudPainter.Compose(display, p, state.Current!.Channel, false, Exact ? TargetSize : size);
            if (draw)
            {
                HudPainter.Draw(dc, layout.Voice);
                HudPainter.Draw(dc, layout.Chat);
            }
            return (layout.Voice?.Bounds ?? Rect.Empty, layout.Chat?.Bounds ?? Rect.Empty);
        }
        var actual = Compose(prefs, true);
        if (Exact) { dc.Pop(); dc.Pop(); }
        if (CanDrag)
        {
            var anchor = Compose(prefs with { FineTune = false }, false);
            Rect Outline(Rect r, Rect initial, string color, out Vector offset)
            {
                offset = default;
                if (r.IsEmpty || initial.IsEmpty) return Rect.Empty;
                offset = r.TopLeft - initial.TopLeft;
                var target = new Rect(bounds.X + r.X * ratio, bounds.Y + r.Y * ratio, r.Width * ratio, r.Height * ratio);
                target.Inflate(3, 3);
                dc.DrawRoundedRectangle(null, new Pen(B(color), 1) { DashStyle = DashStyles.Dash }, target, 3, 3);
                target.Inflate(2, 2);
                return target;
            }
            voiceHit = Outline(actual.Voice, anchor.Voice, "#D163FFD0", out voiceOffset);
            chatHit = Outline(actual.Chat, anchor.Chat, "#DFC1BCFF", out chatOffset);
        }
        dc.Pop();
        dc.DrawRoundedRectangle(null, new Pen(B("#32FFFFFF"), 1), new(.5, .5, size.Width - 1, size.Height - 1), 13, 13);
    }

    private static Color C(string color) => (Color)ColorConverter.ConvertFromString(color)!;
    private static SolidColorBrush B(string color) => new(C(color));
    private static LinearGradientBrush Gradient(string top, string bottom) => new(C(top), C(bottom), 90);
    private static DrawingGroup Landscape(Size size)
    {
        var art = new DrawingGroup();
        using (var dc = art.Open())
        {
            dc.PushTransform(new ScaleTransform(size.Width / 440, size.Height / 340));
            void Draw(string color, string path) => dc.DrawGeometry(B(color), null, Geometry.Parse(path));
            void Shape(Brush brush, string path) => dc.DrawGeometry(brush, null, Geometry.Parse(path));
            var sky = new LinearGradientBrush
            {
                StartPoint = new(.5, 0), EndPoint = new(.5, 1),
                GradientStops =
                [
                    new(C("#243058"), 0), new(C("#655F94"), .30), new(C("#EB9D99"), .60),
                    new(C("#F3B28F"), .7), new(C("#656089"), 1)
                ]
            };
            dc.DrawRectangle(sky, null, new(0, 0, 440, 340));
            var random = new Random(123);
            for (int i = 0; i < 82; i++)
            {
                double r = .18 + random.NextDouble() * .85;
                dc.DrawEllipse(B(i % 3 == 0 ? "#B0FFFFFF" : "#64CFD9FF"), null, new(random.Next(440), random.Next(135)), r, r);
            }
            dc.DrawEllipse(new RadialGradientBrush(C("#65FFB987"), C("#00FFCAAA")), null, new(323, 112), 127, 128);
            dc.DrawEllipse(Gradient("#FFFBE1", "#FFD1AE"), null, new(323, 112), 37, 37);
            Draw("#80DAB6CE", "M170,102 L221,100 240,94 271,98 320,99 289,102Z M295,116 L380,110 408,99 440,102 440,118 328,118Z");
            Draw("#82F0BEB7", "M93,136 L175,131 232,136 258,139 139,138 Z M300,142 L355,133 390,138 440,138 440,144Z");
            Draw("#AC94769E", "M0,169 L38,159 79,182 107,151 125,155 159,140 174,157 209,148 237,168 282,151 293,158 329,137 390,180 440,151 V251 H0Z");
            Shape(Gradient("#575887", "#9485A8"), "M0,116 L25,142 56,126 91,153 124,170 139,162 167,182 198,171 250,189 270,174 309,177 329,166 344,170 393,135 440,145 440,282 0,282Z");
            Draw("#FFC6B5", "M0,116 L24,141 42,135 25,148Z M56,126 L91,153 121,169 75,153 61,139 43,137Z M393,135 L363,170 344,170Z");
            Shape(Gradient("#373E6A", "#69618A"), "M0,145 L55,174 76,167 129,190 159,171 201,195 231,191 260,201 280,182 306,169 335,133 349,126 368,102 379,114 390,133 440,150 V270 H0Z");
            Draw("#BC92A6", "M284,183 L309,159 335,133 349,126 368,102 361,127 347,140 341,158 338,148 317,171 310,168Z");
            Draw("#FFCEBF", "M324,145 L349,126 368,102 380,116 370,111 367,120 362,115 353,135 347,131Z");
            Draw("#544F7A", "M370,111 L382,119 391,134 440,150 440,171 408,153 397,154 374,130Z");
            Draw("#343B65", "M0,165 L33,182 69,192 99,182 146,210 188,204 247,229 276,209 328,196 356,173 391,179 440,148 V280 H0Z");
            Shape(Gradient("#C08CA5", "#515682"), "M0,232 L440,229 V340 H0Z");
            for (int i = 0; i < 46; i++)
            {
                var x = random.Next(80, 371);
                var y = random.Next(230, 288);
                dc.DrawLine(new Pen(B(i % 2 == 1 ? "#68696694" : "#60FFCFAB"), .8),
                    new(x, y), new(x + random.Next(4, 40), y));
            }
            Draw("#232D50", "M0,191 L112,202 125,214 151,216 199,232 249,239 0,249Z M440,173 L380,189 323,195 284,220 240,233 440,234Z");
            void Pine(double x, double y, double h, Brush brush)
            {
                dc.PushTransform(new TranslateTransform(x, y));
                dc.PushTransform(new ScaleTransform(h / 40, h / 40));
                dc.DrawGeometry(brush, null, Geometry.Parse("M0,-40 L-5,-27 -2,-28 -8,-16 -4,-17 -11,-5 -1,-7 -1,0 1,0 1,-7 11,-5 4,-17 8,-16 2,-28 5,-27Z"));
                dc.Pop();
                dc.Pop();
            }
            var farPine = B("#232D50");
            for (int i = 0; i < 95; i++)
            {
                double x = random.Next(0, 440);
                Pine(x, 242 - Math.Abs(220 - x) * .197, random.Next(10, 31), farPine);
            }
            Draw("#151E37", "M0,229 L98,251 200,288 249,299 293,291 361,254 440,246 V340 H0Z");
            Draw("#10182D", "M0,289 L61,277 199,313 295,301 336,277 366,272 440,226 V340 H0Z");
            var nearPine = B("#111A31");
            for (int i = 0; i < 37; i++)
            {
                var x = random.Next(302, 450);
                Pine(x, 315 - (x - 302) * .44, random.Next(37, 93), nearPine);
            }
            Pine(401, 298, 162, B("#0C1428"));
            Pine(374, 318, 125, B("#0C1428"));
            Pine(433, 310, 132, B("#0C1428"));
            var reticle = new Pen(B("#E6FFFFFF"), 1.35);
            foreach (int sign in new[] { -1, 1 })
            {
                dc.DrawLine(reticle, new(220 + 4 * sign, 170), new(220 + 10 * sign, 170));
                dc.DrawLine(reticle, new(220, 170 + 4 * sign), new(220, 170 + 10 * sign));
            }
            dc.DrawEllipse(Brushes.White, null, new(220, 170), 1, 1);
            dc.Pop();
        }
        art.Freeze();
        return art;
    }
}
