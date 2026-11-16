using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Shell;

namespace Xpos.UI;

public partial class MainWindow
{
    private bool fullscreen;
    private bool startupFullscreenApplied;
    private System.Windows.Rect windowedBounds;
    private ResizeMode windowedResizeMode;
    private WindowChrome? windowedChrome;
    private bool windowedTopmost;

    protected override void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        if (startupFullscreenApplied)
            return;
        startupFullscreenApplied = true;
        EnterFullscreen();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Handled || e.Key != Key.F11)
            return;

        e.Handled = true;
        if (!e.IsRepeat)
            ToggleFullscreen();
    }

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        if (fullscreen)
            Topmost = true;
    }

    protected override void OnDeactivated(EventArgs e)
    {
        base.OnDeactivated(e);
        if (fullscreen)
            Topmost = windowedTopmost;
    }

    private void ToggleFullscreen()
    {
        if (fullscreen)
            ExitFullscreen();
        else
            EnterFullscreen();
    }

    private void EnterFullscreen()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (!TryGetMonitorInfo(hwnd, out var monitor))
            return;

        windowedBounds = WindowState == WindowState.Normal
            ? new System.Windows.Rect(Left, Top, ActualWidth, ActualHeight)
            : RestoreBounds;
        windowedChrome = WindowChrome.GetWindowChrome(this);
        windowedResizeMode = ResizeMode;
        windowedTopmost = Topmost;

        WindowState = WindowState.Normal;
        WindowChrome.SetWindowChrome(this, null);
        ResizeMode = ResizeMode.NoResize;
        fullscreen = true;
        Topmost = IsActive || windowedTopmost;

        // Win32 uses physical pixels for both the monitor rectangle and window placement.
        var bounds = monitor.Monitor;
        const uint noZOrderOrActivation = 0x0004 | 0x0010;
        if (!SetWindowPos(hwnd, IntPtr.Zero, bounds.Left, bounds.Top,
            bounds.Right - bounds.Left, bounds.Bottom - bounds.Top, noZOrderOrActivation))
            ExitFullscreen();
    }

    private void ExitFullscreen()
    {
        fullscreen = false;
        Topmost = windowedTopmost;
        ResizeMode = windowedResizeMode;
        WindowChrome.SetWindowChrome(this, windowedChrome);

        if (!windowedBounds.IsEmpty)
        {
            Left = windowedBounds.Left;
            Top = windowedBounds.Top;
            Width = windowedBounds.Width;
            Height = windowedBounds.Height;
        }
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var source = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
        source?.AddHook(ApplyMaximizedWorkArea);
    }

    private static IntPtr ApplyMaximizedWorkArea(
        IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int getMinMaxInfo = 0x0024;
        if (message != getMinMaxInfo || lParam == IntPtr.Zero)
            return IntPtr.Zero;

        if (!TryGetMonitorInfo(hwnd, out var info))
            return IntPtr.Zero;

        var bounds = Marshal.PtrToStructure<MinMaxInfo>(lParam);
        bounds.MaxPosition.X = info.WorkArea.Left - info.Monitor.Left;
        bounds.MaxPosition.Y = info.WorkArea.Top - info.Monitor.Top;
        bounds.MaxSize.X = info.WorkArea.Right - info.WorkArea.Left;
        bounds.MaxSize.Y = info.WorkArea.Bottom - info.WorkArea.Top;

        Marshal.StructureToPtr(bounds, lParam, false);
        handled = true;
        return IntPtr.Zero;
    }

    private static bool TryGetMonitorInfo(IntPtr hwnd, out MonitorInfo info)
    {
        const uint nearestMonitor = 2;
        info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        var monitor = MonitorFromWindow(hwnd, nearestMonitor);
        return monitor != IntPtr.Zero && GetMonitorInfo(monitor, ref info);
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(
        IntPtr window, IntPtr insertAfter, int x, int y, int width, int height, uint flags);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);

    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    [StructLayout(LayoutKind.Sequential)]
    private struct Point
    {
        public int X, Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MinMaxInfo
    {
        public Point Reserved, MaxSize, MaxPosition, MinTrackSize, MaxTrackSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public NativeRect Monitor, WorkArea;
        public uint Flags;
    }
}
