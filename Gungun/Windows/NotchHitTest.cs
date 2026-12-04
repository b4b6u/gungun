using Gungun.Interop;
using Gungun.Services.Layout;

namespace Gungun.Windows;

/// <summary>
/// Makes the window's silhouette mean something to Windows: a click in the transparent bite beside an
/// ear falls through to whatever is behind the notch instead of landing on it.
/// </summary>
/// <remarks>
/// The shell is a topmost window wider than it looks, and the extra width is unpainted. Without this,
/// dragging a window by its top edge past the notch, or clicking a browser tab tucked under one of the
/// flares, would hit Gungun and do nothing.
///
/// The window procedure is subclassed rather than replaced: comctl32 chains back to WinUI's own
/// handler, so everything else - activation, drag, DPI, the shell's hover - is untouched.
/// </remarks>
internal sealed class NotchHitTest : IDisposable
{
    private readonly IntPtr _hwnd;
    private readonly NativeMethods.SubclassProc _proc;
    private bool _attached;
    private bool _disposed;

    internal NotchHitTest(IntPtr hwnd)
    {
        _hwnd = hwnd;

        // Held in a field: the delegate must outlive the call or Windows ends up calling freed memory.
        _proc = OnMessage;
        _attached = hwnd != IntPtr.Zero && NativeMethods.SetWindowSubclass(hwnd, _proc, IntPtr.Zero, IntPtr.Zero);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        if (_attached)
        {
            _attached = false;
            NativeMethods.RemoveWindowSubclass(_hwnd, _proc, IntPtr.Zero);
        }
    }

    private IntPtr OnMessage(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam, IntPtr id, IntPtr data)
    {
        if (message == NativeMethods.WM_NCHITTEST && TryIsTransparent(hwnd, lParam))
        {
            return NativeMethods.HTTRANSPARENT;
        }

        return NativeMethods.DefSubclassProc(hwnd, message, wParam, lParam);
    }

    /// <summary>Whether the hit-test point lands in a part of the window that carries no surface.</summary>
    private static bool TryIsTransparent(IntPtr hwnd, IntPtr lParam)
    {
        try
        {
            if (!NativeMethods.GetWindowRect(hwnd, out var rect))
            {
                return false;
            }

            // lParam carries the screen point in two signed 16-bit halves, and those screen
            // coordinates go negative on a display left of the primary. The conversion to
            // window-local DIPs lives in the silhouette so it can be tested without a window.
            var packed = lParam.ToInt64();
            var screenX = unchecked((short)(packed & 0xFFFF));
            var screenY = unchecked((short)((packed >> 16) & 0xFFFF));

            var dpi = NativeMethods.GetDpiForWindow(hwnd);
            var scale = dpi > 0 ? dpi / 96d : 1d;

            return NotchSilhouette.IsTransparentAtScreenPoint(
                screenX,
                screenY,
                rect.Left,
                rect.Top,
                rect.Right - rect.Left,
                rect.Bottom - rect.Top,
                scale);
        }
        catch (Exception)
        {
            // A failed hit-test must never wedge the window: answer "not transparent" and move on.
            return false;
        }
    }
}
