using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Media.Imaging;
using Gungun.Interop;
using Gungun.Localization;
using Windows.Graphics;
using WinRT.Interop;

namespace Gungun;

/// <summary>
/// The brief peek that says a clip landed: thumbnail, a headline, and the shape of what was copied.
/// It is its own small window rather than an in-overlay strip because the overlay is usually collapsed
/// when something is copied - a toast is worthless if showing it means expanding the notch.
///
/// It never takes focus (WS_EX_NOACTIVATE), never appears in Alt-Tab, and removes itself after a few
/// seconds. Hovering holds it open; clicking opens the board.
/// </summary>
public sealed partial class ClipToastWindow : Window
{
    private const double ToastWidth = 348;
    private const double ToastHeight = 96;

    /// <summary>How long it stays before it fades. Long enough to read, short enough to ignore.</summary>
    private static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(3.6);

    private readonly Action _openClips;
    private readonly DispatcherQueueTimer _timer;
    private readonly IntPtr _hwnd;

    private bool _hiding;

    /// <summary>Bumped on every show, so a fade-out started before a new clip cannot hide it.</summary>
    private int _generation;

    internal ClipToastWindow(Action openClips)
    {
        InitializeComponent();

        _openClips = openClips;
        _hwnd = WindowNative.GetWindowHandle(this);

        Title = Loc.T("window.clip-title", "Gungun clip");
        ConfigureChrome();
        Position();

        _timer = DispatcherQueue.CreateTimer();
        _timer.Interval = Lifetime;
        _timer.IsRepeating = false;
        _timer.Tick += (_, _) => Hide();

        Root.PointerEntered += (_, _) => _timer.Stop();
        Root.PointerExited += (_, _) =>
        {
            if (!_hiding)
            {
                _timer.Stop();
                _timer.Start();
            }
        };

        Root.Tapped += (_, _) =>
        {
            Hide();
            _openClips();
        };
    }

    /// <summary>
    /// Shows the toast for one clip. <paramref name="imagePath"/> is the thumbnail on disk; text and
    /// link clips pass null and get the glyph instead.
    /// </summary>
    internal void Show(string headline, string detail, string? imagePath)
    {
        Headline.Text = headline;
        Detail.Text = detail;

        if (imagePath is not null && File.Exists(imagePath))
        {
            Thumb.Source = new BitmapImage(new Uri(imagePath));
            Thumb.Visibility = Visibility.Visible;
            Glyph.Visibility = Visibility.Collapsed;
        }
        else
        {
            Thumb.Source = null;
            Thumb.Visibility = Visibility.Collapsed;
            Glyph.Visibility = Visibility.Visible;
        }

        Position();

        _hiding = false;
        _generation++;
        AppWindow.Show();
        Fade(to: 1, milliseconds: 140);

        _timer.Stop();
        _timer.Start();
    }

    internal void Hide()
    {
        if (_hiding)
        {
            return;
        }

        _hiding = true;
        _timer.Stop();

        var generation = _generation;
        Fade(to: 0, milliseconds: 180, onDone: () =>
        {
            // A clip that arrived mid-fade has already bumped the generation; it owns the window now.
            if (generation != _generation)
            {
                return;
            }

            AppWindow.Hide();
            _hiding = false;
        });
    }

    private void ConfigureChrome()
    {
        // No frame, no taskbar button, no focus: a floating card, not a window.
        WindowStyle.SetExStyle(_hwnd, NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TOOLWINDOW, enable: true);

        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.SetBorderAndTitleBar(hasBorder: false, hasTitleBar: false);
            presenter.IsResizable = false;
            presenter.IsMaximizable = false;
            presenter.IsMinimizable = false;
        }

        AppWindow.IsShownInSwitchers = false;
    }

    /// <summary>Top-centre, just under the notch, on whichever display the cursor is on.</summary>
    private void Position()
    {
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        var scale = DpiScale();

        var width = (int)Math.Round(ToastWidth * scale);
        var height = (int)Math.Round(ToastHeight * scale);

        AppWindow.Resize(new SizeInt32(width, height));
        AppWindow.Move(new PointInt32(
            area.X + ((area.Width - width) / 2),
            area.Y + (int)Math.Round(52 * scale)));
    }

    private double DpiScale()
    {
        var dpi = NativeMethods.GetDpiForWindow(_hwnd);
        return dpi <= 0 ? 1.0 : dpi / 96.0;
    }

    private void Fade(double to, int milliseconds, Action? onDone = null)
    {
        var animation = new DoubleAnimation
        {
            To = to,
            Duration = new Duration(TimeSpan.FromMilliseconds(milliseconds)),
            EnableDependentAnimation = true,
        };

        Storyboard.SetTarget(animation, Root);
        Storyboard.SetTargetProperty(animation, "Opacity");

        var story = new Storyboard();
        story.Children.Add(animation);
        if (onDone is not null)
        {
            story.Completed += (_, _) => onDone();
        }

        story.Begin();
    }
}
