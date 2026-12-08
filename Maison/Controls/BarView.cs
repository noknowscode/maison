using System.Windows.Input;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using SkiaSharp;
using Windows.Foundation;

namespace Maison.Controls;

/// <summary>A health bar made of segments: each as wide as its share, filled as far as its score.
/// Used for the Home bar (domains) and inside a domain (items). Tapping a segment runs SegmentCommand with its key.</summary>
public sealed partial class BarView : Grid
{
    readonly DrawSurface _surface = new();
    void Invalidate() => _surface.Invalidate();

    public BarView()
    {
        Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent);
        _surface.Draw = Render;
        Children.Add(_surface);
        PointerReleased += OnTap;
    }

    public static readonly DependencyProperty SegmentsProperty = DependencyProperty.Register(nameof(Segments), typeof(IReadOnlyList<SegView>), typeof(BarView), new PropertyMetadata(null, (d, e) => ((BarView)d).OnSegments(e.OldValue as IReadOnlyList<SegView>)));
    public IReadOnlyList<SegView>? Segments { get => (IReadOnlyList<SegView>?)GetValue(SegmentsProperty); set => SetValue(SegmentsProperty, value); }

    public static readonly DependencyProperty NightProperty = DependencyProperty.Register(nameof(Night), typeof(bool), typeof(BarView), new PropertyMetadata(false, (d, _) => ((BarView)d).Invalidate()));
    public bool Night { get => (bool)GetValue(NightProperty); set => SetValue(NightProperty, value); }

    public static readonly DependencyProperty WashProperty = DependencyProperty.Register(nameof(Wash), typeof(bool), typeof(BarView), new PropertyMetadata(true, (d, _) => ((BarView)d).Invalidate()));
    /// <summary>Tint each domain's track with its wash (Home bar); off for item bars.</summary>
    public bool Wash { get => (bool)GetValue(WashProperty); set => SetValue(WashProperty, value); }

    public static readonly DependencyProperty FocusKeyProperty = DependencyProperty.Register(nameof(FocusKey), typeof(string), typeof(BarView), new PropertyMetadata("", (d, _) => ((BarView)d).OnFocus()));
    /// <summary>When set, other segments are dimmed.</summary>
    public string FocusKey { get => (string)GetValue(FocusKeyProperty); set => SetValue(FocusKeyProperty, value); }

    public static readonly DependencyProperty SegmentCommandProperty = DependencyProperty.Register(nameof(SegmentCommand), typeof(ICommand), typeof(BarView), new PropertyMetadata(null));
    public ICommand? SegmentCommand { get => (ICommand?)GetValue(SegmentCommandProperty); set => SetValue(SegmentCommandProperty, value); }

    readonly List<(string Key, float X0, float X1)> _hits = new();

    // what each segment shows while it moves: its score tweens to the new one (Motion.Count), its dimming to the new
    // focus (Motion.Fast). Both start from what is drawn now, so a second change mid-way carries on from there.
    readonly Dictionary<string, double> _scoreFrom = new(), _scoreTo = new(), _dimFrom = new(), _dimTo = new();
    double _ks = 1, _kd = 1;
    readonly object _scoreTween = new(), _dimTween = new();
    double ScoreOf(string key, double target) => _scoreTo.TryGetValue(key, out var to) ? _scoreFrom[key] + (to - _scoreFrom[key]) * _ks : target;
    double DimOf(string key) => _dimTo.TryGetValue(key, out var to) ? _dimFrom[key] + (to - _dimFrom[key]) * _kd : 0;

    void OnSegments(IReadOnlyList<SegView>? old)
    {
        var segs = Segments;
        // only the same segments animate (the Home bar after a change); a different set (another domain) just appears
        var same = old != null && segs != null && old.Count == segs.Count && old.Select(o => o.Key).SequenceEqual(segs.Select(n => n.Key));
        if (!same || segs == null)
        {
            Motion.Stop(_scoreTween); _scoreFrom.Clear(); _scoreTo.Clear(); _ks = 1;
            if (segs != null) foreach (var n in segs) { _scoreFrom[n.Key] = n.Score; _scoreTo[n.Key] = n.Score; }
            OnFocus(snap: true); Invalidate(); return;
        }
        foreach (var n in segs) { var now = ScoreOf(n.Key, n.Score); _scoreFrom[n.Key] = now; _scoreTo[n.Key] = n.Score; }
        Motion.Tween(_scoreTween, Motion.Count, Motion.Smooth, k => { _ks = k; Invalidate(); });
    }

    void OnFocus(bool snap = false)
    {
        var segs = Segments; if (segs == null) { Invalidate(); return; }
        var focus = FocusKey ?? "";
        foreach (var n in segs) { var now = snap ? (focus.Length > 0 && n.Key != focus ? 1 : 0) : DimOf(n.Key); _dimFrom[n.Key] = now; _dimTo[n.Key] = focus.Length > 0 && n.Key != focus ? 1 : 0; }
        if (snap) { _kd = 1; Invalidate(); return; }
        Motion.Tween(_dimTween, Motion.Normal, Motion.Smooth, k => { _kd = k; Invalidate(); });
    }

    void OnTap(object sender, PointerRoutedEventArgs e)
    {
        var x = (float)e.GetCurrentPoint(this).Position.X;
        var hit = _hits.FirstOrDefault(h => x >= h.X0 - 3 && x <= h.X1 + 3);
        if (hit.Key != null && SegmentCommand?.CanExecute(hit.Key) == true) SegmentCommand.Execute(hit.Key);
    }

    void Render(SKCanvas canvas, Size area)
    {
        // a drawing failure must not take the whole frame down: log it and leave this element blank
        try { Draw(canvas, area); }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); LastError = ex.ToString(); Console.Error.WriteLine("[BarView] " + ex); }
    }
    public static string? LastError { get; private set; }

    void Draw(SKCanvas canvas, Size area)
    {
        _hits.Clear();
        var segs = Segments; if (segs == null || segs.Count == 0 || area.Width < 10) return;
        const float gap = 6, h = 8, r = 4;
        var y = (float)(area.Height - h) / 2;
        var total = segs.Sum(s => s.Share); if (total <= 0) total = 1;
        var avail = (float)area.Width - gap * (segs.Count - 1);
        // every segment stays wide enough to see and tap
        var minW = Math.Min(28f, avail / segs.Count);
        var widths = segs.Select(s => Math.Max(minW, (float)(s.Share / total) * avail)).ToList();
        var scale = avail / widths.Sum(); widths = widths.Select(w => w * scale).ToList();
        var ink = Palette.Ink(Night); var x = 0f;
        using var track = new SKPaint { IsAntialias = true };
        using var fill = new SKPaint { IsAntialias = true };
        for (int i = 0; i < segs.Count; i++)
        {
            var s = segs[i]; var w = widths[i]; var dim = DimOf(s.Key);
            static byte Mix(double a, double b, double k) => (byte)Math.Round(a + (b - a) * k);
            var washed = Wash && Enum.TryParse<Domain>(s.Key, out var d);
            track.Color = washed ? Palette.Glow(Enum.Parse<Domain>(s.Key), Night).WithAlpha(Mix(110, 50, dim)) : ink.WithAlpha(22);
            canvas.DrawRoundRect(new SKRect(x, y, x + w, y + h), r, r, track);
            if (s.Empty) { _hits.Add((s.Key, x, x + w)); x += w + gap; continue; }
            var score = ScoreOf(s.Key, s.Score);
            fill.Color = ink.WithAlpha(Mix(Wash ? 235 : 150 + score / 100 * 85, 70, dim));
            var fw = Math.Max(h, w * (float)Math.Clamp(score / 100, 0, 1));
            canvas.DrawRoundRect(new SKRect(x, y, x + fw, y + h), r, r, fill);
            _hits.Add((s.Key, x, x + w));
            x += w + gap;
        }
    }
}
