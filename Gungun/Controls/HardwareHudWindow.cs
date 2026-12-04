using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Gungun.Interop;
using Gungun.Localization;
using Gungun.Services;
using Gungun.Services.Hardware;
using Gungun.Settings;
using Windows.Graphics;
using WinColor = global::Windows.UI.Color;

namespace Gungun.Controls;

/// <summary>
/// The level pill on its own window, for when the shell is parked and there is no notch to draw in.
/// </summary>
/// <remarks>
/// It is the same pill, at the same size, in the same place the folded notch would be - top centre of
/// the display under the cursor - so a slide reads the same whether the notch happens to be on screen
/// or not. The window is created on the first slide and kept hidden the rest of the time, because a
/// window that is always there would eat clicks aimed at the top edge of whatever is behind it.
///
/// Chrome is configured exactly like the shell: no border, no title bar, not in the task switcher, no
/// activation, always on top, and DWM's own 8 DIP rounding. The material is the notch's own, layer for
/// layer - tint, sheen, header wash and liquid rim - because that is what makes it read as the notch
/// rather than as a little box in a different finish.
/// </remarks>
internal sealed class HardwareHudWindow : IDisposable
{
    /// <summary>The folded notch's own size, so the pill sits in the same footprint.</summary>
    private const double PillWidth = 200;

    private const double PillHeight = 30;

    private const double PillRadius = 8;

    /// <summary>Only a fallback, for the case where the shell has not painted its brush yet.</summary>
    private static readonly WinColor FallbackFill = WinColor.FromArgb(0xFF, 0x00, 0x00, 0x00);

    private readonly Window _window;
    private readonly HardwareHudPill _pill;
    private readonly Grid _frame;
    private readonly Grid _liquid;
    private readonly IntPtr _hwnd;

    private bool _visible;
    private bool _disposed;

    internal HardwareHudWindow(DispatcherQueue dispatcher)
    {
        _window = new Window { Title = Loc.T("window.level-title", "Gungun level") };

        // The alpha path comes before anything is laid out, exactly as the shell and the shelf strip
        // do it: the redirection bitmap is allocated the first time the tree is presented, and a flag
        // set after that leaves the bitmap - and its opaque fill - in place.
        _hwnd = WinRT.Interop.WindowNative.GetWindowHandle(_window);
        WindowTransparency.Hide(_hwnd);
        WindowTransparency.Apply(_hwnd);

        // The shell's own brushes, not copies of their colours: the tint and the clarity setting land
        // in those one instances, so this pill is as clear as the notch it stands in for, and the
        // layers are the same ones the trays draw - the body tint, the liquid sheen, the header wash
        // and the lit rim. They live inside the pill's own frame rather than beside it, because the
        // frame is what fades out; a separate layer would stay lit behind it.
        var fill = new Border
        {
            Background = ThemeBrushes.Of("GungunShellBrush", FallbackFill),
            CornerRadius = new CornerRadius(PillRadius),
        };

        // One switch for the liquid finish: the rim, the sheen and the header wash live or die
        // together, exactly as they do on the shell and on the shelf strip.
        _liquid = new Grid { Visibility = Visibility.Collapsed, IsHitTestVisible = false };
        _liquid.Children.Add(LiquidLayer("GungunLiquidSheenBrush"));
        _liquid.Children.Add(LiquidLayer("GungunShellHeaderScrimBrush"));
        _liquid.Children.Add(new Border
        {
            BorderBrush = ThemeBrushes.Of("GungunLiquidRimBrush", Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(PillRadius),
        });

        _frame = new Grid { Width = PillWidth, Height = PillHeight };
        _frame.Children.Add(fill);
        _frame.Children.Add(_liquid);

        var root = new Grid { Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent) };
        root.Children.Add(_frame);
        _window.Content = root;

        // A backdrop is still attached, and it still paints nothing. That is what puts this window on
        // DWM's per-pixel-alpha path. Acrylic is deliberately not used: it would frost the pill a
        // shade darker than the tray it stands in for, because the shell does not sit on acrylic
        // either.
        try
        {
            _window.SystemBackdrop = new TransparentBackdrop();
        }
        catch (Exception ex)
        {
            AppLogger.Log("The level window could not take the transparent backdrop; it will sit on black", ex);
        }

        // The backdrop controller rewrites GWL_EXSTYLE when it connects, so the alpha path is
        // re-established after it.
        WindowTransparency.Apply(_hwnd);

        ConfigureChrome();
        ApplyDwmPolish();

        _pill = new HardwareHudPill(_frame, dispatcher);
        _pill.Hidden += (_, _) => Hide();

        root.Loaded += (_, _) => WindowTransparency.ApplyToChildren(_hwnd);
    }

