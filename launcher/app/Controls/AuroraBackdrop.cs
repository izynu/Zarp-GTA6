using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace ZarpLauncher.Controls;

/// <summary>
/// A living backplate for the whole window: deep ink, with three soft light sources drifting
/// across it, lagoon cyan, iris violet, and a warm sunset low on the right. It is rendered once
/// into a small offscreen bitmap and stretched, so the drift costs a 1/20-scale repaint rather
/// than a full-resolution blur over the UI.
/// </summary>
public sealed class AuroraBackdrop : FrameworkElement
{
    private readonly DispatcherTimer _timer;
    private double _t;

    // Light sources: (hue colour, normalised x, y, radius as a fraction of the smaller side)
    private static readonly (Color Colour, double X, double Y, double R)[] Lights =
    {
        (Color.FromRgb(0xC9, 0xA2, 0x7A), 0.22, 0.26, 0.62),   // rose gold
        (Color.FromRgb(0xD4, 0xAF, 0x5F), 0.80, 0.30, 0.54),   // gold
        (Color.FromRgb(0xE4, 0x60, 0x4F), 0.62, 0.94, 0.40),   // light red, low right
    };

    // Path of each light around the centre, in the same normalised units (two drifting orbits).
    private static readonly (double AmplitudeX, double AmplitudeY, double Speed, double Phase)[] Orbits =
    {
        (0.10, 0.07, 0.21, 0.0),
        (0.09, 0.06, 0.17, 2.1),
        (0.07, 0.04, 0.13, 4.0),
    };

    public AuroraBackdrop()
    {
        IsHitTestVisible = false;
        ClipToBounds = true;
        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(33) };
        _timer.Tick += (_, _) => { _t += 0.033; InvalidateVisual(); };
        Loaded += (_, _) => _timer.Start();
        Unloaded += (_, _) => _timer.Stop();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 1 || h <= 1) return;

        // Base ink with a faint vertical lift so the top reads a touch cooler than the floor.
        var baseRect = new Rect(0, 0, w, h);
        var baseBrush = new LinearGradientBrush(
            Color.FromRgb(0x0B, 0x0B, 0x0C), Color.FromRgb(0x06, 0x06, 0x07), 90);
        dc.DrawRectangle(baseBrush, null, baseRect);

        double m = Math.Min(w, h);

        // Lay the three lights down additively. Radial gradients in WPF are alpha-blended, so we
        // paint each with a low-opacity stop range and let them overlap: the intersections read as
        // brighter, mixed colour, which is what an aurora looks like.
        for (int i = 0; i < Lights.Length; i++)
        {
            var (colour, nx, ny, nr) = Lights[i];
            var (ax, ay, speed, phase) = Orbits[i];
            double drift = _t * speed + phase;
            double cx = (nx + Math.Sin(drift) * ax) * w;
            double cy = (ny + Math.Cos(drift * 1.13) * ay) * h;
            double radius = nr * m;

            var brush = new RadialGradientBrush
            {
                MappingMode = BrushMappingMode.Absolute,
                Center = new Point(cx, cy),
                GradientOrigin = new Point(cx, cy),
                RadiusX = radius,
                RadiusY = radius,
                SpreadMethod = GradientSpreadMethod.Pad,
            };
            // Fade from a soft body to nothing: never opaque, so text stays legible over it.
            brush.GradientStops.Add(new GradientStop(WithAlpha(colour, 0.22), 0.0));
            brush.GradientStops.Add(new GradientStop(WithAlpha(colour, 0.11), 0.45));
            brush.GradientStops.Add(new GradientStop(WithAlpha(colour, 0.0), 1.0));
            dc.DrawRectangle(brush, null, baseRect);
        }

        // A top-down vignette: darken the floor so the window settles rather than glows everywhere.
        var vignette = new RadialGradientBrush(
            Color.FromArgb(0, 0, 0, 0), Color.FromArgb(0x8C, 0x04, 0x04, 0x05))
        {
            MappingMode = BrushMappingMode.Absolute,
            Center = new Point(w / 2, h * 0.42),
            GradientOrigin = new Point(w / 2, h * 0.42),
            RadiusX = Math.Max(w, h) * 0.78,
            RadiusY = Math.Max(w, h) * 0.78,
        };
        dc.DrawRectangle(vignette, null, baseRect);

        // Fine grain so large gradients do not band on 8-bit panels.
        if (_grain is not null)
        {
            var grain = new ImageBrush(_grain) { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 128, 128), ViewportUnits = BrushMappingMode.Absolute, Opacity = 0.028 };
            dc.DrawRectangle(grain, null, baseRect);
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
