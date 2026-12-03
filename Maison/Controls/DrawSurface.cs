using SkiaSharp;
using Uno.WinUI.Graphics2DSK;
using Windows.Foundation;

namespace Maison.Controls;

/// <summary>A SkiaSharp drawing surface whose drawing comes from its host.
/// A bare SKCanvasElement is not hit-testable in Uno, so input lives on the host (a Grid with a transparent background).</summary>
public sealed partial class DrawSurface : SKCanvasElement
{
    public Action<SKCanvas, Size>? Draw { get; set; }
    protected override void RenderOverride(SKCanvas canvas, Size area) => Draw?.Invoke(canvas, area);
}