    /// <summary>
    /// Wears the shell's appearance. The tint arrives by itself through the shared brush, and the
    /// finish is the one the shell is already wearing - this window has no settings of its own.
    /// </summary>
    private void RefreshMaterial() =>
        _liquid.Visibility = AppearanceService.LiquidActive ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>One of the liquid layers. The group decides whether any of them is drawn.</summary>
    private static Border LiquidLayer(string brushKey) => new()
    {
        Background = ThemeBrushes.Of(brushKey, Microsoft.UI.Colors.Transparent),
        CornerRadius = new CornerRadius(PillRadius),
    };

    /// <summary>Draws one reading at the top centre of the display under the cursor.</summary>
    internal void Show(HardwareKind kind, double value)
    {
        if (_disposed)
        {
            return;
        }

        var (work, scale) = PlacementAtCursor();
        var width = (int)Math.Round(PillWidth * scale);
        var height = (int)Math.Round(PillHeight * scale);

        _window.AppWindow.MoveAndResize(new RectInt32(work.X + ((work.Width - width) / 2), work.Y, width, height));
        RefreshMaterial();
        _pill.Show(kind, value);

        if (_visible)
        {
            return;
        }

        _visible = true;
        ShowWithoutActivation();

        // The frame is built when the window is first shown, so the dialog frame, the DWM border and
        // the ex-style all have to be set again afterwards or a light hairline is drawn around the
        // pill.
        WindowStyle.RemoveDialogFrame(_hwnd);
        WindowTransparency.Apply(_hwnd);
        ApplyDwmPolish();
    }

    internal void Hide()
    {
        if (!_visible)
        {
            return;
        }

        _visible = false;
        _pill.Hide();
        _window.AppWindow.Hide();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Hide();
        _window.Close();
    }

    private void ShowWithoutActivation()
    {
        try
        {
            _window.AppWindow.Show(activateWindow: false);
        }
        catch (Exception ex)
        {
            AppLogger.Log("The level window fell back to the plain show", ex);
            NativeMethods.ShowWindow(_hwnd, NativeMethods.SW_SHOWNOACTIVATE);
        }

        // Topmost has to be asserted after the show: the presenter only applies it on activation,
        // and this window is never activated on purpose.
        NativeMethods.SetWindowPos(
            _hwnd,
            NativeMethods.HWND_TOPMOST,
            0,
            0,
            0,
            0,
            NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
    }

    private void ConfigureChrome()
    {
        // No frame, no taskbar button, no focus: it is a reading, not a window.
        WindowStyle.SetExStyle(_hwnd, NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TOOLWINDOW, enable: true);

        // SetBorderAndTitleBar leaves WS_DLGFRAME set, and that bit is drawn as a light double border
        // that survives both the presenter change and DWMWA_BORDER_COLOR.
        WindowStyle.RemoveDialogFrame(_hwnd);

        if (_window.AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.SetBorderAndTitleBar(hasBorder: false, hasTitleBar: false);
            presenter.IsResizable = false;
            presenter.IsMaximizable = false;
            presenter.IsMinimizable = false;
            presenter.IsAlwaysOnTop = true;
        }

        _window.AppWindow.IsShownInSwitchers = false;
    }

    /// <summary>
    /// DWM's own frame: no system border, the same 8 DIP rounding the shell asks for, and dark mode so
    /// the shadow and the rounding are drawn for a dark surface.
    /// </summary>
    private void ApplyDwmPolish()
    {
        var round = NativeMethods.DWMWCP_ROUND;
        NativeMethods.DwmSetWindowAttribute(_hwnd, NativeMethods.DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int));

        var border = NativeMethods.DWMWA_COLOR_NONE;
        NativeMethods.DwmSetWindowAttribute(_hwnd, NativeMethods.DWMWA_BORDER_COLOR, ref border, sizeof(int));

        var dark = 1;
        NativeMethods.DwmSetWindowAttribute(_hwnd, NativeMethods.DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
    }

    /// <summary>The work area of the display the cursor is on, and that display's DPI scale.</summary>
    private static (RectInt32 Work, double Scale) PlacementAtCursor()
    {
        var scale = 1.0;

        if (!NativeMethods.GetCursorPos(out var cursor))
        {
            return (new RectInt32(0, 0, 1920, 1080), scale);
        }

        var monitor = NativeMethods.MonitorFromPoint(cursor, NativeMethods.MONITOR_DEFAULTTONEAREST);
        if (monitor != IntPtr.Zero
            && NativeMethods.GetDpiForMonitor(monitor, NativeMethods.MDT_EFFECTIVE_DPI, out var dpiX, out _) == 0
            && dpiX > 0)
        {
            scale = dpiX / 96d;
        }

        try
        {
            var area = DisplayArea.GetFromPoint(new PointInt32(cursor.X, cursor.Y), DisplayAreaFallback.Primary);
            return (area.WorkArea, scale);
        }
        catch (Exception ex)
        {
            AppLogger.Log("The display for the level window could not be resolved", ex);
            return (new RectInt32(cursor.X - 640, 0, 1280, 720), scale);
        }
    }
}
