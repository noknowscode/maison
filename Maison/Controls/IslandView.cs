using System.Windows.Input;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using SkiaSharp;
using Windows.Foundation;
using Windows.Storage;

namespace Maison.Controls;

/// <summary>A light on the island that opens a domain. It sits on the first of its marks the home actually has.</summary>
public sealed record Beacon(Domain Domain, IReadOnlyList<string> Marks, string Label)
{
    public string? MarkIn(Scene s) => Marks.FirstOrDefault(s.Marks.ContainsKey);
}

/// <summary>The floating home: builds the scene once per set of choices, re-projects it as you turn it,
/// draws beacons on the parts they are about, and zooms to a focused part.</summary>
public sealed partial class IslandView : Grid
{
    readonly DrawSurface _surface = new();
    void Invalidate() { _dirty = true; _surface.Invalidate(); }
    // the last settled frame as pixels: the host repaints the tree for reasons of its own, and replaying a full
    // house picture each time is the slowest thing on the page; until the island asks to redraw, it blits this
    SKImage? _cache; (double, double, float) _cacheKey; bool _dirty = true;

    public IslandView()
    {
        Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent);
        _surface.Draw = Render;
        Children.Add(_surface);
        PointerPressed += OnDown; PointerMoved += OnMove; PointerReleased += OnUp; PointerCanceled += OnUp; PointerCaptureLost += OnUp;
        Unloaded += (_, _) => _timer?.Stop();
        KeyDown += OnKey;
        _ = LoadTypefaceAsync().ContinueWith(_ => DispatcherQueue.TryEnqueue(() => Invalidate()));
        ResetCommand = new RelayCommand(ResetView);
    }

    /// <summary>Turns the island back to the default view.</summary>
    public ICommand ResetCommand { get; }

    // ---------- properties ----------
    public static readonly DependencyProperty LookProperty = DependencyProperty.Register(nameof(Look), typeof(HomeParams), typeof(IslandView), new PropertyMetadata(null, (d, _) => ((IslandView)d).Rebuild()));
    public HomeParams? Look { get => (HomeParams?)GetValue(LookProperty); set => SetValue(LookProperty, value); }

    public static readonly DependencyProperty ThumbProperty = DependencyProperty.Register(nameof(Thumb), typeof(bool), typeof(IslandView), new PropertyMetadata(false, (d, _) => ((IslandView)d).Rebuild()));
    /// <summary>A small, less detailed drawing for tiles.</summary>
    public bool Thumb { get => (bool)GetValue(ThumbProperty); set => SetValue(ThumbProperty, value); }

    public static readonly DependencyProperty PartsProperty = DependencyProperty.Register(nameof(Parts), typeof(Extras), typeof(IslandView), new PropertyMetadata(Extras.None, (d, _) => ((IslandView)d).Rebuild()));
    /// <summary>Beacon parts to add: meter, survey stake, ladder.</summary>
    public Extras Parts { get => (Extras)GetValue(PartsProperty); set => SetValue(PartsProperty, value); }

    public static readonly DependencyProperty NightProperty = DependencyProperty.Register(nameof(Night), typeof(bool), typeof(IslandView), new PropertyMetadata(false, (d, _) => ((IslandView)d).Invalidate()));
    public bool Night { get => (bool)GetValue(NightProperty); set => SetValue(NightProperty, value); }

    public static readonly DependencyProperty BeaconsProperty = DependencyProperty.Register(nameof(Beacons), typeof(IReadOnlyList<Beacon>), typeof(IslandView), new PropertyMetadata(null, (d, _) => ((IslandView)d).Invalidate()));
    public IReadOnlyList<Beacon>? Beacons { get => (IReadOnlyList<Beacon>?)GetValue(BeaconsProperty); set => SetValue(BeaconsProperty, value); }

    public static readonly DependencyProperty FocusBeaconProperty = DependencyProperty.Register(nameof(FocusBeacon), typeof(Beacon), typeof(IslandView), new PropertyMetadata(null, (d, _) => ((IslandView)d).Animate()));
    /// <summary>The beacon whose part the view zooms to, or null for the whole island.</summary>
    public Beacon? FocusBeacon { get => (Beacon?)GetValue(FocusBeaconProperty); set => SetValue(FocusBeaconProperty, value); }

    public static readonly DependencyProperty InteractiveProperty = DependencyProperty.Register(nameof(Interactive), typeof(bool), typeof(IslandView), new PropertyMetadata(true));
    public bool Interactive { get => (bool)GetValue(InteractiveProperty); set => SetValue(InteractiveProperty, value); }

    public static readonly DependencyProperty ShowPinProperty = DependencyProperty.Register(nameof(ShowPin), typeof(bool), typeof(IslandView), new PropertyMetadata(false, (d, _) => ((IslandView)d).Invalidate()));
    /// <summary>Show a "Yours" pin on your unit (attached homes and condos).</summary>
    public bool ShowPin { get => (bool)GetValue(ShowPinProperty); set => SetValue(ShowPinProperty, value); }

    public static readonly DependencyProperty FramePaddingProperty = DependencyProperty.Register(nameof(FramePadding), typeof(Thickness), typeof(IslandView), new PropertyMetadata(new Thickness(16), (d, _) => ((IslandView)d).Invalidate()));
    public Thickness FramePadding { get => (Thickness)GetValue(FramePaddingProperty); set => SetValue(FramePaddingProperty, value); }

    public static readonly DependencyProperty FocusYProperty = DependencyProperty.Register(nameof(FocusY), typeof(double), typeof(IslandView), new PropertyMetadata(0.42));
    /// <summary>Where a focused part settles, as a fraction of the height (above a sheet that covers the rest).</summary>
    public double FocusY { get => (double)GetValue(FocusYProperty); set => SetValue(FocusYProperty, value); }

    public static readonly DependencyProperty GroundBottomProperty = DependencyProperty.Register(nameof(GroundBottom), typeof(double), typeof(IslandView), new PropertyMetadata(0.0));
    /// <summary>Where the island's shadow ends, from the top of this view: the line a label under the island sits on. 0 until the first render.</summary>
    public double GroundBottom { get => (double)GetValue(GroundBottomProperty); private set => SetValue(GroundBottomProperty, value); }

    public static readonly DependencyProperty IsTurnedProperty = DependencyProperty.Register(nameof(IsTurned), typeof(bool), typeof(IslandView), new PropertyMetadata(false));
    /// <summary>True once the island has been turned away from the default view (for a "Reset view" affordance).</summary>
    public bool IsTurned { get => (bool)GetValue(IsTurnedProperty); private set => SetValue(IsTurnedProperty, value); }

    public static readonly DependencyProperty BeaconCommandProperty = DependencyProperty.Register(nameof(BeaconCommand), typeof(ICommand), typeof(IslandView), new PropertyMetadata(null));
    /// <summary>Runs with the tapped beacon's domain name.</summary>
    public ICommand? BeaconCommand { get => (ICommand?)GetValue(BeaconCommandProperty); set => SetValue(BeaconCommandProperty, value); }

    // ---------- state ----------
    double _az = IsoMath.DEF_AZ, _el = IsoMath.DEF_EL, _tAz = IsoMath.DEF_AZ, _tEl = IsoMath.DEF_EL;
    double _zoom, _tZoom; Beacon? _shownFocus;
    Scene? _scene; (HomeParams?, bool, Extras) _sceneKey;
    RenderResult? _rr; (double, double, double, double) _rrKey;
    DispatcherQueueTimer? _timer; DateTime _last = Motion.Now;
    Point? _down; double _dAz, _dEl; bool _moved;
    readonly List<(Beacon B, SKPoint P)> _hits = new();
    static SKTypeface? _mono, _symbols;
    static SKFont? _glyphFont;
    /// <summary>Each domain's glyph in the icon font: bolt, envelope, columns, wrench, brush.</summary>
    static string GlyphOf(Domain d) => d switch
    {
        Domain.Power => "\uE945", Domain.Bills => "\uE715", Domain.Taxes => "\uE825", Domain.Care => "\uE90F", _ => "\uE771",
    };

    static bool Still => !Motion.On;

    // easing between scenes: the last frame as a picture (cross-faded out when the house or the theme changes),
    // and the island's placement (eased when the space it has, or the house's size, changes)
    SKPicture? _lastPic; SKImage? _ghost, _fresh; bool? _lastNight;
    (float X, float Y, float R)? _plShown, _plFrom; DateTime _plT0; (double, double, HomeParams?, bool, Extras) _plKey;
    static DateTime Now => Motion.Now;
    // a scene swap fades through: the old house fades out (Fast), the new one rises in (Slow), overlapping 30 ms
    const double SwapIn = Motion.Fast - 30, SwapMs = SwapIn + Motion.Slow;
    double _swapP; DateTime _swapLast; bool _newKind, _through;
    bool Fading => _ghost != null && _swapP < (_through ? SwapMs : Motion.Slow);
    bool Placing => _plFrom != null && (Now - _plT0).TotalMilliseconds < Motion.Slow;

    void Rebuild() { _rr = null; Invalidate(); }

    /// <summary>Turn to an angle (the pool toggle swings the island round to show the back yard).</summary>
    double _vx, _lastX; DateTime _lastT;
    public void TurnTo(double az, double el) { _tAz = az; _tEl = Math.Clamp(el, 12, 60); Animate(); }

    // a completed task answers where it lives: one soft ring spreads from that domain's light and fades
    readonly List<(Domain D, DateTime At)> _pulses = new();
    public void Pulse(Domain d)
    {
        if (Still) return;
        _pulses.RemoveAll(p => p.D == d); _pulses.Add((d, Now)); Animate();
    }
    public void ResetView() => TurnTo(IsoMath.DEF_AZ + Math.Round((_tAz - IsoMath.DEF_AZ) / 360) * 360, IsoMath.DEF_EL);
    /// <summary>Turn the shortest way round so the given azimuth faces you.</summary>
    public void Face(double az, double minEl) => TurnTo(_tAz + ((((az - _tAz) % 360) + 540) % 360) - 180, Math.Max(_tEl, minEl));

    void Animate()
    {
        _tZoom = FocusBeacon != null ? 1 : 0;
        if (Still) { _az = _tAz; _el = _tEl; _zoom = _tZoom; _shownFocus = FocusBeacon ?? _shownFocus; Invalidate(); return; }
        if (_timer == null)
        {
            _timer = DispatcherQueue.GetForCurrentThread().CreateTimer();
            _timer.Interval = TimeSpan.FromMilliseconds(15);
            _timer.Tick += (_, _) => Step();
        }
        _last = Now;
        if (!_timer.IsRunning) _timer.Start();
    }

    void Step()
    {
        // a stalled frame pauses the motion, never skips it
        var now = Now; var dt = Math.Min(34, (now - _last).TotalMilliseconds); _last = now;
        var k = 1 - Math.Exp(-dt / 90);          // turning follows the finger
        var kz = 1 - Math.Exp(-dt / 110);        // focus settles a little slower
        _az += (_tAz - _az) * k; _el += (_tEl - _el) * k; _zoom += (_tZoom - _zoom) * kz;
        if (FocusBeacon != null) _shownFocus = FocusBeacon;
        _pulses.RemoveAll(p => (now - p.At).TotalMilliseconds > Motion.Pulse);
        var done = Math.Abs(_tAz - _az) < 0.05 && Math.Abs(_tEl - _el) < 0.05 && Math.Abs(_tZoom - _zoom) < 0.002 && !Fading && !Placing && _pulses.Count == 0;
        if (done) { _az = _tAz; _el = _tEl; _zoom = _tZoom; if (_zoom == 0) _shownFocus = null; _timer?.Stop(); }
        IsTurned = Math.Abs(((_tAz - IsoMath.DEF_AZ) % 360 + 540) % 360 - 180) > 1.5 || Math.Abs(_tEl - IsoMath.DEF_EL) > 1.5;
        Invalidate();
    }

    // ---------- input ----------
    void OnDown(object sender, PointerRoutedEventArgs e)
    {
        if (!Interactive) return;
        _down = e.GetCurrentPoint(this).Position; _dAz = _tAz; _dEl = _tEl; _moved = false; _vx = 0; _lastX = _down.Value.X; _lastT = Now;
        CapturePointer(e.Pointer); e.Handled = true;
    }
    void OnMove(object sender, PointerRoutedEventArgs e)
    {
        if (_down is not Point d) return;
        var p = e.GetCurrentPoint(this).Position; double dx = p.X - d.X, dy = p.Y - d.Y;
        if (!_moved && Math.Sqrt(dx * dx + dy * dy) < 4) return;
        _moved = true;
        var now = Now; var dtm = (now - _lastT).TotalMilliseconds;
        if (dtm > 0) _vx = 0.6 * _vx + 0.4 * ((p.X - _lastX) / dtm);   // px per ms, lightly smoothed
        _lastX = p.X; _lastT = now;
        // across spins the island under your finger, down tilts its top toward you
        TurnTo(_dAz + dx * 0.5, _dEl + dy * 0.3);
        e.Handled = true;
    }
    void OnUp(object sender, PointerRoutedEventArgs e)
    {
        if (_down is Point d && !_moved)
        {
            var hit = _hits.Select(h => (h.B, D: Math.Sqrt((h.P.X - d.X) * (h.P.X - d.X) + (h.P.Y - d.Y) * (h.P.Y - d.Y)))).Where(h => h.D < 26).OrderBy(h => h.D).FirstOrDefault();
            if (hit.B != null && BeaconCommand?.CanExecute(hit.B.Domain.ToString()) == true) BeaconCommand.Execute(hit.B.Domain.ToString());
        }
        // a flick carries: the turn continues for about 180 ms' worth of the finger's speed and eases out (the follow
        // in Step does the slowing); a drag that stopped before letting go doesn't carry
        if (_down != null && _moved && (Now - _lastT).TotalMilliseconds < 60 && !Still)
            TurnTo(_tAz + Math.Clamp(_vx * 180 * 0.5, -60, 60), _tEl);
        _down = null;
        ReleasePointerCaptures();
    }
    void OnKey(object sender, KeyRoutedEventArgs e)
    {
        if (!Interactive) return;
        switch (e.Key)
        {
            case Windows.System.VirtualKey.Left: TurnTo(_tAz - 15, _tEl); break;
            case Windows.System.VirtualKey.Right: TurnTo(_tAz + 15, _tEl); break;
            case Windows.System.VirtualKey.Up: TurnTo(_tAz, _tEl + 6); break;
            case Windows.System.VirtualKey.Down: TurnTo(_tAz, _tEl - 6); break;
            case Windows.System.VirtualKey.Home: ResetView(); break;
            default: return;
        }
        e.Handled = true;
    }

    static async Task LoadTypefaceAsync()
    {
        _mono ??= await Typeface("ms-appx:///Assets/Fonts/MartianMono_Regular.ttf") ?? SKTypeface.Default; // the pin label falls back to the system face
        // the app's icon font (the one FontIcon uses), so each light carries its domain's glyph from the same set as the
        // header icons; without it the lights keep their plain dot
        _symbols ??= await Typeface("ms-appx:///Uno.Fonts.Fluent/Fonts/uno-fluentui-assets.ttf");
    }

    static async Task<SKTypeface?> Typeface(string uri)
    {
        try
        {
            var f = await StorageFile.GetFileFromApplicationUriAsync(new Uri(uri));
            using var s = await f.OpenStreamForReadAsync(); using var ms = new MemoryStream(); await s.CopyToAsync(ms); ms.Position = 0;
            return SKTypeface.FromStream(ms);
        }
        catch (Exception) { return null; }
    }

    // ---------- drawing ----------
    void Render(SKCanvas canvas, Size area)
    {
        // a drawing failure must not take the whole frame down: log it and leave this element blank
        try
        {
            // mid cross-fade: blend the two cached frames; two blits keep every frame cheap
            if (Fading && _ghost != null && _fresh != null)
            {
                // progress advances by at most two frames per paint, so a stalled frame never skips the motion
                var now = Now; _swapP += Math.Min((now - _swapLast).TotalMilliseconds, 34); _swapLast = now;
                var r = new SKRect(0, 0, (float)area.Width, (float)area.Height);
                if (_through)
                {
                    // a different kind of home: the old one fades out, the new one rises in
                    var outA = 1 - Motion.InOut(_swapP / Motion.Fast);
                    var inA = Motion.Smooth((_swapP - SwapIn) / Motion.Slow);
                    if (outA > 0)
                    {
                        using var a = new SKPaint { Color = SKColors.White.WithAlpha((byte)Math.Round(255 * outA)) };
                        canvas.DrawImage(_ghost, r, Sampling, a);
                    }
                    if (inA > 0)
                    {
                        using var b = new SKPaint { Color = SKColors.White.WithAlpha((byte)Math.Round(255 * inA)) };
                        canvas.Save(); canvas.Translate(0, (float)(10 * (1 - inA)));
                        canvas.DrawImage(_fresh, r, Sampling, b); canvas.Restore();
                    }
                }
                else
                {
                    // the same home changing a part or the light: dissolve, summing the two frames so nothing dims midway
                    var e = Motion.InOut(_swapP / Motion.Slow);
                    using var a = new SKPaint { Color = SKColors.White.WithAlpha((byte)Math.Round(255 * (1 - e))) };
                    using var b = new SKPaint { Color = SKColors.White.WithAlpha((byte)Math.Round(255 * e)), BlendMode = SKBlendMode.Plus };
                    canvas.SaveLayer(r, null);
                    canvas.DrawImage(_ghost, r, Sampling, a); canvas.DrawImage(_fresh, r, Sampling, b);
                    canvas.Restore();
                }
                return;
            }
            DropFade();
            var ck = (area.Width, area.Height, canvas.TotalMatrix.ScaleX);
            if (!_dirty && _cache != null && _cacheKey == ck) { canvas.DrawImage(_cache, new SKRect(0, 0, (float)area.Width, (float)area.Height), Sampling); return; }
            _dirty = false;

            // record the frame, so the next scene change can cross-fade from it
            using var rec = new SKPictureRecorder();
            var rc = rec.BeginRecording(new SKRect(0, 0, (float)area.Width, (float)area.Height));
            var changed = Draw(rc, area);
            var pic = rec.EndRecording();
            if (changed && _lastPic != null && !Thumb && !Still)
            {
                var k = canvas.TotalMatrix.ScaleX;
                _ghost = Raster(_lastPic, area, k); _fresh = Raster(pic, area, k);
                _swapP = 0; _swapLast = Now; _through = _newKind; Animate();
                canvas.DrawImage(_ghost, new SKRect(0, 0, (float)area.Width, (float)area.Height), Sampling);
            }
            else if (_timer?.IsRunning == true) canvas.DrawPicture(pic);   // moving: the next frame differs anyway
            else
            {
                _cache?.Dispose(); _cache = Raster(pic, area, ck.Item3); _cacheKey = ck;
                canvas.DrawImage(_cache, new SKRect(0, 0, (float)area.Width, (float)area.Height), Sampling);
            }
            _lastPic?.Dispose(); _lastPic = pic;
        }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); LastError = ex.ToString(); Console.Error.WriteLine("[IslandView] " + ex); }
    }

    /// <summary>Rasterizes a recorded frame at device resolution, once per cross-fade.</summary>
    // cached frames are drawn back at the size they were rasterized at, so plain linear sampling is enough
    static readonly SKSamplingOptions Sampling = new(SKFilterMode.Linear, SKMipmapMode.None);

    static SKImage Raster(SKPicture pic, Size area, float k)
    {
        if (k <= 0) k = 1;
        using var surface = SKSurface.Create(new SKImageInfo((int)Math.Ceiling(area.Width * k), (int)Math.Ceiling(area.Height * k), SKColorType.Rgba8888, SKAlphaType.Premul));
        surface.Canvas.Scale(k); surface.Canvas.DrawPicture(pic);
        return surface.Snapshot();
    }

    void DropFade() { _ghost?.Dispose(); _ghost = null; _fresh?.Dispose(); _fresh = null; }

    public static string? LastError { get; private set; }

    /// <summary>Draws one frame; true when the house or the theme changed since the last frame (the caller cross-fades).</summary>
    bool Draw(SKCanvas canvas, Size area)
    {
        _hits.Clear(); _newKind = false;
        var look = Look; if (look == null || area.Width < 10 || area.Height < 10) return false;
        var key = (look, Thumb, Parts); var changed = false;
        if (_scene == null || _sceneKey != key) { changed = _scene != null; _newKind = changed && _sceneKey.Item1?.Type != look.Type; _scene = HomeBuilder.Build(look, Thumb ? "thumb" : null, Thumb ? Extras.None : Parts); _sceneKey = key; _rr = null; }
        if (_lastNight is bool ln && ln != Night) changed = true;
        _lastNight = Night;
        var pad = FramePadding;
        var frame = new[] { pad.Left, pad.Top, area.Width - pad.Right, area.Height - pad.Bottom };
        var rk = (Math.Round(_az, 2), Math.Round(_el, 2), area.Width, area.Height);
        if (_rr == null || _rrKey != rk) { _rr = HomeBuilder.Render(_scene, frame, new RenderOptions { Az = _az, El = _el }); _rrKey = rk; }
        var rr = _rr; var night = Night;

        // placement: when the space or the house changes, ease from where the island was shown to where it now fits
        var tgt = ((float)rr.Shadow.Cx, (float)rr.Shadow.Cy, (float)Math.Max(1, rr.Shadow.Rx));
        // set after the frame, not during it: a property change mid-render would re-enter layout
        var ground = Math.Round(rr.Shadow.Cy + rr.Shadow.Ry);
        if (!Thumb && ground != GroundBottom) DispatcherQueue.TryEnqueue(() => GroundBottom = ground);
        var pk = (area.Width, area.Height, (HomeParams?)null, Thumb, Extras.None);   // space changes only: a new house cross-fades instead
        if (_plShown != null && pk != _plKey && !Thumb && !Still) { _plFrom = _plShown; _plT0 = Now; Animate(); }
        _plKey = pk;
        var shown = tgt;
        if (_plFrom is { } pf && Placing)
        {
            var e = (float)Motion.Smooth((Now - _plT0).TotalMilliseconds / Motion.Slow);
            shown = (pf.X + (tgt.Item1 - pf.X) * e, pf.Y + (tgt.Item2 - pf.Y) * e, pf.R + (tgt.Item3 - pf.R) * e);
        }
        else _plFrom = null;
        _plShown = shown;
        var ps = shown.Item3 / tgt.Item3;
        SKPoint E(SKPoint q) => new(shown.Item1 + (q.X - tgt.Item1) * ps, shown.Item2 + (q.Y - tgt.Item2) * ps);
        canvas.Save();
        canvas.Translate(shown.Item1, shown.Item2); canvas.Scale(ps); canvas.Translate(-tgt.Item1, -tgt.Item2);

        // focus: the focused part moves to the upper middle and the island grows around it
        var f = _shownFocus; var t = Ease(_zoom);
        SKPoint? fp = f?.MarkIn(_scene) is string fk ? ToSk(rr.Project(_scene.Marks[fk])) : null;
        var target = new SKPoint((float)area.Width / 2, (float)(area.Height * FocusY));
        float s = 1; SKPoint from = default, to = default;
        if (fp is SKPoint p0 && t > 0) { s = (float)(1 + 1.6 * t); from = p0; to = new SKPoint(p0.X + (target.X - p0.X) * (float)t, p0.Y + (target.Y - p0.Y) * (float)t); }
        SKPoint M(SKPoint q) => fp != null && t > 0 ? new SKPoint(to.X + (q.X - from.X) * s, to.Y + (q.Y - from.Y) * s) : q;

        canvas.Save();
        if (fp != null && t > 0) { canvas.Translate(to.X, to.Y); canvas.Scale(s); canvas.Translate(-from.X, -from.Y); }

        if (!Thumb)
        {
            // the island's shadow: a soft radial falloff, squashed into an ellipse (cheap at any zoom, unlike a blur)
            var sh = rr.Shadow; var col = night ? new SKColor(0, 0, 0, 150) : new SKColor(138, 127, 114, 110);
            canvas.Save();
            canvas.Translate((float)sh.Cx, (float)sh.Cy);
            canvas.Scale(1, (float)(sh.Ry / Math.Max(1, sh.Rx)));
            var rad = (float)(sh.Rx * 1.25);
            using var shadow = new SKPaint { IsAntialias = true, Shader = SKShader.CreateRadialGradient(new SKPoint(0, 0), rad, new[] { col, col.WithAlpha((byte)(col.Alpha * 0.55)), col.WithAlpha(0) }, new[] { 0f, 0.45f, 1f }, SKShaderTileMode.Clamp) };
            canvas.DrawCircle(0, 0, rad, shadow);
            canvas.Restore();
        }
        if (fp is SKPoint g && t > 0.01 && f != null)
        {
            var glow = Palette.Glow(f.Domain, night);
            using var gp = new SKPaint { IsAntialias = true, Shader = SKShader.CreateRadialGradient(g, 70, new[] { glow.WithAlpha((byte)(170 * t)), glow.WithAlpha(0) }, SKShaderTileMode.Clamp) };
            canvas.DrawCircle(g, 70, gp);
        }
        DrawPaths(canvas, rr, night);
        canvas.Restore();

        // beacons stay the same size while the island grows
        var placed = new List<SKPoint>();
        if (Beacons is { } bs)
            foreach (var b in bs)
            {
                if (b.MarkIn(_scene) is not string mark) continue;
                var q = M(ToSk(rr.Project(_scene.Marks[mark])));
                // two domains can fall back to the same part (a condo's door): step the later light aside so both stay tappable
                for (int k = 0; k < 4 && placed.Any(p => SKPoint.Distance(p, q) < 18); k++) q = new SKPoint(q.X + 26, q.Y);
                placed.Add(q);
                var on =f != null && t > 0.5 && b.Domain == f.Domain;
                DrawBeacon(canvas, q, b.Domain, night, on, f != null && t > 0.5 && !on);
                foreach (var pu in _pulses) if (pu.D == b.Domain) DrawPulse(canvas, q, b.Domain, night, (Now - pu.At).TotalMilliseconds / Motion.Pulse);
                _hits.Add((b, E(q)));   // drawn inside the placement transform; tapped in screen space
            }
        if (ShowPin && rr.Unit is { Facing: true } u) DrawPin(canvas, M(new SKPoint((float)u.X, (float)u.Y)), night);
        canvas.Restore();
        return changed;
    }

    static double Ease(double x) { x = Math.Clamp(x, 0, 1); return 1 - Math.Pow(1 - x, 3); }
    static SKPoint ToSk(ScreenPoint p) => new((float)p.X, (float)p.Y);

    static readonly Dictionary<string, string[]> Split = new();
