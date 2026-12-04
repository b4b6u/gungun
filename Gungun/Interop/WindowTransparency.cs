using System.Runtime.InteropServices;

namespace Gungun.Interop;

/// <summary>
/// Puts the overlay on DWM's per-pixel-alpha path, so the pixels the shell leaves unpainted are the
/// desktop rather than a colour.
/// </summary>
/// <remarks>
/// WinUI paints an opaque, theme-coloured fill behind the XAML island. Without this the margins
/// beside a folded pill, the bites inside the ears and the corners of the body came out white -
/// the desktop never got a chance to show through. WS_EX_NOREDIRECTIONBITMAP tells DWM to composite
/// the window from the composition tree instead of a GDI redirection bitmap, and the class
/// background brush is cleared so GDI never repaints white underneath it.
///
/// The order matters twice over. The redirection bitmap is allocated the first time the XAML island
/// is laid out, so the window is hidden and the flag set before <c>InitializeComponent</c>: applying
/// it afterwards leaves the bitmap in place on SDR displays. And the flag does not survive the
/// AppWindow presenter, the system backdrop controller or a display-topology change, each of which
/// rewrites GWL_EXSTYLE, so <see cref="Apply"/> is re-run after every one of them.
/// </remarks>
internal static class WindowTransparency
{
    /// <summary>Hides the window while the XAML island is being built, so no opaque frame is presented.</summary>
    internal static void Hide(IntPtr hwnd)
    {
        if (hwnd != IntPtr.Zero)
        {
            NativeMethods.ShowWindow(hwnd, NativeMethods.SW_HIDE);
        }
    }

    /// <summary>
    /// Re-applies the alpha path. Safe to call repeatedly: every call re-reads the current style
    /// bits, so a presenter or backdrop that cleared the flag is corrected rather than compounded.
    /// </summary>
    /// <remarks>
    /// Nothing here is checked afterwards. Some systems refuse WS_EX_NOREDIRECTIONBITMAP and still
    /// composite per-pixel once the class brush and the erase message are out of the way, so the
    /// style bit is best-effort and the rendered margins are the only proof that matters.
    /// </remarks>
    internal static void Apply(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        try
        {
            // The class brush is what GDI fills an invalidated window with, and it is the white that
            // used to show through. NULL_BRUSH paints nothing at all.
            NativeMethods.SetClassLongPtr(
                hwnd,
                NativeMethods.GCLP_HBRBACKGROUND,
                NativeMethods.GetStockObject(NativeMethods.NULL_BRUSH));

            var style = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_STYLE).ToInt64();
            var trimmed = style & ~(NativeMethods.WS_BORDER | NativeMethods.WS_DLGFRAME | NativeMethods.WS_THICKFRAME);
            if (trimmed != style)
            {
                NativeMethods.SetWindowLongPtr(hwnd, NativeMethods.GWL_STYLE, new IntPtr(trimmed));
            }

            var exStyle = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE).ToInt64();
            var wanted = (exStyle | NativeMethods.WS_EX_NOREDIRECTIONBITMAP) & ~NativeMethods.WS_EX_WINDOWEDGE;
            if (wanted != exStyle)
            {
                NativeMethods.SetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE, new IntPtr(wanted));
            }

            // Flush the style change to the frame before the glass is extended over it.
            NativeMethods.SetWindowPos(
                hwnd,
                IntPtr.Zero,
                0,
                0,
                0,
                0,
                NativeMethods.SWP_FRAMECHANGED
                | NativeMethods.SWP_NOMOVE
                | NativeMethods.SWP_NOSIZE
                | NativeMethods.SWP_NOZORDER
                | NativeMethods.SWP_NOACTIVATE);

            // The frame extension is re-asserted on every show, and DWM refuses it while the window
            // is still hidden.
            WindowStyle.ExtendGlassIntoClientArea(hwnd);
        }
        catch (Exception ex) when (ex is EntryPointNotFoundException or DllNotFoundException)
        {
            // Nothing to recover: the shell simply keeps the background it would have had.
        }
    }

    /// <summary>
    /// Gives every child window WinUI created - the content island, its input site, the presenter -
    /// the same empty class brush. Each one inherits the opaque white from its window class and
    /// paints it independently, so patching the root alone leaves white rectangles behind
    /// translucent XAML. They only exist once the island has been laid out.
    /// </summary>
    /// <returns>How many child windows were given the empty brush.</returns>
    internal static int ApplyToChildren(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
        {
            return 0;
        }

        var cleared = 0;

        try
        {
            var brush = NativeMethods.GetStockObject(NativeMethods.NULL_BRUSH);

            NativeMethods.EnumChildWindows(
                hwnd,
                (child, _) =>
                {
                    NativeMethods.SetClassLongPtr(child, NativeMethods.GCLP_HBRBACKGROUND, brush);
                    cleared++;
                    return true;
                },
                IntPtr.Zero);
        }
        catch (Exception ex) when (ex is EntryPointNotFoundException or DllNotFoundException)
        {
            return cleared;
        }

        return cleared;
    }
}
