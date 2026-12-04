namespace Gungun.Services.Displays;

/// <summary>The three things the overlay can be doing when it is asked to get out of the way.</summary>
internal enum OverlayMode
{
    Hidden,
    Pill,
    Expanded,
}

/// <summary>
/// What the overlay should go back to once the full-screen app is done with the display. Kept
/// separate from the window so the policy - restore exactly what left, never invent a surface the
/// user had turned off - can be tested without a monitor.
/// </summary>
internal static class OverlayRestore
{
    internal static OverlayMode AfterFullscreen(OverlayMode before, bool stillObscured, bool pillEnabled) =>
        stillObscured ? OverlayMode.Hidden
        : before == OverlayMode.Pill && !pillEnabled ? OverlayMode.Hidden
        : before;

    /// <summary>True when this mode actually shows a window, which is what "was it visible" means.</summary>
    internal static bool ShowsWindow(OverlayMode mode) => mode != OverlayMode.Hidden;
}
