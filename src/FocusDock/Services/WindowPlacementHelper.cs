using System.Runtime.InteropServices;
using System.Windows;
using FocusDock.Models;

namespace FocusDock.Services;

public readonly record struct PixelRect(int Left, int Top, int Right, int Bottom)
{
    public int Width => Right - Left;
    public int Height => Bottom - Top;
}

public sealed record MonitorDisplayInfo(
    IntPtr Handle,
    PixelRect MonitorBounds,
    PixelRect WorkArea,
    bool IsPrimary,
    double ScaleX,
    double ScaleY);

public static class WindowPlacementHelper
{
    private const uint MonitorDefaultToNull = 0;
    private const uint MonitorDefaultToPrimary = 1;
    private const uint MonitorDefaultToNearest = 2;
    private const uint MonitorInfoPrimaryFlag = 1;
    private const int MdtEffectiveDpi = 0;

    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoZOrder = 0x0004;
    private const uint SwpNoActivate = 0x0010;
    private const int GwlExStyle = -20;
    private const int WsExLayered = 0x00080000;
    private const uint LwaAlpha = 0x00000002;

    public static IReadOnlyList<MonitorDisplayInfo> GetMonitors()
    {
        var monitors = new List<MonitorDisplayInfo>();

        EnumDisplayMonitors(
            IntPtr.Zero,
            IntPtr.Zero,
            (IntPtr hMonitor, IntPtr _, ref RECT _, IntPtr _) =>
            {
                var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
                if (GetMonitorInfo(hMonitor, ref info))
                {
                    var (scaleX, scaleY) = GetMonitorDpiScale(hMonitor);
                    monitors.Add(new MonitorDisplayInfo(
                        hMonitor,
                        ToPixelRect(info.rcMonitor),
                        ToPixelRect(info.rcWork),
                        (info.dwFlags & MonitorInfoPrimaryFlag) != 0,
                        scaleX,
                        scaleY));
                }

                return true;
            },
            IntPtr.Zero);

        if (monitors.Count == 0)
        {
            var work = SystemParameters.WorkArea;
            var fallbackRect = new PixelRect(
                (int)Math.Round(work.Left),
                (int)Math.Round(work.Top),
                (int)Math.Round(work.Right),
                (int)Math.Round(work.Bottom));
            monitors.Add(new MonitorDisplayInfo(IntPtr.Zero, fallbackRect, fallbackRect, true, 1.0, 1.0));
        }

        return monitors;
    }

    public static MonitorDisplayInfo GetPrimaryMonitor(IReadOnlyList<MonitorDisplayInfo> monitors) =>
        monitors.FirstOrDefault(m => m.IsPrimary) ?? monitors[0];

    public static PixelRect ComputeCenteredOnActiveMonitorBounds(double widthDip, double heightDip)
    {
        var monitors = GetMonitors();
        var activeMonitor = GetActiveMonitor(monitors);

        var safeWidthDip = Math.Max(1, widthDip);
        var safeHeightDip = Math.Max(1, heightDip);
        var widthPx = (int)Math.Round(safeWidthDip * activeMonitor.ScaleX);
        var heightPx = (int)Math.Round(safeHeightDip * activeMonitor.ScaleY);

        var work = activeMonitor.WorkArea;
        var clampedWidth = Math.Min(widthPx, Math.Max(1, work.Width));
        var clampedHeight = Math.Min(heightPx, Math.Max(1, work.Height));

        var left = work.Left + Math.Max(0, (work.Width - clampedWidth) / 2);
        var top = work.Top + Math.Max(0, (work.Height - clampedHeight) / 2);

        return ClampToWorkArea(
            new PixelRect(left, top, left + clampedWidth, top + clampedHeight),
            activeMonitor,
            Math.Min(clampedWidth, Math.Max(1, work.Width)),
            Math.Min(clampedHeight, Math.Max(1, work.Height)));
    }