#pragma warning disable CS0618 // SkiaSharp 4 prefers SKPathBuilder; the mutable SKPath is reused per frame here on purpose
    static void DrawPaths(SKCanvas canvas, RenderResult rr, bool night)
    {
        using var fill = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill };
        using var stroke = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeJoin = SKStrokeJoin.Round, StrokeCap = SKStrokeCap.Round };
        using var path = new SKPath();
        foreach (var op in rr.Paths)
        {
            if (!Split.TryGetValue(op.Cls, out var c)) Split[op.Cls] = c = op.Cls.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            path.Reset();
            foreach (var sp in op.Subs)
            {
                if (sp.Kind == 'c') { path.AddCircle((float)sp.Xy[0], (float)sp.Xy[1], (float)sp.Xy[2]); continue; }
                if (sp.Kind == 'h') continue;
                path.MoveTo((float)sp.Xy[0], (float)sp.Xy[1]);
                for (int i = 2; i < sp.Xy.Length; i += 2) path.LineTo((float)sp.Xy[i], (float)sp.Xy[i + 1]);
                if (sp.Closed) path.Close();
            }
            switch (c[0])
            {
                case "f":
                    {
                        var mat = c[1][2..]; var shade = c.Length > 2 && c[2].Length == 2 ? c[2][1] - '0' : 0;
                        var col = mat == "glassrail" ? Palette.GlassRail : Palette.Material(mat, shade, night);
                        fill.Color = col; canvas.DrawPath(path, fill);
                        var ln = Array.IndexOf(c, "ln") > 0;
                        stroke.Color = ln ? Palette.Line(night) : col; stroke.StrokeWidth = ln ? 0.7f : 0.45f;
                        canvas.DrawPath(path, stroke);
                        break;
                    }
                case "e":
                    {
                        var (col, w) = Palette.Edge(c.Length > 1 ? c[1] : "", night);
                        stroke.Color = col; stroke.StrokeWidth = w; canvas.DrawPath(path, stroke);
                        break;
                    }
                case "dot":
                    fill.Color = Palette.Ink(night); canvas.DrawPath(path, fill);
                    break;
                case "stip":
                case "stip-l":
                    stroke.Color = Palette.Overlay(c[0], night); stroke.StrokeWidth = 0.9f;
                    foreach (var sp in op.Subs) canvas.DrawPoint((float)sp.Xy[0], (float)sp.Xy[1], stroke);
                    break;
                default:
                    fill.Color = Palette.Overlay(c[0], night); canvas.DrawPath(path, fill);
                    break;
            }
        }
    }

