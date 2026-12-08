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
        SizeChanged += (_, _) => Place();
        KeyDown += OnKey;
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

    public static readonly DependencyProperty SegmentCommandProperty = DependencyProperty.Register(nameof(SegmentCommand), typeof(ICommand), typeof(BarView), new PropertyMetadata(null, (d, _) => ((BarView)d).Sync()));
    public ICommand? SegmentCommand { get => (ICommand?)GetValue(SegmentCommandProperty); set => SetValue(SegmentCommandProperty, value); }

    public static readonly DependencyProperty SegmentStyleProperty = DependencyProperty.Register(nameof(SegmentStyle), typeof(Style), typeof(BarView), new PropertyMetadata(null, (d, _) => ((BarView)d).Sync()));
    /// <summary>The style of the button laid over each segment when the bar is tappable.</summary>
    public Style? SegmentStyle { get => (Style?)GetValue(SegmentStyleProperty); set => SetValue(SegmentStyleProperty, value); }

    // A tappable bar lays a real button over each segment, so keyboard, focus and screen readers reach the segments the
    // way a finger does. They are reused by position: a score change keeps the focused one focused.
    readonly List<Button> _buttons = new();

    void Sync()
    {
        var segs = SegmentCommand == null ? null : Segments;
        var n = segs?.Count ?? 0;
        while (_buttons.Count > n) { Children.Remove(_buttons[^1]); _buttons.RemoveAt(_buttons.Count - 1); }
        while (_buttons.Count < n)
        {
            var b = new Button { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Stretch, Style = SegmentStyle };
            b.GotFocus += OnSegmentFocus; b.LostFocus += OnSegmentFocus;
            _buttons.Add(b); Children.Add(b);
        }
        for (int i = 0; i < n; i++)
        {
            var s = segs![i]; var b = _buttons[i];
            b.Style = SegmentStyle; b.Command = SegmentCommand; b.CommandParameter = s.Key;
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(b, s.Aria ?? s.Label);
        }
        Place();
    }

    void Place()
    {
        var segs = Segments; if (segs == null || _buttons.Count != segs.Count) return;
        var widths = Widths(segs, (float)ActualWidth); var x = 0f;
        for (int i = 0; i < _buttons.Count; i++) { _buttons[i].Margin = new Thickness(x, 0, 0, 0); _buttons[i].Width = widths[i]; x += widths[i] + Gap; }
    }

    // A selected segment turns its domain's colour (no ring): the open domain (FocusKey), however it was opened, and the
    // segment with keyboard focus. It eases there and back (Motion.Fast); a tap's focus alone colours nothing.
    readonly Dictionary<string, double> _hiFrom = new(), _hiTo = new();
    double _kh = 1;
    readonly object _hiTween = new();
    string? _hiKey;
    double HiOf(string key) => _hiTo.TryGetValue(key, out var to) ? _hiFrom[key] + (to - _hiFrom[key]) * _kh : 0;

    void OnSegmentFocus(object sender, RoutedEventArgs e)
    {
        var at = _buttons.FindIndex(b => b.FocusState == FocusState.Keyboard);
        var key = at >= 0 && Segments is { } segs && at < segs.Count ? segs[at].Key : null;
        if (key == _hiKey) return;
        _hiKey = key;
        Retint();
    }

    void Retint(bool snap = false)
    {
        if (Segments is not { } all) return;
        var open = FocusKey ?? "";
        bool On(string k) => k == _hiKey || (open.Length > 0 && k == open);
        foreach (var n in all) { _hiFrom[n.Key] = snap ? (On(n.Key) ? 1 : 0) : HiOf(n.Key); _hiTo[n.Key] = On(n.Key) ? 1 : 0; }
        if (snap) { Motion.Stop(_hiTween); _kh = 1; Invalidate(); return; }
        Motion.Tween(_hiTween, Motion.Fast, Motion.Smooth, k => { _kh = k; Invalidate(); });
    }

    // Left and Right step between segments, like the stops of a toolbar
    void OnKey(object sender, KeyRoutedEventArgs e)
    {
        var at = _buttons.FindIndex(b => b.FocusState != FocusState.Unfocused);
        if (at < 0) return;
        var to = e.Key switch { Windows.System.VirtualKey.Left => at - 1, Windows.System.VirtualKey.Right => at + 1, _ => at };
        if (to == at || to < 0 || to >= _buttons.Count) return;
        _buttons[to].Focus(FocusState.Keyboard); e.Handled = true;
    }

    static SKColor Blend(SKColor a, SKColor b, double k) => new(
        (byte)Math.Round(a.Red + (b.Red - a.Red) * k), (byte)Math.Round(a.Green + (b.Green - a.Green) * k), (byte)Math.Round(a.Blue + (b.Blue - a.Blue) * k));

    const float Gap = 6;
    /// <summary>Each segment as wide as its share, but never too narrow to see and tap.</summary>
    static List<float> Widths(IReadOnlyList<SegView> segs, float width)
    {
        var total = segs.Sum(s => s.Share); if (total <= 0) total = 1;
        var avail = Math.Max(0, width - Gap * (segs.Count - 1));
        var minW = Math.Min(28f, avail / Math.Max(1, segs.Count));
        var widths = segs.Select(s => Math.Max(minW, (float)(s.Share / total) * avail)).ToList();
        var sum = widths.Sum(); var scale = sum > 0 ? avail / sum : 0;
        return widths.Select(w => w * scale).ToList();
    }

    // what each segment shows while it moves: its score tweens to the new one (Motion.Count), its dimming to the new
    // focus (Motion.Fast). Both start from what is drawn now, so a second change mid-way carries on from there.
    readonly Dictionary<string, double> _scoreFrom = new(), _scoreTo = new(), _dimFrom = new(), _dimTo = new();
    double _ks = 1, _kd = 1;
    readonly object _scoreTween = new(), _dimTween = new();
    double ScoreOf(string key, double target) => _scoreTo.TryGetValue(key, out var to) ? _scoreFrom[key] + (to - _scoreFrom[key]) * _ks : target;
    double DimOf(string key) => _dimTo.TryGetValue(key, out var to) ? _dimFrom[key] + (to - _dimFrom[key]) * _kd : 0;

    void OnSegments(IReadOnlyList<SegView>? old)
    {
        Sync();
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
        Retint(snap);
        if (snap) { _kd = 1; Invalidate(); return; }
        Motion.Tween(_dimTween, Motion.Normal, Motion.Smooth, k => { _kd = k; Invalidate(); });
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
        var segs = Segments; if (segs == null || segs.Count == 0 || area.Width < 10) return;
        const float h = 8, r = 4;
        var y = (float)(area.Height - h) / 2;
        var widths = Widths(segs, (float)area.Width);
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
            if (s.Empty) { x += w + Gap; continue; }
            var score = ScoreOf(s.Key, s.Score);
            var hi = HiOf(s.Key);
            var tone = hi > 0 && Enum.TryParse<Domain>(s.Key, out var dd) ? Blend(ink, Palette.Deep(dd), hi) : ink;
            fill.Color = tone.WithAlpha(Mix(Wash ? 235 : 150 + score / 100 * 85, 70, dim * (1 - hi)));
            var fw = Math.Max(h, w * (float)Math.Clamp(score / 100, 0, 1));
            canvas.DrawRoundRect(new SKRect(x, y, x + fw, y + h), r, r, fill);
            x += w + Gap;
        }
    }
}
