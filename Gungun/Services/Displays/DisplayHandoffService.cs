using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;
using Gungun.Interop;
using Windows.Graphics;

namespace Gungun.Services.Displays;

internal sealed class DisplayChangedEventArgs : EventArgs
{
    internal DisplayChangedEventArgs(RectInt32 workArea, RectInt32 screenBounds, double scale)
    {
        WorkArea = workArea;
        ScreenBounds = screenBounds;
        Scale = scale;
    }

    /// <summary>Where the overlay should sit: that display's work area, in physical pixels.</summary>
    internal RectInt32 WorkArea { get; }

    /// <summary>
    /// That display bezel to bezel, in physical pixels. The notch is pinned to the top of this rather
    /// than of the work area, so a taskbar or an appbar along the top of the screen cannot push it
    /// down away from the bezel it is meant to touch.
    /// </summary>
    internal RectInt32 ScreenBounds { get; }

    /// <summary>
    /// That display's own DPI scale, read from the monitor before the window moves. Waiting for
    /// WM_DPICHANGED would mean positioning with the old screen's scale first.
    /// </summary>
    internal double Scale { get; }
}

/// <summary>
/// Keeps the overlay on the screen the cursor is on, and gets out of the way of full-screen video.
///
/// Two cheap polls rather than a mouse hook: a low-level hook would run on every mouse move for a
/// window that is often hidden, while the overlay only ever needs to follow the pointer once every
/// second or so. The foreground-window check rides the same tick.
/// </summary>
internal sealed class DisplayHandoffService : IDisposable
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(700);

    private readonly IntPtr _hwnd;
    private readonly DispatcherQueueTimer _timer;

    private ulong _current;
    private bool? _obscured;
    private bool _disposed;

    internal DisplayHandoffService(IntPtr hwnd, DispatcherQueue dispatcher)
    {
        _hwnd = hwnd;

        _timer = dispatcher.CreateTimer();
        _timer.Interval = PollInterval;
        _timer.IsRepeating = true;
        _timer.Tick += (_, _) => Poll();
        _timer.Start();
    }

    /// <summary>The cursor moved onto a different display.</summary>
    internal event EventHandler<DisplayChangedEventArgs>? DisplayChanged;

    /// <summary>A full-screen window started covering the display, or stopped.</summary>
    internal event EventHandler<bool>? ObscuredChanged;

    internal void Poll()
    {
        if (_disposed || !TryCursorDisplay(out var id, out var bounds, out var work, out var scale))
        {
            return;
        }

        if (_current != id)
        {
            _current = id;
            DisplayChanged?.Invoke(
                this,
                new DisplayChangedEventArgs(work, new RectInt32(bounds.X, bounds.Y, bounds.Width, bounds.Height), scale));
        }

        var obscured = IsObscured(bounds);
        if (_obscured != obscured)
        {
            _obscured = obscured;
            ObscuredChanged?.Invoke(this, obscured);
        }
    }

    /// <summary>Set after a display change so a foreground-window check runs straight away.</summary>
    internal void Rescan() => _obscured = null;

    /// <summary>
    /// Whether something still covers the display under the cursor, asked fresh. The polling event
    /// only fires on a change, so a window that closes while the poll is missing it - or a monitor
    /// that disappears mid-check - could otherwise leave the overlay waiting forever.
    /// </summary>
    internal bool IsObscuredNow() =>
        TryCursorDisplay(out _, out var bounds, out _, out _) && IsObscured(bounds);

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _timer.Stop();
    }

    /// <summary>
    /// The display under the cursor, read once for both the handoff and the full-screen check.
    /// False when there is no cursor or no monitor, which both callers treat as nothing to say.
    /// </summary>
    private static bool TryCursorDisplay(
        out ulong id, out DisplayRect bounds, out RectInt32 work, out double scale)
    {
        id = 0;
        bounds = default;
        work = default;
        scale = 1;

        if (!NativeMethods.GetCursorPos(out var cursor))
        {
            return false;
        }

        var monitors = EnumerateMonitors();
        if (monitors.Count == 0)
        {
            return false;
        }

        var hit = DisplayHandoff.DisplayAt(monitors.Select(m => m.Rect).ToList(), cursor.X, cursor.Y)
                  ?? monitors.FirstOrDefault(m => (m.Flags & NativeMethods.MONITORINFOF_PRIMARY) != 0).Rect;

        var monitor = monitors.FirstOrDefault(m => m.Rect.Id == hit.Id);
        if (monitor.Rect.Width == 0)
        {
            return false;
        }

        (id, bounds, work, scale) = (monitor.Rect.Id, monitor.Rect, monitor.Work, monitor.Scale);
        return true;
    }

    /// <summary>
    /// Monitors straight from Win32: a monitor handle is a stable id for this purpose, and the
    /// rectangles come back in the same virtual-screen pixels as the cursor, which is exactly what
    /// the hit test and the window move both need.
    /// </summary>
    private static List<(DisplayRect Rect, RectInt32 Work, int Flags, double Scale)> EnumerateMonitors()
    {
        var list = new List<(DisplayRect, RectInt32, int, double)>();

        try
        {
            NativeMethods.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr monitor, IntPtr hdc, ref NativeMethods.RECT rect, IntPtr data) =>
            {
                var info = new NativeMethods.MONITORINFO { cbSize = Marshal.SizeOf<NativeMethods.MONITORINFO>() };
                if (!NativeMethods.GetMonitorInfo(monitor, ref info))
                {
                    return true;
                }

                var bounds = info.rcMonitor;
                var work = info.rcWork;
                list.Add((
                    new DisplayRect(bounds.Left, bounds.Top, bounds.Right - bounds.Left, bounds.Bottom - bounds.Top, (ulong)monitor.ToInt64()),
                    new RectInt32(work.Left, work.Top, work.Right - work.Left, work.Bottom - work.Top),
                    info.dwFlags,
                    ScaleOf(monitor)));
                return true;
            }, IntPtr.Zero);
        }
        catch (Exception ex)
        {
            AppLogger.Log("The displays could not be enumerated", ex);
        }

        return list;
    }

    /// <summary>
    /// A monitor's effective DPI scale, asked of the monitor itself so it is right for a screen the
    /// window has not moved to yet. A failure answers 1.0 rather than 0, which would size a window
    /// to nothing.
    /// </summary>
    private static double ScaleOf(IntPtr monitor)
    {
        try
        {
            if (NativeMethods.GetDpiForMonitor(monitor, NativeMethods.MDT_EFFECTIVE_DPI, out var dpiX, out _) == 0 && dpiX > 0)
            {
                return dpiX / 96d;
            }
        }
        catch (Exception ex)
        {
            AppLogger.Log("A display's DPI could not be read", ex);
        }

        return 1d;
    }

    /// <summary>
    /// True when the window in front covers this whole display. Our own window never counts: the
    /// overlay is topmost, and treating it as full-screen would hide it the moment it opened.
    /// </summary>
    private bool IsObscured(DisplayRect display)
    {
        try
        {
            var foreground = NativeMethods.GetForegroundWindow();
            if (foreground == IntPtr.Zero || foreground == _hwnd)
            {
                return false;
            }

            if (!NativeMethods.GetWindowRect(foreground, out var rect))
            {
                return false;
            }

            var window = new DisplayRect(
                rect.Left,
                rect.Top,
                Math.Max(0, rect.Right - rect.Left),
                Math.Max(0, rect.Bottom - rect.Top),
                0);

            return DisplayHandoff.CoversWholeDisplay(window, display);
        }
        catch (Exception)
        {
            return false;
        }
    }
}
