using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Gungun.Interop;
using Gungun.Localization;
using Gungun.Onboarding;
using Gungun.Services;
using Gungun.Settings;
using Windows.Graphics;
using WinRT.Interop;
using WinColor = global::Windows.UI.Color;

namespace Gungun;

/// <summary>
/// The first-run onboarding tour: a small centred window that walks a new profile through the
/// workspace one step at a time. Closing it - by Skip, by the X, or by finishing the last step -
/// marks the tour done through <see cref="MainWindow"/>.
/// </summary>
public sealed partial class OnboardingWindow : Window
{
    private static readonly ThemePalette Paper =
        ThemeCatalog.Find(ThemeIds.Paper) ?? ThemeCatalog.All[0];

    private readonly OnboardingTour _tour = new();

    public OnboardingWindow()
    {
        InitializeComponent();

        // The tour follows the app theme and typeface like the settings window does.
        AppearanceService.Register(Root);
        Root.Loaded += (_, _) => PaintChrome();
        Root.ActualThemeChanged += (_, _) => PaintChrome();
        PaintChrome();

        Title = Loc.T("onboarding.window-title", "Welcome to Gungun");
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(TitleBarArea);
        SizeAndCentre();

        Localization.LocalizationService.Instance.RegisterRoot(Root);
        ShowStep();
    }

    private void PaintChrome() => Root.Background = ThemeBrushes.Themed(Root, "SettingsWindowBrush");

    /// <summary>560 x 500 DIP, scaled by this window's DPI, capped to the work area and centred on it.</summary>
    private void SizeAndCentre()
    {
        var scale = NativeMethods.GetDpiForWindow(WindowNative.GetWindowHandle(this)) / 96.0;
        var workArea = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;

        var width = Math.Min((int)(560 * scale), (int)(workArea.Width * 0.92));
        var height = Math.Min((int)(500 * scale), (int)(workArea.Height * 0.92));
        var x = workArea.X + (workArea.Width - width) / 2;
        var y = workArea.Y + (workArea.Height - height) / 2;

        AppWindow.MoveAndResize(new RectInt32(x, y, width, height));
    }

    private void ShowStep()
    {
        var step = _tour.Current;

        ProgressText.Text = Loc.T(
            "onboarding.progress",
            "Step {current} of {total}",
            new { current = _tour.Number, total = _tour.Count });
        StepTitle.Text = Loc.T(step.TitleKey, step.Title);
        StepBody.Text = Loc.T(step.BodyKey, step.Body);
        StepGlyph.Glyph = step.Glyph;

        // The tile wears the Paper palette's card colour for the feature being introduced, with
        // the palette's own ink on the glyph, so the contrast is the one the cards already pass.
        var card = Paper.Cards[step.Lane % Paper.Cards.Length];
        var ink = Paper.Ink;
        StepIconTile.Background = new SolidColorBrush(WinColor.FromArgb(card.A, card.R, card.G, card.B));
        StepGlyph.Foreground = new SolidColorBrush(WinColor.FromArgb(ink.A, ink.R, ink.G, ink.B));

        BackButton.IsEnabled = _tour.CanGoBack;
        NextButton.Content = _tour.IsLast
            ? Loc.T("onboarding.start", "Start using Gungun")
            : Loc.T("onboarding.next", "Next");

        BuildDots();
    }

    private void BuildDots()
    {
        Dots.Children.Clear();
        var active = ThemeBrushes.Themed(Root, "SettingsAccentBrush");
        var idle = ThemeBrushes.Themed(Root, "SettingsTextTertiaryBrush");

        for (var index = 0; index < _tour.Count; index++)
        {
            Dots.Children.Add(new Border
            {
                Width = index == _tour.Index ? 18 : 7,
                Height = 7,
                VerticalAlignment = VerticalAlignment.Center,
                CornerRadius = new CornerRadius(4),
                Background = index == _tour.Index ? active : idle,
            });
        }
    }

    private void OnBackClick(object sender, RoutedEventArgs e)
    {
        if (_tour.Back())
        {
            ShowStep();
        }
    }

    private void OnNextClick(object sender, RoutedEventArgs e)
    {
        if (_tour.IsLast)
        {
            Close();
            return;
        }

        if (_tour.Next())
        {
            ShowStep();
        }
    }

    private void OnSkipClick(object sender, RoutedEventArgs e) => Close();
}
