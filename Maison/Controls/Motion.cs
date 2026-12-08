using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Media;

namespace Maison.Controls;

/// <summary>The app's motion language, in one place.
///
/// Three characters, from quickest to strongest:
///   - acknowledge (press, hover): under 100 ms, on the way down only; release settles on a spring
///   - transition (enter, exit, glide, steps, sheet): 150 / 200 / 280 ms on EaseSmooth or EaseInOut
///   - celebrate (a selection landing, a task done): a damped spring or a counted value, kept for moments that matter
///
/// House values: EaseSmooth 0.22,1 0.36,1; EaseInOut 0.66,0 0.34,1; press 0.98; springs damped 0.5-0.7 so they settle
/// inside their duration with one small overshoot.
///
/// Moves run on a shared per-frame step (CompositionTarget.Rendering, subscribed only while something moves) over
/// Opacity and a CompositeTransform, and advance by at most 34 ms a frame: a frame that stalls on layout pauses a move
/// instead of skipping half of it. A new move on the same element and channel starts from wherever the old one had
/// got to, so an interrupted transition reverses or redirects without a jump. With animations turned off in the
/// system, every move lands on its end state at once.</summary>
public static class Motion
{
    public const int Fast = 150, Normal = 200, Slow = 280;
    public const int Tap = 90, Settle = 360, Count = 520, Pulse = 720;
    const double MaxStep = 34;   // two frames at 60 Hz
    const double PressScale = 0.98;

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

#if DEBUG
    static readonly bool ForceReduced = Environment.GetEnvironmentVariable("MAISON_REDUCED_MOTION") == "1";
#else
    const bool ForceReduced = false;
#endif
    /// <summary>False when the system asks for reduced motion (or, in Debug, MAISON_REDUCED_MOTION=1).</summary>
    public static bool On
    {
        get
        {
            if (ForceReduced) return false;
            try { return new Windows.UI.ViewManagement.UISettings().AnimationsEnabled; } catch (Exception) { return true; }
        }
    }

    enum Channel { Fade, Scale, Value }

    sealed class Move
    {
        public required object Key; public required Channel Ch; public required Func<double, double> Ease;
        public UIElement? El; public CompositeTransform? T;
        public double? O0, O1; public double X0, Y0, X1, Y1, S0 = 1, S1 = 1, Ms, P;
        public Action? Done; public Action<double>? Apply;
    }
    static readonly List<Move> Live = new();
    static bool _ticking; static DateTime _last;

    // ---------- transitions ----------

    /// <summary>Fade in from (dx, dy) to rest on EaseSmooth. If the element was mid-exit, it turns round from there.</summary>
    public static void Enter(UIElement el, double dx, double dy, int ms = Slow)
    {
        el.Visibility = Visibility.Visible;
        Fade(el, 0, 1, dx, dy, 0, 0, ms, Smooth, null);
    }

    /// <summary>Fade out toward (dx, dy) on EaseInOut, then collapse and reset, unless <paramref name="stillWanted"/> says it came back.</summary>
    public static void Exit(UIElement el, double dx, double dy, int ms, Func<bool>? stillWanted = null)
    {
        if (el.Visibility == Visibility.Collapsed) return;
        Fade(el, 1, 0, 0, 0, dx, dy, ms, InOut, () =>
        {
            if (stillWanted?.Invoke() != true) el.Visibility = Visibility.Collapsed;
            Rest(el);
        });
    }

    /// <summary>Glide from an offset back to rest (no fade): layout moved the element, this makes the move visible.</summary>
    public static void Glide(UIElement el, double fromDx, double fromDy, int ms = Slow)
        => Fade(el, null, null, fromDx, fromDy, 0, 0, ms, Smooth, null, fromCurrent: false);

    /// <summary>Move to an offset and stay there (make room), from wherever the element is now.</summary>
    public static void Shift(UIElement el, double dx, double dy, int ms = Normal)
        => Fade(el, null, null, 0, 0, dx, dy, ms, Smooth, null, fromCurrent: true, alwaysFromCurrent: true);

