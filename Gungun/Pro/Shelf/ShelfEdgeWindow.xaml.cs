using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Gungun.Interop;
using Gungun.Services;
using Windows.Graphics;
using Windows.UI;
using WinRT.Interop;
using Gungun.Localization;

namespace Gungun.Pro.Shelf;

/// <summary>
/// The strip that appears while something is being dragged over the top edge of the screen. It
/// exists only for the duration of a drag: a drop target has to be a real window, and a window that
/// is always there would eat every click aimed at the top of whatever is behind it.
///
/// The window spans the work area so a drop is caught anywhere along the top edge, but only the
/// shelf's own footprint is painted - the same width and height as the expiry tray, hanging from
/// the bezel with the same corners and fill - so the rest of the screen is never covered.
///
/// The drop itself is handled by an OLE drop target registered on the window handle rather than by
/// the XAML AllowDrop route, because the XAML route only accepts sources that offer shell item
/// lists - see <see cref="NativeDrop"/>.
/// </summary>
public sealed partial class ShelfEdgeWindow : Window, NativeDrop.IDropTarget
{
    /// <summary>The painted bar's height; the expiry tray it is styled after is 92 tall.</summary>
    private const double StripHeight = 92;

    /// <summary>The hairline along the bottom while nothing is over the strip.</summary>
    private static readonly Color RestingBorder = Color.FromArgb(0x29, 0xFF, 0xFF, 0xFF);

    /// <summary>The hairline while a drag is hovering: the palette's action colour, not a fixed green.</summary>
    private static readonly Color ArmedBorder = Color.FromArgb(0xFF, 0xB9, 0xE3, 0xC5);

    private readonly IntPtr _hwnd;
    private readonly HashSet<IntPtr> _targets = new();
    private bool _visible;

    internal ShelfEdgeWindow()
    {
        // Before the XAML island exists, exactly as the shell does it: the redirection bitmap is
        // allocated when the tree is first laid out, and a flag set after that leaves it in place.
        _hwnd = WindowNative.GetWindowHandle(this);
        WindowTransparency.Hide(_hwnd);
        WindowTransparency.Apply(_hwnd);

        InitializeComponent();

        Title = Loc.T("window.shelf-title", "Gungun shelf");
        ConfigureChrome();

        // A backdrop is still attached, and it still paints nothing. That is what puts the window on
        // DWM's per-pixel-alpha path: without it the whole work-area-wide rectangle renders black and
        // the strip would be a band across the top of the screen rather than one capsule. Acrylic is
        // deliberately not used - it covers the window rectangle, which is the band this avoids.
        try
        {
            SystemBackdrop = new TransparentBackdrop();
        }
        catch (Exception ex)
        {
            AppLogger.Log("The shelf strip could not take the transparent backdrop; it will sit on black", ex);
        }

        // The backdrop controller rewrites GWL_EXSTYLE when it connects, so the alpha path is
        // re-established after it.
        WindowTransparency.Apply(_hwnd);

        Root.Loaded += (_, _) => WindowTransparency.ApplyToChildren(_hwnd);
    }

    /// <summary>The paths that were let go over the strip, already filtered to things that exist.</summary>
    internal event EventHandler<IReadOnlyList<string>>? Dropped;

    /// <summary>
    /// True between a drag arriving over the strip and it leaving: while it is true a drop may still
    /// be in flight, so the shell must not hide the window out from under it.
    /// </summary>
    internal bool IsDragOver { get; private set; }

    /// <summary>
    /// Covers the top of the work area, whichever display the drag is happening on. The window is
    /// full width; the bar inside it is centred by the markup.
    /// </summary>
    internal void ShowOn(RectInt32 workArea, double scale)
    {
        var height = (int)Math.Round(StripHeight * scale);
        AppWindow.MoveAndResize(new RectInt32(workArea.X, workArea.Y, workArea.Width, height));

        ClaimDropTargets();
        RestingLook();
        ApplyMaterial();

        if (_visible)
        {
            return;
        }

        _visible = true;
        AppWindow.Show();
        Fade(to: 1);
    }

    internal void Hide()
    {
        if (!_visible)
        {
            return;
        }

        _visible = false;
        IsDragOver = false;
        RestingLook();
        AppWindow.Hide();
    }

