using System.Runtime.CompilerServices;
using Windows.Foundation;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;

namespace Maison.Controls;

/// <summary>The app's motion tokens and the three moves everything uses: enter (fade in from an offset), exit (fade out
/// toward an offset, then collapse) and glide (back to rest from an offset, the second half of a FLIP).
/// House values: EaseSmooth 0.22,1 0.36,1 and EaseInOut 0.66,0 0.34,1; fast 150 ms, normal 200 ms, slow 280 ms.
/// Built on Storyboard spline keyframes over Opacity and a TranslateTransform: Composition keyframe animations
/// didn't advance on the desktop host here (only their end value showed), and the Storyboard path is the portable one.
/// With animations turned off in the system, every move jumps to its end state.</summary>
public static class Motion
{
    public const int Fast = 150, Normal = 200, Slow = 280;
    static KeySpline Smooth_() => new() { ControlPoint1 = new Point(0.22, 1), ControlPoint2 = new Point(0.36, 1) };
    static KeySpline InOut_() => new() { ControlPoint1 = new Point(0.66, 0), ControlPoint2 = new Point(0.34, 1) };

    public static bool On
    {
        get { try { return new Windows.UI.ViewManagement.UISettings().AnimationsEnabled; } catch (Exception) { return true; } }
    }

    static readonly ConditionalWeakTable<UIElement, Storyboard> Running = new();

    /// <summary>Fade in from (dx, dy) to rest on EaseSmooth.</summary>
    public static void Enter(UIElement el, double dx, double dy, int ms = Slow)
    {
        el.Visibility = Visibility.Visible;
        Run(el, 0, 1, dx, dy, 0, 0, ms, Smooth_(), null);
    }

    /// <summary>Fade out toward (dx, dy) on EaseInOut, then collapse and reset, unless <paramref name="stillWanted"/> says it came back.</summary>
    public static void Exit(UIElement el, double dx, double dy, int ms, Func<bool>? stillWanted = null)
    {
        if (el.Visibility == Visibility.Collapsed) return;
        Run(el, 1, 0, 0, 0, dx, dy, ms, InOut_(), () =>
        {
            if (stillWanted?.Invoke() != true) el.Visibility = Visibility.Collapsed;
            Rest(el);
        });
    }

    /// <summary>Glide from an offset back to rest (no fade): layout moved the element, this makes the move visible.</summary>
    public static void Glide(UIElement el, double fromDx, double fromDy, int ms = Slow)
        => Run(el, null, null, fromDx, fromDy, 0, 0, ms, Smooth_(), null);

    static void Run(UIElement el, double? op0, double? op1, double x0, double y0, double x1, double y1, int ms, KeySpline spline, Action? done)
    {
        if (Running.TryGetValue(el, out var old)) { old.Stop(); Running.Remove(el); }
        var tt = el.RenderTransform as TranslateTransform;
        if (tt == null) { tt = new TranslateTransform(); el.RenderTransform = tt; }
        if (!On)
        {
            if (op1 is double o) el.Opacity = o;
            tt.X = x1; tt.Y = y1; done?.Invoke(); return;
        }
        // start values now, so the first frame after a layout change never shows the end state
        if (op0 is double s0) el.Opacity = s0;
        tt.X = x0; tt.Y = y0;
        var sb = new Storyboard();
        var dur = TimeSpan.FromMilliseconds(ms);
        void Track(DependencyObject target, string prop, double from, double to)
        {
            var a = new DoubleAnimationUsingKeyFrames();
            a.KeyFrames.Add(new DiscreteDoubleKeyFrame { KeyTime = KeyTime.FromTimeSpan(TimeSpan.Zero), Value = from });
            a.KeyFrames.Add(new SplineDoubleKeyFrame { KeyTime = KeyTime.FromTimeSpan(dur), Value = to, KeySpline = spline });
            Storyboard.SetTarget(a, target); Storyboard.SetTargetProperty(a, prop);
            sb.Children.Add(a);
        }
        if (op0 is double f && op1 is double t) Track(el, "Opacity", f, t);
        if (x0 != x1) Track(tt, "X", x0, x1);
        if (y0 != y1) Track(tt, "Y", y0, y1);
        sb.Completed += (_, _) => { Running.Remove(el); done?.Invoke(); };
        Running.AddOrUpdate(el, sb);
        sb.Begin();
    }

    static void Rest(UIElement el)
    {
        el.Opacity = 1;
        if (el.RenderTransform is TranslateTransform tt) { tt.X = 0; tt.Y = 0; }
    }

    public static void After(int ms, Action a)
    {
        var q = DispatcherQueue.GetForCurrentThread() ?? App.Ui; if (q == null) { a(); return; }
        var t = q.CreateTimer(); t.Interval = TimeSpan.FromMilliseconds(ms); t.IsRepeating = false;
        t.Tick += (_, _) => { t.Stop(); a(); };
        t.Start();
    }

    /// <summary>EaseSmooth (cubic-bezier 0.22,1 0.36,1) evaluated at x in [0,1], for motion drawn in code (the island).</summary>
    public static double Smooth(double x) => Bezier(0.22, 1, 0.36, 1, x);
    /// <summary>EaseInOut (cubic-bezier 0.66,0 0.34,1): symmetric, for cross-fades drawn in code.</summary>
    public static double InOut(double x) => Bezier(0.66, 0, 0.34, 1, x);

    static double Bezier(double x1, double y1, double x2, double y2, double x)
    {
        x = Math.Clamp(x, 0, 1); if (x == 0 || x == 1) return x;
        static double B(double a, double b, double u) => 3 * a * u * (1 - u) * (1 - u) + 3 * b * u * u * (1 - u) + u * u * u;
        static double dB(double a, double b, double u) => 3 * a * (1 - u) * (1 - u) + 6 * (b - a) * u * (1 - u) + 3 * (1 - b) * u * u;
        var u = x;
        for (int i = 0; i < 8; i++)
        {
            var d = dB(x1, x2, u); if (Math.Abs(d) < 1e-6) break;
            u = Math.Clamp(u - (B(x1, x2, u) - x) / d, 0, 1);
        }
        return B(y1, y2, u);
    }
}