    /// <summary>Fade to an opacity without collapsing, from the current one.</summary>
    public static void FadeTo(UIElement el, double opacity, int ms = Fast)
    {
        var t = Xf(el);
        Fade(el, el.Opacity, opacity, t.TranslateX, t.TranslateY, t.TranslateX, t.TranslateY, ms, Smooth, null);
    }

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
            var off = el.RenderTransform is CompositeTransform t ? new Windows.Foundation.Point(t.TranslateX, t.TranslateY) : default;
            var at = Where(el, root); var dx = before.X - (at.X - off.X); var dy = before.Y - (at.Y - off.Y);
            if (Math.Abs(dx) > 0.5 || Math.Abs(dy) > 0.5) { el.LayoutUpdated -= Check; Glide(el, dx, dy, ms); }
            else if (++passes > 6) el.LayoutUpdated -= Check;
        }
        el.LayoutUpdated += Check;
    }

    // ---------- acknowledge and celebrate ----------

    /// <summary>The finger lands: scale to 0.98, quickly, on the way down only.</summary>
    public static void Press(UIElement el) => Resize(el, PressScale, Tap, Smooth);

    /// <summary>The finger lifts: back to rest on a well-damped spring, so it settles rather than stops.</summary>
    public static void Release(UIElement el) => Resize(el, 1, Settle, Spring(0.7));

    /// <summary>A choice resolves into place: from slightly small to rest with one small overshoot.</summary>
    public static void Pop(UIElement el, double from = 0.94, int ms = 460)
    {
        if (!On) return;
        var t = Xf(el);
        // never grow toward the start: begin from whichever is smaller, the press or the pop
        t.ScaleX = t.ScaleY = Math.Min(t.ScaleX, from);
        Resize(el, 1, ms, Spring(0.5));
    }

    /// <summary>Tween a value: apply(0..1 eased) every frame until done. A new tween with the same key takes over.</summary>
    public static void Tween(object key, int ms, Func<double, double> ease, Action<double> apply, Action? done = null)
    {
        Live.RemoveAll(m => m.Ch == Channel.Value && ReferenceEquals(m.Key, key));
        if (!On) { apply(1); done?.Invoke(); return; }
        apply(0);
        Live.Add(new Move { Key = key, Ch = Channel.Value, Ease = ease, Ms = ms, Apply = apply, Done = done });
        Tick();
    }

    /// <summary>Stop a value tween where it is (its completion is dropped).</summary>
    public static void Stop(object key) => Live.RemoveAll(m => m.Ch == Channel.Value && ReferenceEquals(m.Key, key));

    // ---------- the engine ----------

    static void Fade(UIElement el, double? op0, double? op1, double x0, double y0, double x1, double y1, int ms, Func<double, double> ease, Action? done, bool fromCurrent = true, bool alwaysFromCurrent = false)
    {
        var t = Xf(el);
        // a move already running on this element: carry on from where it got to instead of jumping to the start values
        var was = Live.Find(m => m.Ch == Channel.Fade && ReferenceEquals(m.Key, el));
        Live.RemoveAll(m => m.Ch == Channel.Fade && ReferenceEquals(m.Key, el));   // its completion is dropped too
        if (!On)
        {
            if (op1 is double o) el.Opacity = o;
            t.TranslateX = x1; t.TranslateY = y1; Redraw(el); done?.Invoke(); return;
        }
        if ((was != null && fromCurrent) || alwaysFromCurrent) { if (op0 != null) op0 = el.Opacity; x0 = t.TranslateX; y0 = t.TranslateY; }
        // start values now, so the first frame after a layout change never shows the end state
        if (op0 is double s0) el.Opacity = s0;
        t.TranslateX = x0; t.TranslateY = y0;
        Live.Add(new Move { Key = el, Ch = Channel.Fade, El = el, T = t, Ease = ease, O0 = op0, O1 = op1, X0 = x0, Y0 = y0, X1 = x1, Y1 = y1, Ms = ms, Done = done });
        Tick();
    }

    static void Resize(UIElement el, double to, int ms, Func<double, double> ease)
    {
        var t = Xf(el);
        Live.RemoveAll(m => m.Ch == Channel.Scale && ReferenceEquals(m.Key, el));
        if (!On) { t.ScaleX = t.ScaleY = 1; Redraw(el); return; }
        Live.Add(new Move { Key = el, Ch = Channel.Scale, El = el, T = t, Ease = ease, S0 = t.ScaleX, S1 = to, Ms = ms });
        Tick();
    }

    // a transform changed once, right after it was made, isn't always redrawn on the desktop host; an arrange makes
    // sure an instant (reduced-motion) move is seen. Animated moves change it every frame and don't need this.
    static void Redraw(UIElement el) => el.InvalidateArrange();

    /// <summary>The element's transform, made once: translate for moves, scale about its centre for presses.</summary>
    static CompositeTransform Xf(UIElement el)
    {
        if (el.RenderTransform is CompositeTransform c) return c;
        c = new CompositeTransform(); el.RenderTransform = c; el.RenderTransformOrigin = new Windows.Foundation.Point(0.5, 0.5);
        return c;
    }

    static void Tick()
    {
        if (!_ticking) { _last = Now; CompositionTarget.Rendering += OnFrame; _ticking = true; }
    }

    static void OnFrame(object? sender, object e) => Step();

    static void Step()
    {
        var now = Now; var dt = Math.Min(MaxStep, (now - _last).TotalMilliseconds); _last = now;
        foreach (var m in Live.ToArray())
        {
            m.P += dt; var t = Math.Min(1, m.P / m.Ms); var e = t >= 1 ? 1 : m.Ease(t);
            switch (m.Ch)
            {
                case Channel.Fade:
                    if (m.O0 is double a && m.O1 is double b) m.El!.Opacity = a + (b - a) * e;
                    m.T!.TranslateX = m.X0 + (m.X1 - m.X0) * e; m.T.TranslateY = m.Y0 + (m.Y1 - m.Y0) * e;
                    break;
                case Channel.Scale:
                    m.T!.ScaleX = m.T.ScaleY = m.S0 + (m.S1 - m.S0) * e;
                    break;
                case Channel.Value:
                    m.Apply!(e);
                    break;
            }
            if (t >= 1) { Live.Remove(m); m.Done?.Invoke(); }
        }
        if (Live.Count == 0 && _ticking) { CompositionTarget.Rendering -= OnFrame; _ticking = false; }
    }

    static void Rest(UIElement el)
    {
        el.Opacity = 1;
        if (el.RenderTransform is CompositeTransform t) { t.TranslateX = 0; t.TranslateY = 0; }
    }

    static Windows.Foundation.Point Where(UIElement el, UIElement root)
    {
        try { return el.TransformToVisual(root).TransformPoint(default); } catch (Exception) { return default; }
    }

    public static void After(int ms, Action a)
    {
        var q = DispatcherQueue.GetForCurrentThread() ?? App.Ui; if (q == null) { a(); return; }
        var t = q.CreateTimer(); t.Interval = Span(ms); t.IsRepeating = false;
        t.Tick += (_, _) => { t.Stop(); a(); };
        t.Start();
    }

    // ---------- curves ----------

    /// <summary>EaseSmooth (cubic-bezier 0.22,1 0.36,1) evaluated at x in [0,1], for motion drawn in code (the island).</summary>
    public static double Smooth(double x) => Bezier(0.22, 1, 0.36, 1, x);
    /// <summary>EaseInOut (cubic-bezier 0.66,0 0.34,1): symmetric, for cross-fades drawn in code.</summary>
    public static double InOut(double x) => Bezier(0.66, 0, 0.34, 1, x);

    /// <summary>A damped spring from 0 to 1 over the move's duration. Damping 0.5 overshoots about 16% of the travel
    /// once; 0.7 about 5%. The envelope is sized to fall to 1% by the end, so the spring settles inside its time.</summary>
    public static Func<double, double> Spring(double damping)
    {
        var z = Math.Clamp(damping, 0.2, 0.95); var w = 4.6 / z; var wd = w * Math.Sqrt(1 - z * z);
        return t => t >= 1 ? 1 : 1 - Math.Exp(-z * w * t) * (Math.Cos(wd * t) + z * w / wd * Math.Sin(wd * t));
    }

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
