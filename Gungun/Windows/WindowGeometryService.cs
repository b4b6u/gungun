using Gungun.Interop;
using Gungun.Services.Displays;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Windows.Graphics;

namespace Gungun.Windows;

/// <summary>
/// Anchors the overlay to the top-centre of the current display and keeps it there across
/// resolution changes, work-area changes (taskbar moves), monitor topology changes and DPI
/// changes. All window maths is done in physical pixels (what AppWindow/DisplayArea speak),
/// while the UI asks for sizes in DIPs.
/// </summary>
internal sealed class WindowGeometryService : IDisposable
{
    private readonly AppWindow _appWindow;
    private readonly WindowId _windowId;

    private double _scale = 1d;

    private RectInt32? _followedAnchor;
    private double _desiredWidthDips = 1;
    private double _desiredHeightDips = 1;
    private bool _disposed;

    internal WindowGeometryService(AppWindow appWindow, WindowId windowId)
    {
        _appWindow = appWindow;
        _windowId = windowId;
    }

    /// <summary>Raised after any reposition/resize so dependent services can re-sync.</summary>
    internal event EventHandler? GeometryChanged;

    internal double Scale => _scale;

    /// <summary>
    /// Extra width added on each side before centring, so the window can carry surface that sticks out
    /// past the body it is anchored by. The notch's concave ears live out here.
    /// </summary>
    internal double HorizontalBleed { get; set; }

    /// <summary>
    /// True when the overlay belongs against the top of the screen rather than the top of the work
    /// area. The notch is drawn to look like part of the bezel, so it has to sit at the screen edge
    /// even when a taskbar or an appbar has taken the first strip of the desktop.
    /// </summary>
    internal bool AttachToScreenEdge { get; set; }

    internal RectInt32 Bounds =>
        new(_appWindow.Position.X, _appWindow.Position.Y, _appWindow.Size.Width, _appWindow.Size.Height);

    internal void SetScale(double scale)
    {
        if (scale <= 0 || Math.Abs(scale - _scale) < 0.001)
        {
            return;
        }

        _scale = scale;
        Apply();
    }

    /// <summary>Sizes the window from DIPs and snaps it back to the top-centre anchor.</summary>
    internal void Fit(double widthDips, double heightDips)
    {
        _desiredWidthDips = widthDips;
        _desiredHeightDips = heightDips;
        Apply();
    }

    /// <summary>
    /// Re-reads the display after a WM_DISPLAYCHANGE / WM_SETTINGCHANGE / WM_DPICHANGED and
    /// re-applies the last requested size.
    /// </summary>
    internal void ReAnchor(IntPtr hwnd)
    {
        try
        {
            var dpi = NativeMethods.GetDpiForWindow(hwnd);
            if (dpi > 0)
            {
                _scale = dpi / 96d;
            }
        }
        catch (Exception)
        {
            // Keep the previous scale.
        }

        Apply();
    }

    private void Apply()
    {
        if (_disposed)
        {
            return;
        }

        var workArea = GetAnchorRect();

        // Top-centre anchor, recomputed from DIPs every time so a scale change resizes as well as
        // moves; the maths itself is in DisplayHandoff.Anchor, which is unit-tested.
        // The bleed is added symmetrically, so the body stays centred where it would have been
        // without it and only the window grows.
        var (x, y, width, height) = DisplayHandoff.Anchor(
            new WorkRect(workArea.X, workArea.Y, workArea.Width, workArea.Height),
            _desiredWidthDips + (2 * Math.Max(0, HorizontalBleed)),
            _desiredHeightDips,
            _scale);

        try
        {
            _appWindow.MoveAndResize(new RectInt32(x, y, width, height));
        }
        catch (Exception)
        {
            // Resizes can fail transiently while the window is hidden/shown; the next
            // Fit()/ReAnchor() retries.
            return;
        }

        GeometryChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Anchors the overlay to a named display instead of whichever one the window is on. This is
    /// the whole of the multi-monitor handoff: the next Fit/Apply centres on that screen's work area,
    /// or on the screen itself when <see cref="AttachToScreenEdge"/> is on.
    /// </summary>
    internal void Follow(RectInt32 workArea, RectInt32 screenBounds, double scale)
    {
        var anchor = AttachToScreenEdge ? screenBounds : workArea;

        var sameArea = _followedAnchor is { } current && current.X == anchor.X && current.Y == anchor.Y &&
                       current.Width == anchor.Width && current.Height == anchor.Height;

        if (sameArea && Math.Abs(scale - _scale) < 0.001)
        {
            return;
        }

        // Take the destination's scale first: Apply sizes the window from DIPs, so without this the
        // overlay would land on a 150% screen at the size it had on the 100% one, then jump when
        // WM_DPICHANGED arrived a frame later.
        if (scale > 0)
        {
            _scale = scale;
        }

        _followedAnchor = anchor;
        Apply();
    }

    private RectInt32 GetAnchorRect()
    {
        try
        {
            if (_followedAnchor is { } followed)
            {
                return followed;
            }

            var area = DisplayArea.GetFromWindowId(_windowId, DisplayAreaFallback.Primary);
            return AttachToScreenEdge ? area.OuterBounds : area.WorkArea;
        }
        catch (Exception)
        {
            return new RectInt32(0, 0, 1920, 1080);
        }
    }

    public void Dispose()
    {
        _disposed = true;
    }
}
