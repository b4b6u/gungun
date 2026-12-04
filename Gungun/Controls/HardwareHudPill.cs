using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Gungun.Services;
using Gungun.Services.Hardware;
using WinColor = global::Windows.UI.Color;

namespace Gungun.Controls;

/// <summary>
/// The level pill an edge slide draws: icon, a thin bar and the percentage, on the notch's own
/// fill. It fades out on its own after a moment of quiet and never takes a click.
/// </summary>
/// <remarks>
/// The host is the Border the shell already positions where the folded pill sits, so the notch looks
/// like it swaps its contents rather than growing a second surface. Brightness and volume differ only
/// in the glyph: the bar and the number are the same reading either way.
///
/// The host paints nothing, so the folded pill's own contents are stood down while a reading is up:
/// left in place, the logo, the wordmark and the timer sit behind the bar and read through it.
/// </remarks>
internal sealed class HardwareHudPill
{
    private static readonly TimeSpan Hold = TimeSpan.FromSeconds(1.2);
    private static readonly TimeSpan FadeDuration = TimeSpan.FromMilliseconds(260);

    /// <summary>Brightness and volume, the two glyphs the notch already uses elsewhere.</summary>
    private const string SunGlyph = "\uE706";

    private const string SpeakerGlyph = "\uE767";

    private readonly Panel _host;
    private readonly UIElement? _occludee;
    private bool _occluded;
    private readonly FontIcon _icon;
    private readonly TextBlock _percent;
    private readonly ColumnDefinition _filled;
    private readonly ColumnDefinition _empty;
    private readonly DispatcherQueueTimer _holdTimer;
    private Storyboard? _fade;

    /// <summary>Raised once the pill has finished fading, so a host window can fold itself away.</summary>
    internal event EventHandler? Hidden;

    /// <param name="occludee">What the pill covers, hidden while a reading is drawn over it.</param>
    internal HardwareHudPill(Panel host, DispatcherQueue dispatcher, UIElement? occludee = null)
    {
        _host = host;
        _occludee = occludee;

        var ink = ThemeBrushes.Of("GungunShellTextBrush", Microsoft.UI.Colors.White);
        var track = new SolidColorBrush(WinColor.FromArgb(0x3D, 0xFF, 0xFF, 0xFF));

        _icon = new FontIcon
        {
            FontSize = 13,
            Foreground = ink,
            VerticalAlignment = VerticalAlignment.Center,
        };

        _percent = new TextBlock
        {
            MinWidth = 34,
            VerticalAlignment = VerticalAlignment.Center,
            FontFamily = new FontFamily("Segoe UI Variable Text"),
            FontSize = 11.5,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground = ink,
            Text = "0%",
            TextAlignment = TextAlignment.Right,
        };

        _filled = new ColumnDefinition { Width = new GridLength(0, GridUnitType.Star) };
        _empty = new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) };

        var fill = new Border
        {
            Background = ink,
            CornerRadius = new CornerRadius(2),
        };
        Grid.SetColumn(fill, 0);

        var bar = new Grid { Height = 4, VerticalAlignment = VerticalAlignment.Center };
        bar.ColumnDefinitions.Add(_filled);
        bar.ColumnDefinitions.Add(_empty);
        bar.Children.Add(fill);

        var trackBorder = new Border
        {
            Height = 4,
            VerticalAlignment = VerticalAlignment.Center,
            Background = track,
            CornerRadius = new CornerRadius(2),
            Child = bar,
        };

        var row = new Grid
        {
            Padding = new Thickness(12, 0, 12, 0),
            ColumnSpacing = 8,
        };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        row.Children.Add(_icon);
        Grid.SetColumn(trackBorder, 1);
        row.Children.Add(trackBorder);
        Grid.SetColumn(_percent, 2);
        row.Children.Add(_percent);

        host.Children.Add(row);
        host.IsHitTestVisible = false;
        host.Visibility = Visibility.Collapsed;

        _holdTimer = dispatcher.CreateTimer();
        _holdTimer.Interval = Hold;
        _holdTimer.IsRepeating = false;
        _holdTimer.Tick += (_, _) => FadeOut();
    }

    /// <summary>Draws one reading and restarts the countdown that fades it out.</summary>
    internal void Show(HardwareKind kind, double value)
    {
        var level = Math.Clamp(value, 0, 1);
        var percent = (int)Math.Round(level * 100, MidpointRounding.AwayFromZero);

        _icon.Glyph = kind == HardwareKind.Brightness ? SunGlyph : SpeakerGlyph;
        _percent.Text = $"{percent}%";

        // The bar is two star columns rather than a fixed width, so it tracks the pill's own size.
        _filled.Width = new GridLength(level, GridUnitType.Star);
        _empty.Width = new GridLength(1 - level, GridUnitType.Star);

        AutomationProperties.SetName(
            _host,
            kind == HardwareKind.Brightness ? $"Brightness {percent} percent" : $"Volume {percent} percent");

        _fade?.Stop();
        _fade = null;

        _host.Opacity = 1;
        _host.Visibility = Visibility.Visible;
        SetOccluded(true);

        _holdTimer.Stop();
        _holdTimer.Start();
    }

    /// <summary>Folds the pill away immediately - the window is closing or the notch is opening.</summary>
    internal void Hide()
    {
        _holdTimer.Stop();
        _fade?.Stop();
        _fade = null;
        _host.Opacity = 1;
        _host.Visibility = Visibility.Collapsed;
        SetOccluded(false);
    }

    /// <summary>Stands the covered contents down for as long as the reading is drawn over them.</summary>
    private void SetOccluded(bool occluded)
    {
        if (_occludee is null || _occluded == occluded)
        {
            return;
        }

        _occluded = occluded;
        _occludee.Visibility = occluded ? Visibility.Collapsed : Visibility.Visible;
    }

    private void FadeOut()
    {
        _holdTimer.Stop();

        var fade = new DoubleAnimation
        {
            To = 0,
            Duration = FadeDuration,
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        };

        Storyboard.SetTarget(fade, _host);
        Storyboard.SetTargetProperty(fade, "Opacity");

        var storyboard = new Storyboard();
        storyboard.Children.Add(fade);
        storyboard.Completed += (_, _) =>
        {
            if (!ReferenceEquals(_fade, storyboard))
            {
                return;
            }

            _fade = null;
            _host.Visibility = Visibility.Collapsed;
            _host.Opacity = 1;
            SetOccluded(false);
            Hidden?.Invoke(this, EventArgs.Empty);
        };

        _fade = storyboard;
        storyboard.Begin();
    }
}
