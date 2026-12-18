using System;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Gungun.Interop;
using Gungun.Localization;
using Gungun.Services;
using Gungun.Services.Updates;
using Windows.Graphics;
using Windows.System;
using WinRT.Interop;

namespace Gungun;

/// <summary>
/// The short "What's new" note shown once after Gungun has been updated to a newer build. It
/// says which version the profile came from and links to the release notes for the running build.
/// </summary>
public sealed partial class WhatsNewWindow : Window
{
    private readonly string _previousVersion;
    private readonly string _currentVersion;

    public WhatsNewWindow(string previousVersion, string currentVersion)
    {
        InitializeComponent();
        _previousVersion = previousVersion;
        _currentVersion = currentVersion;

        // The note follows the app theme and typeface like the onboarding and settings windows.
        AppearanceService.Register(Root);
        Root.Loaded += (_, _) => PaintChrome();
        Root.ActualThemeChanged += (_, _) => PaintChrome();
        PaintChrome();

        Title = Loc.T("updatespage.whats-new", "What's new");
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(TitleBarArea);
        SizeAndCentre();

        LocalizationService.Instance.RegisterRoot(Root);

        HeadingText.Text = Loc.T(
            "whatsnew.heading",
            "What's new in Gungun v{version}",
            new { version = currentVersion });
        BodyText.Text = Loc.T(
            "whatsnew.body",
            "Gungun was updated from v{previous} to v{version}. Open the release notes to see what changed.",
            new { previous = previousVersion, version = currentVersion });
    }

    private void PaintChrome() => Root.Background = ThemeBrushes.Themed(Root, "SettingsWindowBrush");

    /// <summary>460 x 320 DIP, scaled by this window's DPI, capped to the work area and centred on it.</summary>
    private void SizeAndCentre()
    {
        var scale = NativeMethods.GetDpiForWindow(WindowNative.GetWindowHandle(this)) / 96.0;
        var workArea = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;

        var width = Math.Min((int)(460 * scale), (int)(workArea.Width * 0.92));
        var height = Math.Min((int)(320 * scale), (int)(workArea.Height * 0.92));
        var x = workArea.X + (workArea.Width - width) / 2;
        var y = workArea.Y + (workArea.Height - height) / 2;

        AppWindow.MoveAndResize(new RectInt32(x, y, width, height));
    }

    private async void OnReleaseNotesClick(object sender, RoutedEventArgs e)
    {
        try
        {
            await Launcher.LaunchUriAsync(new Uri(UpdateNotice.ReleaseNotesUrl(_currentVersion)));
        }
        catch (Exception ex)
        {
            AppLogger.Log("The release notes page could not be opened", ex);
        }

        Close();
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