    private static MonitorDisplayInfo GetActiveMonitor(IReadOnlyList<MonitorDisplayInfo> monitors)
    {
        var foregroundWindow = GetForegroundWindow();
        if (foregroundWindow != IntPtr.Zero)
        {
            var monitorHandle = MonitorFromWindow(foregroundWindow, MonitorDefaultToNull);
            var matched = monitors.FirstOrDefault(m => m.Handle == monitorHandle);
            if (matched is not null)
            {
                return matched;
            }
        }

        if (GetCursorPos(out var cursorPoint))
        {
            var cursorMonitor = MonitorFromPoint(cursorPoint, MonitorDefaultToNearest);
            var matched = monitors.FirstOrDefault(m => m.Handle == cursorMonitor);
            if (matched is not null)
            {
                return matched;
            }
        }

        return GetPrimaryMonitor(monitors);
    }

    public static PixelRect ComputeInitialBounds(WindowSettings settings)
    {
        var monitors = GetMonitors();

        if (!settings.Left.HasValue || !settings.Top.HasValue)
        {
            return ComputeFirstLaunchBounds(GetPrimaryMonitor(monitors), settings);
        }

        var savedLeft = (int)Math.Round(settings.Left.Value);
        var savedTop = (int)Math.Round(settings.Top.Value);
        var widthDip = Math.Max(WindowSettings.MinWidth, settings.Width);
        var heightDip = Math.Max(WindowSettings.MinHeight, settings.Height);

        var targetMonitor = FindBestMonitorForSavedPosition(monitors, savedLeft, savedTop, widthDip, heightDip);

        var desiredWidthPx = (int)Math.Round(widthDip * targetMonitor.ScaleX);
        var desiredHeightPx = (int)Math.Round(heightDip * targetMonitor.ScaleY);
        var minWidthPx = (int)Math.Ceiling(WindowSettings.MinWidth * targetMonitor.ScaleX);
        var minHeightPx = (int)Math.Ceiling(WindowSettings.MinHeight * targetMonitor.ScaleY);

        var desiredRect = new PixelRect(
            savedLeft,
            savedTop,
            savedLeft + desiredWidthPx,
            savedTop + desiredHeightPx);

        return ClampToWorkArea(desiredRect, targetMonitor, minWidthPx, minHeightPx);
    }

    public static bool EnsureAccessibleOnScreen(IntPtr hwnd, double logicalWidth, double logicalHeight)
    {
        if (hwnd == IntPtr.Zero || !TryGetWindowRect(hwnd, out var currentRect))
        {
            return false;
        }

        var monitors = GetMonitors();
        var targetMonitor = FindBestMonitorForWindow(hwnd, currentRect, monitors);

        var minWidthPx = (int)Math.Ceiling(WindowSettings.MinWidth * targetMonitor.ScaleX);
        var minHeightPx = (int)Math.Ceiling(WindowSettings.MinHeight * targetMonitor.ScaleY);

        var desiredWidthPx = currentRect.Width > 0
            ? currentRect.Width
            : (int)Math.Round(Math.Max(WindowSettings.MinWidth, logicalWidth) * targetMonitor.ScaleX);
        var desiredHeightPx = currentRect.Height > 0
            ? currentRect.Height
            : (int)Math.Round(Math.Max(WindowSettings.MinHeight, logicalHeight) * targetMonitor.ScaleY);

        var desiredRect = new PixelRect(
            currentRect.Left,
            currentRect.Top,
            currentRect.Left + desiredWidthPx,
            currentRect.Top + desiredHeightPx);

        var clamped = ClampToWorkArea(desiredRect, targetMonitor, minWidthPx, minHeightPx);
        if (clamped == currentRect)
        {
            return false;
        }

        ApplyBounds(hwnd, clamped);
        return true;
    }

    public static void ApplyPosition(IntPtr hwnd, int left, int top)
    {
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        SetWindowPos(
            hwnd,
            IntPtr.Zero,
            left,
            top,
            0,
            0,
            SwpNoSize | SwpNoZOrder | SwpNoActivate);
    }

    public static void ApplyBounds(IntPtr hwnd, PixelRect target)
    {
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        // Move to the target position first so Windows updates the window's DPI if crossing monitors.
        SetWindowPos(
            hwnd,
            IntPtr.Zero,
            target.Left,
            target.Top,
            0,
            0,
            SwpNoSize | SwpNoZOrder | SwpNoActivate);

        // Then enforce the exact physical position and dimensions at the target monitor's DPI.
        SetWindowPos(
            hwnd,
            IntPtr.Zero,
            target.Left,
            target.Top,
            target.Width,
            target.Height,
            SwpNoZOrder | SwpNoActivate);
    }

