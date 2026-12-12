using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace ZarpLauncher.Services;

/// <summary>
/// Optional Windows composition affordances: a dark title-bar treatment, rounded window corners and
/// (where the compositor supports it) a Mica/Acrylic backdrop behind the window. Everything here is
/// best-effort: on Windows 10 or a compositor that refuses, the call silently does nothing and the
/// launcher's own aurora + glass layers still carry the design.
/// </summary>
public static class WindowEffects
{
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    private const int DWMWA_SYSTEMBACKDROP_TYPE = 38;

    private const int DWMWCP_ROUND = 2;
    private const int DWMSBT_MAINWINDOW = 2;      // Mica
    private const int DWMSBT_TRANSIENTWINDOW = 3; // Acrylic

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    public static void Apply(Window window)
    {
        IntPtr hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;

        TrySet(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, 1);
        TrySet(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, DWMWCP_ROUND);
        // Acrylic reads as the truest "liquid" base. Mica is a calmer fallback but does not sample
        // the desktop; we want the desktop to show through the glass, so prefer acrylic.
        TrySet(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, DWMSBT_TRANSIENTWINDOW);
    }

    private static void TrySet(IntPtr hwnd, int attribute, int value)
    {
        try { DwmSetWindowAttribute(hwnd, attribute, ref value, sizeof(int)); }
        catch { /* compositor refused; the styled backdrop stands in */ }
    }
}
