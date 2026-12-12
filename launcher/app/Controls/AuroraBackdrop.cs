using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace ZarpLauncher.Controls;

/// <summary>
/// The window backplate: a dark rose gold gradient running from a near-black top left, through a
/// deep rose at the centre, into a warm shadow at the bottom right. One low rose gold glow lifts
/// the upper right so the surface is not flat. It is static, so it costs one paint at the window
/// size and nothing per frame.
/// </summary>
public sealed class AuroraBackdrop : FrameworkElement
{
    public AuroraBackdrop()
    {
        IsHitTestVisible = false;
        ClipToBounds = true;
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 1 || h <= 1) return;

        var rect = new Rect(0, 0, w, h);

        // The base gradient: near-black at the top left, a deep rose through the middle, a warm
        // shadow at the bottom right. Dark enough that white text and the glass panels stay
        // legible over it.
        var baseBrush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(1, 1),
        };
        baseBrush.GradientStops.Add(new GradientStop(Color.FromRgb(0x0A, 0x07, 0x09), 0.0));
        baseBrush.GradientStops.Add(new GradientStop(Color.FromRgb(0x14, 0x0C, 0x0E), 0.38));
        baseBrush.GradientStops.Add(new GradientStop(Color.FromRgb(0x24, 0x14, 0x16), 0.66));
        baseBrush.GradientStops.Add(new GradientStop(Color.FromRgb(0x16, 0x0E, 0x0F), 1.0));
        dc.DrawRectangle(baseBrush, null, rect);

        // One rose gold glow in the upper right, kept low so it reads as a sheen on the gradient
        // rather than a light source of its own.
        double m = Math.Min(w, h);
        var glow = new RadialGradientBrush
        {
            MappingMode = BrushMappingMode.Absolute,
            Center = new Point(w * 0.82, h * 0.16),
            GradientOrigin = new Point(w * 0.82, h * 0.16),
            RadiusX = m * 0.85,
            RadiusY = m * 0.85,
            SpreadMethod = GradientSpreadMethod.Pad,
        };
        glow.GradientStops.Add(new GradientStop(WithAlpha(Color.FromRgb(0xC9, 0xA2, 0x7A), 0.16), 0.0));
        glow.GradientStops.Add(new GradientStop(WithAlpha(Color.FromRgb(0xC9, 0xA2, 0x7A), 0.07), 0.5));
        glow.GradientStops.Add(new GradientStop(WithAlpha(Color.FromRgb(0xC9, 0xA2, 0x7A), 0.0), 1.0));
        dc.DrawRectangle(glow, null, rect);

        // A gentle corner shade, so the gradient settles toward the edges instead of glowing flat.
        var shade = new RadialGradientBrush(
            Color.FromArgb(0, 0, 0, 0), Color.FromArgb(0x66, 0x04, 0x03, 0x04))
        {
            MappingMode = BrushMappingMode.Absolute,
            Center = new Point(w * 0.46, h * 0.40),
            GradientOrigin = new Point(w * 0.46, h * 0.40),
            RadiusX = Math.Max(w, h) * 0.82,
            RadiusY = Math.Max(w, h) * 0.82,
        };
        dc.DrawRectangle(shade, null, rect);

        // Fine grain so the gradient does not band on 8-bit panels.
        if (_grain is not null)
        {
            var grain = new ImageBrush(_grain)
            {
                TileMode = TileMode.Tile,
                Viewport = new Rect(0, 0, 128, 128),
                ViewportUnits = BrushMappingMode.Absolute,
                Opacity = 0.026,
            };
            dc.DrawRectangle(grain, null, rect);
        }
    }

    private static Color WithAlpha(Color c, double a) => Color.FromArgb((byte)(a * 255), c.R, c.G, c.B);

    private static ImageSource? _grain = BuildGrain();

    private static ImageSource? BuildGrain()
    {
        const int n = 128;
        var bmp = new System.Windows.Media.Imaging.WriteableBitmap(n, n, 96, 96, PixelFormats.Bgra32, null);
        var px = new byte[n * n * 4];
        var rng = new Random(1234);
        for (int i = 0; i < n * n; i++)
        {
            byte v = (byte)rng.Next(256);
            px[i * 4 + 0] = v;
            px[i * 4 + 1] = v;
            px[i * 4 + 2] = v;
            px[i * 4 + 3] = 255;
        }
        bmp.WritePixels(new Int32Rect(0, 0, n, n), px, n * 4, 0);
        bmp.Freeze();
        return bmp;
    }
}
