using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Media;

namespace Maison.Controls;

/// <summary>The app's motion tokens and the three moves everything uses: enter (fade in from an offset), exit (fade out
/// toward an offset, then collapse) and glide (back to rest from an offset, the second half of a FLIP).
/// House values: EaseSmooth 0.22,1 0.36,1 and EaseInOut 0.66,0 0.34,1; fast 150 ms, normal 200 ms, slow 280 ms.
/// Moves are stepped once per rendered frame (CompositionTarget.Rendering, subscribed only while something moves) over
/// Opacity and a TranslateTransform, and each frame advances by at most 34 ms: a frame that stalls on layout pauses
/// the move instead of skipping its first half. Composition keyframes
/// didn't advance on the desktop host, and Storyboards run on the wall clock, so both jumped after a heavy frame.
/// With animations turned off in the system, every move jumps to its end state.</summary>
public static class Motion
{
    public const int Fast = 150, Normal = 200, Slow = 280;
    const double MaxStep = 34;   // two frames at 60 Hz

    /// <summary>How much slower than real time the app's motion runs: 1, except in a Debug build started with
    /// MAISON_TIMESCALE, which slows every move, the island and the app's timers so a screen capture on a slow
    /// software renderer can be sped back up to real time with every frame of the motion in it.</summary>
    public static readonly double Scale =
#if DEBUG
        double.TryParse(Environment.GetEnvironmentVariable("MAISON_TIMESCALE"), System.Globalization.CultureInfo.InvariantCulture, out var k) && k >= 1 ? k : 1;
#else
        1;
#endif
    static readonly DateTime Origin = DateTime.UtcNow;
    /// <summary>The motion clock: real time divided by <see cref="Scale"/>.</summary>
    public static DateTime Now => Scale == 1 ? DateTime.UtcNow : Origin + (DateTime.UtcNow - Origin) / Scale;
    /// <summary>A timer interval or delay on the motion clock.</summary>
    public static TimeSpan Span(double ms) => TimeSpan.FromMilliseconds(ms * Scale);

    public static bool On
    {
        get { try { return new Windows.UI.ViewManagement.UISettings().AnimationsEnabled; } catch (Exception) { return true; } }
    }

    sealed class Move
    {
        public required UIElement El; public required TranslateTransform T; public required Func<double, double> Ease;
        public double? O0, O1; public double X0, Y0, X1, Y1, Ms, P; public Action? Done;
    }
    static readonly List<Move> Live = new();
    static bool _ticking; static DateTime _last;

    /// <summary>Fade in from (dx, dy) to rest on EaseSmooth.</summary>
    public static void Enter(UIElement el, double dx, double dy, int ms = Slow)
    {
        el.Visibility = Visibility.Visible;
        Run(el, 0, 1, dx, dy, 0, 0, ms, Smooth, null);
    }

    /// <summary>Fade out toward (dx, dy) on EaseInOut, then collapse and reset, unless <paramref name="stillWanted"/> says it came back.</summary>
    public static void Exit(UIElement el, double dx, double dy, int ms, Func<bool>? stillWanted = null)
    {
        if (el.Visibility == Visibility.Collapsed) return;
        Run(el, 1, 0, 0, 0, dx, dy, ms, InOut, () =>
        {
            if (stillWanted?.Invoke() != true) el.Visibility = Visibility.Collapsed;
            Rest(el);
        });
    }

    /// <summary>Glide from an offset back to rest (no fade): layout moved the element, this makes the move visible.</summary>
    public static void Glide(UIElement el, double fromDx, double fromDy, int ms = Slow)
        => Run(el, null, null, fromDx, fromDy, 0, 0, ms, Smooth, null);

    /// <summary>FLIP: call before a change that will move <paramref name="el"/> in layout; once layout has moved it,
    /// the element glides from where it was drawn to its new place. Watches a few layout passes, because a bound
    /// change can land a pass later than the code that triggered it.</summary>
    public static void Flip(FrameworkElement el, UIElement root, int ms = Slow)
    {
        if (!On) return;
        var before = Where(el, root);
        var passes = 0;
        void Check(object? s, object e)
        {
            var off = el.RenderTransform is TranslateTransform t ? new Windows.Foundation.Point(t.X, t.Y) : default;
            var at = Where(el, root); var dx = before.X - (at.X - off.X); var dy = before.Y - (at.Y - off.Y);
            if (Math.Abs(dx) > 0.5 || Math.Abs(dy) > 0.5) { el.LayoutUpdated -= Check; Glide(el, dx, dy, ms); }
            else if (++passes > 6) el.LayoutUpdated -= Check;
        }
        el.LayoutUpdated += Check;
    }

    static Windows.Foundation.Point Where(UIElement el, UIElement root)
    {
        try { return el.TransformToVisual(root).TransformPoint(default); } catch (Exception) { return default; }
    }

    static void Run(UIElement el, double? op0, double? op1, double x0, double y0, double x1, double y1, int ms, Func<double, double> ease, Action? done)
    {
        Live.RemoveAll(m => m.El == el);   // a new move replaces the running one; the old one's completion is dropped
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
        Live.Add(new Move { El = el, T = tt, Ease = ease, O0 = op0, O1 = op1, X0 = x0, Y0 = y0, X1 = x1, Y1 = y1, Ms = ms, Done = done });
        if (!_ticking) { _last = Now; CompositionTarget.Rendering += OnFrame; _ticking = true; }
    }

    static void OnFrame(object? sender, object e) => Step();

    static void Step()
    {
        var now = Now; var dt = Math.Min(MaxStep, (now - _last).TotalMilliseconds); _last = now;
        foreach (var m in Live.ToArray())
        {
            m.P += dt; var t = Math.Min(1, m.P / m.Ms); var e = m.Ease(t);
            if (m.O0 is double a && m.O1 is double b) m.El.Opacity = a + (b - a) * e;
            m.T.X = m.X0 + (m.X1 - m.X0) * e; m.T.Y = m.Y0 + (m.Y1 - m.Y0) * e;
            if (t >= 1) { Live.Remove(m); m.Done?.Invoke(); }
        }
        if (Live.Count == 0 && _ticking) { CompositionTarget.Rendering -= OnFrame; _ticking = false; }
    }

    static void Finish()
    {
        foreach (var m in Live.ToArray())
        {
            if (m.O1 is double o) m.El.Opacity = o;
            m.T.X = m.X1; m.T.Y = m.Y1; Live.Remove(m); m.Done?.Invoke();
        }
    }

    static void Rest(UIElement el)
    {
        el.Opacity = 1;
        if (el.RenderTransform is TranslateTransform tt) { tt.X = 0; tt.Y = 0; }
    }

    public static void After(int ms, Action a)
    {
        var q = DispatcherQueue.GetForCurrentThread() ?? App.Ui; if (q == null) { a(); return; }
        var t = q.CreateTimer(); t.Interval = Span(ms); t.IsRepeating = false;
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
