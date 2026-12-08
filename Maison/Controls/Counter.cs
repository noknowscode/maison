using Microsoft.UI.Xaml.Controls;

namespace Maison.Controls;

/// <summary>A number that counts to its new value instead of swapping, so a change you caused reads as movement:
/// the Home score rising after you tick something off. Bind <c>Counter.Value</c> instead of <c>Text</c>.
/// Only whole numbers count; anything else, the first value, and reduced motion set the text at once. The digits are
/// monospaced, so the width holds steady while it counts.</summary>
public static class Counter
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.RegisterAttached(
        "Value", typeof(string), typeof(Counter), new PropertyMetadata(null, OnValue));
    public static string? GetValue(DependencyObject d) => (string?)d.GetValue(ValueProperty);
    public static void SetValue(DependencyObject d, string? v) => d.SetValue(ValueProperty, v);

    static void OnValue(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TextBlock tb) return;
        var to = e.NewValue as string ?? "";
        // count from what is on screen now, so a second change mid-count carries on from there
        if (!int.TryParse(tb.Text, out var from) || !int.TryParse(to, out var target) || from == target || tb.ActualWidth <= 0)
        {
            Motion.Stop(tb);   // a count in flight ends here
            tb.Text = to; return;
        }
        // bigger jumps take a little longer, within the celebrate range
        var ms = (int)Math.Clamp(Motion.Count * (0.7 + Math.Abs(target - from) / 40.0), Motion.Count * 0.7, Motion.Count * 1.4);
        Motion.Tween(tb, ms, Motion.Smooth, k => tb.Text = ((int)Math.Round(from + (target - from) * k)).ToString(), () => tb.Text = to);
    }
}
