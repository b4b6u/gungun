namespace Gungun.Services.Displays;

/// <summary>A screen rectangle in physical pixels, free of WinRT so the maths stays testable.</summary>
internal readonly record struct WorkRect(int X, int Y, int Width, int Height);

/// <summary>One display's physical rectangle, in the same pixel space as the cursor.</summary>
internal readonly record struct DisplayRect(int X, int Y, int Width, int Height, ulong Id)
{
    internal bool Contains(int x, int y) =>
        x >= X && x < X + Width && y >= Y && y < Y + Height;
}

/// <summary>
/// The two decisions behind following the cursor between screens, kept free of Win32 so they can
/// be reasoned about: which display a point is on, and whether something is covering one whole.
/// </summary>
internal static class DisplayHandoff
{
    /// <summary>
    /// The display under a point. Windows' own MonitorFromPoint falls back to the nearest monitor
    /// for a point off every screen; this returns null instead, and the caller keeps the current
    /// display, which avoids a jump during a drag across a gap.
    /// </summary>
    internal static DisplayRect? DisplayAt(IReadOnlyList<DisplayRect> displays, int x, int y)
    {
        foreach (var display in displays)
        {
            if (display.Contains(x, y))
            {
                return display;
            }
        }

        return null;
    }

    /// <summary>
    /// DIPs to physical pixels on a display of this scale. Rounding is done once, at the end, so a
    /// 1.25 display does not accumulate half pixels across a width and a height.
    /// </summary>
    internal static int Physical(double dips, double scale) =>
        Math.Max(1, (int)Math.Round(dips * (scale > 0 ? scale : 1d)));

    /// <summary>
    /// The top-centre anchor for a window of this DIP size on this work area at this scale, all in
    /// physical pixels. Passing the target display's scale is the point: a window handed to a 150%
    /// screen before its DPI message arrives would otherwise be sized for the old screen.
    /// </summary>
    internal static (int X, int Y, int Width, int Height) Anchor(
        WorkRect workArea,
        double widthDips,
        double heightDips,
        double scale)
    {
        var width = Math.Clamp(Physical(widthDips, scale), 1, Math.Max(1, workArea.Width));
        var height = Math.Clamp(Physical(heightDips, scale), 1, Math.Max(1, workArea.Height));
        var x = workArea.X + Math.Max(0, (workArea.Width - width) / 2);
        return (x, workArea.Y, width, height);
    }

    /// <summary>
    /// Whether a foreground window covers the display, which is how a full-screen video or a game
    /// looks from the outside. A few pixels of slack absorb the window borders and rounded corners
    /// that some players keep.
    /// </summary>
    internal static bool CoversWholeDisplay(DisplayRect window, DisplayRect display, int slack = 2) =>
        window.X <= display.X + slack &&
        window.Y <= display.Y + slack &&
        window.X + window.Width >= display.X + display.Width - slack &&
        window.Y + window.Height >= display.Y + display.Height - slack;
}