    /// <summary>
    /// Registers this window as an OLE drop target, on every window a drag could hit-test: the frame
    /// plus the child site bridge that hosts the XAML content. WinUI keeps its own target on that
    /// child - the one that refuses a source offering only CF_HDROP - so it is replaced. Nothing in
    /// this window accepts XAML drops, which is what makes that a fair trade.
    /// </summary>
    private void ClaimDropTargets()
    {
        if (_hwnd == IntPtr.Zero)
        {
            return;
        }

        try
        {
            // The drop target contract wants an OLE-initialised thread; WinUI normally leaves that
            // to the shell, so ask explicitly. A second request answers S_FALSE and does no harm.
            NativeDrop.OleInitialize(IntPtr.Zero);

            Claim(_hwnd, "frame");

            foreach (var (child, name) in NativeDrop.Children(_hwnd))
            {
                Claim(child, name);
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            AppLogger.Log("The shelf strip could not reach the drag-and-drop API", ex);
        }
    }

    private void Claim(IntPtr hwnd, string label)
    {
        if (!_targets.Add(hwnd))
        {
            return;
        }

        if (NativeDrop.Own(hwnd, this))
        {
            return;
        }

        _targets.Remove(hwnd);
        AppLogger.Log($"The shelf strip could not take the drop target of {label}.");
    }

    int NativeDrop.IDropTarget.DragEnter(object dataObject, uint keys, NativeDrop.PointL point, ref uint effect)
    {
        if (!NativeDrop.HasFiles(dataObject))
        {
            effect = NativeDrop.None;
            return 0;
        }

        IsDragOver = true;
        ArmedLook();
        effect = NativeDrop.Copy;
        return 0;
    }

    int NativeDrop.IDropTarget.DragOver(uint keys, NativeDrop.PointL point, ref uint effect)
    {
        effect = IsDragOver ? NativeDrop.Copy : NativeDrop.None;
        return 0;
    }

    int NativeDrop.IDropTarget.DragLeave()
    {
        IsDragOver = false;
        RestingLook();
        Hide();
        return 0;
    }

    int NativeDrop.IDropTarget.Drop(object dataObject, uint keys, NativeDrop.PointL point, ref uint effect)
    {
        var paths = NativeDrop.ReadFiles(dataObject);

        IsDragOver = false;
        RestingLook();
        Hide();

        if (paths.Count == 0)
        {
            effect = NativeDrop.None;
            return 0;
        }

        effect = NativeDrop.Copy;
        Dropped?.Invoke(this, paths);
        return 0;
    }

    /// <summary>The hint while nothing is over the strip.</summary>
    private void RestingLook()
    {
        Strip.BorderBrush = ThemeBrushes.Of("GungunShellBorderBrush", RestingBorder);
        Loc.Set(Hint, TextBlock.TextProperty, "shelf.let-go");
        Loc.Set(Detail, TextBlock.TextProperty, "shelf.detail-resting");
    }

    /// <summary>The hint while a file drag is hovering: the strip has to look like it will take it.</summary>
    private void ArmedLook()
    {
        Strip.BorderBrush = ThemeBrushes.Of("GungunDeepGreenBrush", ArmedBorder);
        Loc.Set(Hint, TextBlock.TextProperty, "shelf.drop-to-shelve");
        Loc.Set(Detail, TextBlock.TextProperty, "shelf.detail-armed");
    }

    /// <summary>
    /// The liquid layers of the strip. The fill is the shell tint brush itself, so the accent, the
    /// clarity and the alpha are already whatever the notch is wearing - this only decides whether the
    /// rim, the sheen and the header wash that go with that finish are drawn over it.
    /// </summary>
    private void ApplyMaterial() =>
        StripLiquid.Visibility = AppearanceService.LiquidActive ? Visibility.Visible : Visibility.Collapsed;

    private void ConfigureChrome()
    {
        // No frame, no taskbar button, no focus: it is a landing pad, not a window.
        WindowStyle.SetExStyle(_hwnd, NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TOOLWINDOW, enable: true);

        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.SetBorderAndTitleBar(hasBorder: false, hasTitleBar: false);
            presenter.IsResizable = false;
            presenter.IsMaximizable = false;
            presenter.IsMinimizable = false;

            // It has to out-rank whatever the drag came from, or the drop lands on the window
            // underneath and the strip is just a decoration.
            presenter.IsAlwaysOnTop = true;
        }

        AppWindow.IsShownInSwitchers = false;
    }

    private void Fade(double to)
    {
        var animation = new DoubleAnimation
        {
            To = to,
            Duration = new Duration(TimeSpan.FromMilliseconds(120)),
            EnableDependentAnimation = true,
        };

        Storyboard.SetTarget(animation, Root);
        Storyboard.SetTargetProperty(animation, "Opacity");

        var story = new Storyboard();
        story.Children.Add(animation);
        story.Begin();
    }
}
