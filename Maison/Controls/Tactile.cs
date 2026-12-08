using System.Runtime.CompilerServices;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;

namespace Maison.Controls;

/// <summary>Touch feedback for anything you press, set once in the button and chip styles.
/// Press: the control dips to 0.98 the moment the finger lands. Release: it settles back on a spring.
/// Select: when the press picks something (a chip turns on, or a tile marked <c>Selects</c>), it resolves into place
/// with a small pop instead of a plain settle. A pick usually rebuilds its list, so the chip that ends up selected is a
/// new element in the same slot: the pop goes to whichever chip sits where the finger was, within a moment of the
/// press. Options that load already selected, or that the app sets (Surprise me), stay still.</summary>
public static class Tactile
{
    public static readonly DependencyProperty PressProperty = DependencyProperty.RegisterAttached(
        "Press", typeof(bool), typeof(Tactile), new PropertyMetadata(false, OnPress));
    public static bool GetPress(DependencyObject d) => (bool)d.GetValue(PressProperty);
    public static void SetPress(DependencyObject d, bool v) => d.SetValue(PressProperty, v);

    /// <summary>The control picks something (a tile): releasing it pops into place.</summary>
    public static readonly DependencyProperty SelectsProperty = DependencyProperty.RegisterAttached(
        "Selects", typeof(bool), typeof(Tactile), new PropertyMetadata(false));
    public static bool GetSelects(DependencyObject d) => (bool)d.GetValue(SelectsProperty);
    public static void SetSelects(DependencyObject d, bool v) => d.SetValue(SelectsProperty, v);

    sealed class State { public bool Down; public DateTime At, PopAt; }
    static readonly ConditionalWeakTable<UIElement, State> States = new();
    // the last pick: where it was and when; consumed by the first chip that pops for it
    static Windows.Foundation.Point _pickAt; static DateTime _pickWhen; static bool _pickOpen; static WeakReference<UIElement>? _popped;

    static void OnPress(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not UIElement el || e.NewValue is not true || States.TryGetValue(el, out _)) return;
        States.Add(el, new State());
        // Buttons handle their own pointer events; listen to the handled ones too
        el.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler(Down), true);
        el.AddHandler(UIElement.PointerReleasedEvent, new PointerEventHandler(Up), true);
        el.AddHandler(UIElement.PointerCanceledEvent, new PointerEventHandler(Up), true);
        el.AddHandler(UIElement.PointerCaptureLostEvent, new PointerEventHandler(Up), true);
        if (el is ToggleButton t) t.Checked += Checked;
        if (el is FrameworkElement fe) fe.DataContextChanged += (_, _) => Soon(fe);
    }

    static void Down(object sender, PointerRoutedEventArgs e)
    {
        if (sender is not UIElement el || !States.TryGetValue(el, out var s)) return;
        if (el is Control { IsEnabled: false }) return;
        s.Down = true; s.At = Motion.Now;
        if (el is ToggleButton || GetSelects(el)) { _pickAt = Center(el); _pickWhen = Motion.Now; _pickOpen = true; _popped = null; }
        Motion.Press(el);
    }

    static void Up(object sender, PointerRoutedEventArgs e)
    {
        if (sender is not UIElement el || !States.TryGetValue(el, out var s) || !s.Down) return;
        s.Down = false;
        // a chip's Checked lands before this handler: if it just popped, let the pop play out
        if ((Motion.Now - s.PopAt).TotalMilliseconds < 120) return;
        Motion.Release(el);
        // a tile's pick lands after release, often on a rebuilt tile: look for it once layout settles
        if (el is FrameworkElement fe && GetSelects(el)) Soon(fe);
    }

    // a chip turned on by the press just made: it pops; anything else stays still
    static void Checked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement el) { TryPop(el); Soon(el); }
    }

    // a rebuilt list binds its new chips a layout pass or two after the pick: look again once they have a place
    static void Soon(FrameworkElement el)
    {
        if (!_pickOpen) return;
        var passes = 0;
        void Check(object? s, object e) { if (TryPop(el) || ++passes > 3) el.LayoutUpdated -= Check; }
        el.LayoutUpdated += Check;
    }

    static bool TryPop(FrameworkElement el)
    {
        if (!_pickOpen) return false;
        if ((Motion.Now - _pickWhen).TotalMilliseconds > 900) { _pickOpen = false; return false; }
        if (el is ToggleButton { IsChecked: not true }) return false;
        var c = Center(el);
        if (Math.Abs(c.X - _pickAt.X) > 8 || Math.Abs(c.Y - _pickAt.Y) > 8) return false;
        // the pressed chip pops first; if its list is rebuilt, the new chip in its slot pops too, so the pop is seen
        if (_popped?.TryGetTarget(out var p) == true && ReferenceEquals(p, el)) return true;
        _popped = new WeakReference<UIElement>(el);
        if (States.TryGetValue(el, out var s)) s.PopAt = Motion.Now;
        Motion.Pop(el);
        return true;
    }

    static Windows.Foundation.Point Center(UIElement el)
    {
        try
        {
            var fe = el as FrameworkElement;
            return el.TransformToVisual(null).TransformPoint(new Windows.Foundation.Point((fe?.ActualWidth ?? 0) / 2, (fe?.ActualHeight ?? 0) / 2));
        }
        catch (Exception) { return new Windows.Foundation.Point(double.NaN, double.NaN); }
    }
}