    public static void ApplyWindowOpacity(IntPtr hwnd, double opacity)
    {
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        var clamped = Math.Clamp(opacity, WindowSettings.MinOpacity, WindowSettings.MaxOpacity);
        var exStyle = GetWindowLong(hwnd, GwlExStyle);

        if (clamped >= 0.999)
        {
            if ((exStyle & WsExLayered) != 0)
            {
                SetWindowLong(hwnd, GwlExStyle, exStyle & ~WsExLayered);
            }
            return;
        }

        if ((exStyle & WsExLayered) == 0)
        {
            SetWindowLong(hwnd, GwlExStyle, exStyle | WsExLayered);
        }

        var alpha = (byte)Math.Round(clamped * 255);
        SetLayeredWindowAttributes(hwnd, 0, alpha, LwaAlpha);
    }

    public static bool TryGetWindowRect(IntPtr hwnd, out PixelRect rect)
    {
        if (hwnd != IntPtr.Zero && GetWindowRect(hwnd, out var raw))
        {
            rect = ToPixelRect(raw);
            return true;
        }

        rect = default;
        return false;
    }

    private static PixelRect ComputeFirstLaunchBounds(MonitorDisplayInfo primary, WindowSettings settings)
    {
        var workLeftDip = primary.WorkArea.Left / primary.ScaleX;
        var workTopDip = primary.WorkArea.Top / primary.ScaleY;
        var workRightDip = primary.WorkArea.Right / primary.ScaleX;
        var workHeightDip = primary.WorkArea.Height / primary.ScaleY;

        var widthDip = Math.Max(WindowSettings.MinWidth, settings.Width);
        var heightDip = Math.Min(WindowSettings.DefaultHeight, Math.Max(WindowSettings.MinHeight, workHeightDip - 32));
        var leftDip = Math.Max(workLeftDip + 8, workRightDip - widthDip - 22);
        var topDip = workTopDip + Math.Max(12, (workHeightDip - heightDip) / 2);

        var leftPx = (int)Math.Round(leftDip * primary.ScaleX);
        var topPx = (int)Math.Round(topDip * primary.ScaleY);
        var widthPx = (int)Math.Round(widthDip * primary.ScaleX);
        var heightPx = (int)Math.Round(heightDip * primary.ScaleY);
        var minWidthPx = (int)Math.Ceiling(WindowSettings.MinWidth * primary.ScaleX);
        var minHeightPx = (int)Math.Ceiling(WindowSettings.MinHeight * primary.ScaleY);

        var desired = new PixelRect(leftPx, topPx, leftPx + widthPx, topPx + heightPx);
        return ClampToWorkArea(desired, primary, minWidthPx, minHeightPx);
    }

    private static MonitorDisplayInfo FindBestMonitorForSavedPosition(
        IReadOnlyList<MonitorDisplayInfo> monitors,
        int savedLeft,
        int savedTop,
        double widthDip,
        double heightDip)
    {
        MonitorDisplayInfo? bestMonitor = null;
        long bestIntersectionArea = 0;

        foreach (var monitor in monitors)
        {
            var scaledWidth = (int)Math.Round(widthDip * monitor.ScaleX);
            var scaledHeight = (int)Math.Round(heightDip * monitor.ScaleY);
            var candidateRect = new PixelRect(
                savedLeft,
                savedTop,
                savedLeft + scaledWidth,
                savedTop + scaledHeight);

            var overlapWidth = Math.Min(candidateRect.Right, monitor.WorkArea.Right) -
                               Math.Max(candidateRect.Left, monitor.WorkArea.Left);
            var overlapHeight = Math.Min(candidateRect.Bottom, monitor.WorkArea.Bottom) -
                                Math.Max(candidateRect.Top, monitor.WorkArea.Top);

            if (overlapWidth >= 40 && overlapHeight >= 30)
            {
                var area = (long)overlapWidth * overlapHeight;
                if (area > bestIntersectionArea)
                {
                    bestIntersectionArea = area;
                    bestMonitor = monitor;
                }
            }
        }

        if (bestMonitor is not null)
        {
            return bestMonitor;
        }

        var probeRect = new RECT
        {
            Left = savedLeft,
            Top = savedTop,
            Right = savedLeft + (int)Math.Round(widthDip),
            Bottom = savedTop + (int)Math.Round(heightDip)
        };
        var nearestHandle = MonitorFromRect(ref probeRect, MonitorDefaultToNearest);
        return monitors.FirstOrDefault(m => m.Handle == nearestHandle) ?? GetPrimaryMonitor(monitors);
    }

