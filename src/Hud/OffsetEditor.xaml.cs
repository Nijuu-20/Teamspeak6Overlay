using System.Globalization;
using System.Windows.Input;

namespace Teamspeak6Overlay;

internal partial class OffsetEditor : UserControl
{
    private int value;
    public event Action<int>? Changed;
    public OffsetEditor() => InitializeComponent();
    public void Assign(int next, string axis)
    {
        Axis.Text = axis;
        if (next == value && Field.IsKeyboardFocusWithin) return;
        value = next;
        Field.Text = next.ToString(CultureInfo.InvariantCulture);
    }
    private void Apply(int delta)
    {
        int n = int.TryParse(Field.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) ? parsed : value;
        n = Math.Clamp(n + delta, -Options.OffsetLimit, Options.OffsetLimit);
        Field.Text = n.ToString(CultureInfo.InvariantCulture);
        if (value != n) { value = n; Changed?.Invoke(n); }
    }
    private static int Step => Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 10 : 1;
    private void Nudge(object sender, RoutedEventArgs e) => Apply(((Button)sender).Tag.ToString() == "-1" ? -Step : Step);
    private void Commit(object sender, KeyboardFocusChangedEventArgs e) => Apply(0);
    private void FocusField(object sender, KeyboardFocusChangedEventArgs e) => Field.SelectAll();
    private void Keys(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Up or Key.Down or Key.Return or Key.Escape)
        {
            if (e.Key == Key.Escape) Field.Text = value.ToString(CultureInfo.InvariantCulture);
            else Apply(e.Key == Key.Up ? Step : e.Key == Key.Down ? -Step : 0);
            Field.SelectAll();
            e.Handled = true;
        }
    }
}
