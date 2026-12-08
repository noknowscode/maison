using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using SkiaSharp;
using Uno.WinUI.Graphics2DSK;
using Windows.Foundation;

namespace Maison.Controls;

/// <summary>A SkiaSharp drawing surface whose drawing comes from its host.
/// A bare SKCanvasElement is not hit-testable in Uno, so input lives on the host (a Grid with a transparent background).</summary>
public sealed partial class DrawSurface : SKCanvasElement
{
    public Action<SKCanvas, Size>? Draw { get; set; }

    // Uno Skia leaves an SKCanvasElement out of its own and its ancestors' Opacity (uno-runtime-gotchas), so a bar inside a
    // fading sheet would stay solid while the rest fades. The drawing takes the faded alpha itself.
    protected override void RenderOverride(SKCanvas canvas, Size area)
    {
        var alpha = 1.0;
        for (DependencyObject? d = this; d != null && alpha > 0; d = VisualTreeHelper.GetParent(d))
            if (d is UIElement u) alpha *= u.Opacity;
        if (alpha >= 0.995) { Draw?.Invoke(canvas, area); return; }
        if (alpha <= 0.001) return;
        using var layer = new SKPaint { Color = SKColors.Black.WithAlpha((byte)Math.Round(alpha * 255)) };
        canvas.SaveLayer(layer);
        Draw?.Invoke(canvas, area);
        canvas.Restore();
    }
}