#pragma warning restore CS0618

    // the ring grows fast and slows (EaseSmooth) while it fades, so it reads as one breath out from the light
    static void DrawPulse(SKCanvas canvas, SKPoint q, Domain d, bool night, double age)
    {
        if (age < 0 || age >= 1) return;
        var e = Motion.Smooth(age);
        using var ring = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = (float)(2.4 - 1.4 * e),
            Color = Palette.Ink(night).WithAlpha((byte)(170 * Math.Pow(1 - age, 1.6))) };
        canvas.DrawCircle(q, (float)(Disc + 1.5 + 26 * e), ring);
        using var glow = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill, Color = Palette.Glow(d, night).WithAlpha((byte)(120 * (1 - e))) };
        canvas.DrawCircle(q, (float)(13 + 12 * e), glow);
    }

    static void DrawBeacon(SKCanvas canvas, SKPoint q, Domain d, bool night, bool focused, bool dim)
    {
        var a = (byte)(dim ? 110 : 255);
        using var ring = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill, Color = Palette.Glow(d, night).WithAlpha((byte)(focused ? 210 : dim ? 60 : 150)) };
        canvas.DrawCircle(q, focused ? 16.5f : 14.5f, ring);
        using var disc = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill, Color = Palette.Card(night).WithAlpha(a) };
        canvas.DrawCircle(q, Disc, disc);
        using var edge = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.1f, Color = Palette.Ink(night).WithAlpha((byte)(dim ? 90 : 230)) };
        canvas.DrawCircle(q, Disc, edge);
        using var ink = new SKPaint { IsAntialias = true, Color = Palette.Ink(night).WithAlpha(a) };
        if (_symbols == null) { canvas.DrawCircle(q, 2.7f, ink); return; }
        // the glyph is centred on its ink, not its advance box, so every shape sits in the middle of the disc
        _glyphFont ??= new SKFont(_symbols, 12f) { Subpixel = true };
        var g = GlyphOf(d); _glyphFont.MeasureText(g, out var box);
        canvas.DrawText(g, q.X - box.MidX, q.Y - box.MidY, SKTextAlign.Left, _glyphFont, ink);
    }
    const float Disc = 11f;

    static void DrawPin(SKCanvas canvas, SKPoint q, bool night)
    {
        using var font = new SKFont(_mono ?? SKTypeface.Default, 9.5f);
        const string label = "YOURS";
        var w = font.MeasureText(label) + 14; var r = new SKRect(q.X + 14, q.Y - 10, q.X + 14 + w, q.Y + 10);
        using var bg = new SKPaint { IsAntialias = true, Color = Palette.Card(night) };
        using var edge = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1, Color = Palette.Line(night) };
        canvas.DrawRoundRect(r, 10, 10, bg); canvas.DrawRoundRect(r, 10, 10, edge);
        using var ink = new SKPaint { IsAntialias = true, Color = Palette.Ink(night) };
        canvas.DrawText(label, r.Left + 7, q.Y + 3.4f, SKTextAlign.Left, font, ink);
        canvas.DrawCircle(q, 8, bg); canvas.DrawCircle(q, 8, edge); canvas.DrawCircle(q, 2.6f, ink);
    }
}