    private static MonitorDisplayInfo FindBestMonitorForWindow(
        IntPtr hwnd,
        PixelRect currentRect,
        IReadOnlyList<MonitorDisplayInfo> monitors)
    {
        var windowMonitorHandle = MonitorFromWindow(hwnd, MonitorDefaultToNearest);
        var matched = monitors.FirstOrDefault(m => m.Handle == windowMonitorHandle);
        if (matched is not null)
        {
            var overlapWidth = Math.Min(currentRect.Right, matched.WorkArea.Right) -
                               Math.Max(currentRect.Left, matched.WorkArea.Left);
            var overlapHeight = Math.Min(currentRect.Bottom, matched.WorkArea.Bottom) -
                                Math.Max(currentRect.Top, matched.WorkArea.Top);
            if (overlapWidth > 0 && overlapHeight > 0)
            {
                return matched;
            }
        }

        var rect = new RECT
        {
            Left = currentRect.Left,
            Top = currentRect.Top,
            Right = currentRect.Right,
            Bottom = currentRect.Bottom
        };
        var nearestHandle = MonitorFromRect(ref rect, MonitorDefaultToNearest);
        return monitors.FirstOrDefault(m => m.Handle == nearestHandle) ?? GetPrimaryMonitor(monitors);
    }

    private static PixelRect ClampToWorkArea(
        PixelRect desired,
        MonitorDisplayInfo monitor,
        int minWidthPx,
        int minHeightPx)
    {
        var work = monitor.WorkArea;
        var maxWidth = Math.Max(1, work.Width);
        var maxHeight = Math.Max(1, work.Height);

        var effectiveMinWidth = Math.Min(minWidthPx, maxWidth);
        var effectiveMinHeight = Math.Min(minHeightPx, maxHeight);

        var width = Math.Clamp(desired.Width, effectiveMinWidth, maxWidth);
        var height = Math.Clamp(desired.Height, effectiveMinHeight, maxHeight);

        var maxLeft = Math.Max(work.Left, work.Right - width);
        var maxTop = Math.Max(work.Top, work.Bottom - height);

        var left = Math.Clamp(desired.Left, work.Left, maxLeft);
        var top = Math.Clamp(desired.Top, work.Top, maxTop);

        return new PixelRect(left, top, left + width, top + height);
    }

    private static (double ScaleX, double ScaleY) GetMonitorDpiScale(IntPtr hMonitor)
    {
        try
        {
            if (GetDpiForMonitor(hMonitor, MdtEffectiveDpi, out var dpiX, out var dpiY) == 0 &&
                dpiX > 0 && dpiY > 0)
            {
                return (dpiX / 96.0, dpiY / 96.0);
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            // Fall back to standard 96 DPI if shcore.dll is unavailable.
        }

        return (1.0, 1.0);
    }

    private static PixelRect ToPixelRect(RECT rect) =>
        new(rect.Left, rect.Top, rect.Right, rect.Bottom);

    private delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdcMonitor, ref RECT lprcMonitor, IntPtr dwData);

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    [DllImport("user32.dll")]
    private static extern bool EnumDisplayMonitors(
        IntPtr hdc,
        IntPtr lprcClip,
        MonitorEnumProc lpfnEnum,
        IntPtr dwData);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromRect([In] ref RECT lprc, uint dwFlags);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(POINT pt, uint dwFlags);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out POINT lpPoint);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(
        IntPtr hWnd,
        IntPtr hWndInsertAfter,
        int X,
        int Y,
        int cx,
        int cy,
        uint uFlags);

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint crKey, byte bAlpha, uint dwFlags);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);
}
