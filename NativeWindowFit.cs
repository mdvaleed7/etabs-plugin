using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace CSiNET8PluginExample1;

internal static class NativeWindowFit
{
    // This targets the plugin's own HWND, never the CSI host. No global DPI override.
    internal static void FitInitialWindow(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;
        var monitor = MonitorFromWindow(hwnd, 2);
        var info = new MonitorInfo { size = Marshal.SizeOf<MonitorInfo>() };
        uint dpi = GetDpiForWindow(hwnd);
        if (dpi == 0 || monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info) || !GetWindowRect(hwnd, out var current))
            return;
        var next = Fit(current, info.work, dpi);
        if (next == current) return;
        window.MinWidth = Math.Min(window.MinWidth, next.Width * 96d / dpi);
        window.MinHeight = Math.Min(window.MinHeight, next.Height * 96d / dpi);
        window.SetCurrentValue(Window.MaxWidthProperty, (info.work.Width - 2 * Margin(dpi)) * 96d / dpi);
        window.SetCurrentValue(Window.MaxHeightProperty, (info.work.Height - 2 * Margin(dpi)) * 96d / dpi);
        // Respect native screen coordinates including monitors left/up of primary.
        _ = SetWindowPos(hwnd, IntPtr.Zero, next.left, next.top, next.Width, next.Height, 0x0014); // NOACTIVATE | NOZORDER
    }

    internal static Bounds Fit(Bounds current, Bounds work, uint dpi)
    {
        int margin = Margin(dpi);
        if (work.Width < 2*margin+100 || work.Height < 2*margin+100 || current.Width <= 0 || current.Height <= 0) return current;
        int width = Math.Min(current.Width, work.Width-2*margin), height = Math.Min(current.Height, work.Height-2*margin);
        int left = Math.Clamp(current.left, work.left+margin, work.right-width-margin),
            top = Math.Clamp(current.top, work.top+margin, work.bottom-height-margin);
        return new Bounds(left, top, left+width, top+height);
    }

    private static int Margin(uint dpi) => Math.Max(8, (int)Math.Round(12 * (dpi / 96d)));
    [StructLayout(LayoutKind.Sequential)]
    internal readonly record struct Bounds(int left,int top,int right,int bottom)
    {
        internal int Width => right - left;
        internal int Height => bottom - top;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo { internal int size; internal Bounds bounds, work; internal uint flags; }

    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd,uint flags);
    [DllImport("user32.dll", EntryPoint="GetMonitorInfoW")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr window, out Bounds bounds);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x,int y,int width,int height,uint flags);
}