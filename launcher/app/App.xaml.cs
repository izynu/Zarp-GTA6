using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ZarpLauncher.Services;
using ZarpLauncher.SelfTest;

namespace ZarpLauncher;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += OnUnhandled;
        AppDomain.CurrentDomain.UnhandledException += (_, ev) =>
            MessageBox.Show(ev.ExceptionObject?.ToString() ?? "Unknown error", "Zarp GTA6",
                MessageBoxButton.OK, MessageBoxImage.Error);

        if (Array.IndexOf(e.Args, "--selftest") >= 0)
        {
            // Console output is unavailable from a WinExe, so write results to the file the
            // caller names (or a default) and return a process exit code.
            string outFile = Path.Combine(Path.GetTempPath(), "zarp-selftest.txt");
            var orig = Console.Out;
            using (var sw = new StreamWriter(outFile, false))
            {
                Console.SetOut(sw);
                int code = ZarpLauncher.SelfTest.SelfTest.Run();
                sw.Flush();
                Console.SetOut(orig);
                Shutdown(code);
                return;
            }
        }

        var win = new MainWindow();
        int d = Array.IndexOf(e.Args, "--dump");

        // Diagnostic modes must never open the first-run dialog: a modal dialog blocks the
        // dispatcher, so the idle callback that captures the frame would never run.
        win.SuppressSetup = d >= 0 || Array.IndexOf(e.Args, "--shot") >= 0;

        // Diagnostic: --dump prints the laid-out geometry of every named element.
        if (d >= 0)
        {
            win.ShowInTaskbar = false;
            var rootEl = (FrameworkElement)win.Content;
            rootEl.Width = 1480; rootEl.Height = 920;
            win.Show();
            win.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
            {
                win.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
                {
                    Dump(rootEl, rootEl);
                    Shutdown();
                }));
            }));
            return;
        }

        // Diagnostic: --shot <path> [page] renders the window to a PNG and exits. Used to verify
        // the design on a headless build host where no interactive desktop exists.
        int i = Array.IndexOf(e.Args, "--shot");
        if (i >= 0 && i + 1 < e.Args.Length)
        {
            string path = e.Args[i + 1];
            string? page = i + 2 < e.Args.Length ? e.Args[i + 2] : null;

            // The OS caps a window at the desktop size, so a live window cannot lay out a
            // 1480px design on a 1024px desktop (everything past the cap clips). Instead: show the
            // window once to run OnLoaded, then render its content into a brush and paint that
            // brush into a fresh visual tree resolved at the design size. The brush scales the
            // already-rendered content, so the bitmap is the whole design at full size.
            win.ShowInTaskbar = false;
            win.WindowStyle = WindowStyle.None;
            win.Width = 1000;
            win.Height = 640;
            win.WindowStartupLocation = WindowStartupLocation.Manual;
            win.Left = 0;
            win.Top = 0;
            win.Show();
            win.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
            {
                try
                {
                    if (page is not null) win.ShowPageByName(page);
                    var content = (FrameworkElement)win.Content;

                    // Switching pages changes Visibility; force a synchronous layout pass so the
                    // brush renders the new page rather than the previous frame.
                    content.UpdateLayout();
                    if (page is not null) win.ShowPageByName(page);
                    content.UpdateLayout();
                    win.Dispatcher.Invoke(() => { }, DispatcherPriority.Render);

                    double cw = content.ActualWidth, ch = content.ActualHeight;
                    Console.WriteLine($"content: {cw}x{ch}");

                    var brush = new VisualBrush(content)
                    {
                        Stretch = Stretch.Fill,
                        AlignmentX = AlignmentX.Left,
                        AlignmentY = AlignmentY.Top,
                        ViewboxUnits = BrushMappingMode.Absolute,
                        Viewbox = new Rect(0, 0, cw, ch),
                    };
                    // Paint background, then the scaled content.
                    var dv = new DrawingVisual();
                    using (var dc = dv.RenderOpen())
                    {
                        dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x06, 0x07, 0x0C)), null, new Rect(0, 0, 1480, 920));
                        dc.DrawRectangle(brush, null, new Rect(0, 0, 1480, 920));
                    }
                    var rtb = new RenderTargetBitmap(1480, 920, 96, 96, PixelFormats.Pbgra32);
                    rtb.Render(dv);
                    var enc = new PngBitmapEncoder();
                    enc.Frames.Add(BitmapFrame.Create(rtb));
                    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
                    using (var fs = File.Create(path)) enc.Save(fs);
                    Console.WriteLine("shot: " + path);
                }
                catch (Exception ex) { Console.WriteLine("shot failed: " + ex); }
                Shutdown();
            }));
            return;
        }

        MainWindow = win;
        win.Show();
    }

    /// <summary>Called once the main window is up, to run first-time setup if the engine or game
    /// folders are still unknown.</summary>
    public void MaybeRunSetup()
    {
        var cfg = ConfigStore.Load();
        bool configured = !string.IsNullOrWhiteSpace(cfg.EngineFolder)
                          && !string.IsNullOrWhiteSpace(cfg.GameFolder);
        if (configured) return;

        var setup = new SetupWindow(cfg) { Owner = MainWindow };
        if (setup.ShowDialog() == true && MainWindow is MainWindow mw)
            mw.ReloadConfig();
    }

    private static void Dump(FrameworkElement root, FrameworkElement rel)
    {
        void Walk(DependencyObject o, int depth)
        {
            if (o is FrameworkElement fe && !string.IsNullOrEmpty(fe.Name))
            {
                try
                {
                    var p = fe.TransformToAncestor(root).Transform(new Point(0, 0));
                    Console.WriteLine($"{new string(' ', depth * 2)}{fe.Name,-18} {fe.ActualWidth,7:0}x{fe.ActualHeight,-7:0} @ {p.X,6:0},{p.Y,-6:0} vis={fe.Visibility}");
                }
                catch { }
            }
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++)
                Walk(VisualTreeHelper.GetChild(o, i), depth + 1);
        }
        Console.WriteLine($"root {root.ActualWidth}x{root.ActualHeight}");
        Walk(rel, 0);
    }

    private static void Save(FrameworkElement content, string path)
    {
        int w = (int)Math.Max(1, content.ActualWidth);
        int h = (int)Math.Max(1, content.ActualHeight);
        var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x06, 0x07, 0x0C)), null, new Rect(0, 0, w, h));
        rtb.Render(dv);
        rtb.Render(content);

        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(rtb));
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using var fs = File.Create(path);
        enc.Save(fs);
    }

    private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show(e.Exception.Message, "Zarp GTA6, unexpected error",
            MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
