using System.ComponentModel;
using System.Diagnostics;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Gungun.Interop;
using Gungun.Localization;
using Gungun.Services;
using Gungun.Settings;
using Gungun.Services.Calendar;
using Gungun.Services.Updates;
using Gungun.ViewModels;
using Windows.Graphics;
using Windows.UI;
using WinRT.Interop;

namespace Gungun;

/// <summary>
/// The settings window: the calendar link, what is on disk and in the microphone, permissions and
/// updates, the look, and the reset. It shares the workspace view model with the overlay, so a
/// calendar linked here shows up on the Events card without a restart, and a theme chosen here
/// repaints the notch behind it.
/// </summary>
public sealed partial class SettingsWindow : Window
{
    private const string SourceUrl = "https://github.com/b4b6u/Gungun";
    private const string ReleasesUrl = "https://github.com/b4b6u/Gungun/releases";
    private const string SupportUrl = "https://ko-fi.com/b4b6u";

    private readonly Func<Task<string>> _readMicrophone;
    private readonly Dictionary<string, RadioButton> _themeChoices = new();
    private bool _syncingTheme;
    private bool _syncingLook;

    private readonly UpdateService _updates = UpdateService.Shared;
    private bool _syncingUpdateMode;
    private bool _downloadingUpdate;

    public SettingsWindow(WorkspaceViewModel viewModel, Func<Task<string>> readMicrophone)
    {
        InitializeComponent();
        LocalizationService.Instance.RegisterRoot((FrameworkElement)Content);

        ViewModel = viewModel;
        _readMicrophone = readMicrophone;

        Title = Loc.T("window.settings-title", "Gungun settings");
        SizeToContent();

        BuildThemeChoices();
        BuildCategoriesPanel();
        SyncLookControls();
        SyncUpdateControls();
        _updates.Changed += OnUpdateStateChanged;
        ViewModel.PropertyChanged += OnViewModelPropertyChanged;
        Closed += OnClosed;

        _ = RefreshMicrophoneAsync();
    }

    public WorkspaceViewModel ViewModel { get; }

    /// <summary>
    /// 760 x 720 DIP is comfortable at 100% and unusable at 200%, so the size is scaled by the
    /// window's own DPI and capped against the work area of the display it opens on.
    /// </summary>
    private void SizeToContent()
    {
        var scale = NativeMethods.GetDpiForWindow(WindowNative.GetWindowHandle(this)) / 96.0;
        var workArea = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;

        var width = Math.Min((int)(760 * scale), (int)(workArea.Width * 0.9));
        var height = Math.Min((int)(720 * scale), (int)(workArea.Height * 0.9));

        AppWindow.Resize(new SizeInt32(width, height));
    }

    public string VersionLabel
    {
        get
        {
            var version = typeof(App).Assembly.GetName().Version;
            return version is null ? "1.0" : $"v{version.Major}.{version.Minor}.{version.Build}";
        }
    }

    /// <summary>
    /// One radio per theme, each with its four card colours as swatches so the choice can be made
    /// without applying it first.
    /// </summary>
    private void BuildThemeChoices()
    {
        _syncingTheme = true;

        foreach (var theme in AppTheme.Options)
        {
            var swatches = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 3 };
            foreach (var color in new[] { theme.Mint, theme.Lilac, theme.Butter, theme.Sky })
            {
                // The swatch carries the palette's own ink as a rim: near-black on the light
                // palettes, near-white on Graphite and Midnight, so a dark card colour never
                // disappears into a dark settings card.
                swatches.Children.Add(new Ellipse
                {
                    Width = 12,
                    Height = 12,
                    Fill = new SolidColorBrush(color),
                    Stroke = (Brush)Application.Current.Resources["GungunInkBrush"],
                    StrokeThickness = 1,
                });
            }

            var label = new TextBlock
            {
                Text = theme.Name,
                FontSize = 12,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                Foreground = (Brush)Application.Current.Resources["GungunInkBrush"],
            };

            var hint = new TextBlock
            {
                Text = theme.Hint,
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Foreground = (Brush)Application.Current.Resources["GungunInkMutedBrush"],
            };

            var text = new StackPanel { Spacing = 1 };
            text.Children.Add(label);
            text.Children.Add(hint);

            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 9 };
            row.Children.Add(swatches);
            row.Children.Add(text);

            var choice = new RadioButton
            {
                GroupName = "GungunTheme",
                Content = row,
                Tag = theme.Id,
                IsChecked = string.Equals(theme.Id, ViewModel.Theme, StringComparison.OrdinalIgnoreCase),
                Padding = new Thickness(9, 6, 9, 6),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Background = new SolidColorBrush(Color.FromArgb(0x59, 0xFF, 0xFF, 0xFF)),
                CornerRadius = new CornerRadius(10),
            };

            choice.Checked += OnThemeChecked;
            _themeChoices[theme.Id] = choice;
            ThemeChoices.Children.Add(choice);
        }

        _syncingTheme = false;
    }

    /// <summary>
    /// Categories sit beside the palettes because they are the same kind of thing: a way to make the
    /// board read at a glance, with no limit on how many.
    /// </summary>
    private void BuildCategoriesPanel()
    {
        CategoriesPanel.Children.Clear();

        var muted = (Brush)Application.Current.Resources["GungunInkMutedBrush"];
        var cardTitle = (Style)Application.Current.Resources["CardTitleTextStyle"];
        var ghost = (Style)Application.Current.Resources["GhostActionButtonStyle"];

        var heading = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7 };
        heading.Children.Add(new FontIcon
        {
            FontSize = 12,
            Glyph = ((char)0xE8EC).ToString(),
            Foreground = muted,
        });
        heading.Children.Add(new TextBlock { Text = Loc.T("settingswindow.categories", "Categories"), Style = cardTitle });
        CategoriesPanel.Children.Add(heading);

        CategoriesPanel.Children.Add(new TextBlock
        {
            Text = ViewModel.CategorySummary,
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            Foreground = muted,
        });

        foreach (var category in ViewModel.Categories)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            var box = new TextBox { Text = category.Name, FontSize = 12, Width = 176 };

            // Rename on blur without rebuilding the panel, so the field does not vanish under the
            // cursor mid-edit; only adding and removing rebuilds the list.
            box.LostFocus += async (_, _) =>
            {
                if (!string.Equals(box.Text, category.Name, StringComparison.Ordinal))
                {
                    await ViewModel.RenameCategoryAsync(category, box.Text);
                    box.Text = category.Name;
                    RefreshCategorySummary();
                }
            };

            var remove = new Button { Content = Loc.T("appearancepage.remove", "Remove"), Style = ghost };
            remove.Click += async (_, _) =>
            {
                await ViewModel.DeleteCategoryAsync(category);
                BuildCategoriesPanel();
            };

            row.Children.Add(box);
            row.Children.Add(remove);
            CategoriesPanel.Children.Add(row);
        }

        var addRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        var input = new TextBox { PlaceholderText = Loc.T("mainwindow.new-category", "New category"), FontSize = 12, Width = 176 };
        var add = new Button { Content = Loc.T("common.add", "Add"), Style = ghost };
        add.Click += async (_, _) =>
        {
            var created = await ViewModel.AddCategoryAsync(input.Text);
            if (created is not null)
            {
                BuildCategoriesPanel();
            }
        };
        addRow.Children.Add(input);
        addRow.Children.Add(add);
        CategoriesPanel.Children.Add(addRow);
    }

    private void RefreshCategorySummary()
    {
        if (CategoriesPanel.Children.Count > 1 && CategoriesPanel.Children[1] is TextBlock summary)
        {
            summary.Text = ViewModel.CategorySummary;
        }
    }

    private void OnThemeChecked(object sender, RoutedEventArgs e)
    {
        if (_syncingTheme || sender is not RadioButton { Tag: string id })
        {
            return;
        }

        ViewModel.Theme = id;
    }

    /// <summary>Pushes the saved look into the controls without echoing a settings write back.</summary>
    private void SyncLookControls()
    {
        _syncingLook = true;

        try
        {
            LiquidStyleChoice.IsChecked = ViewModel.CardStyle == CardStyles.Liquid;
            SolidStyleChoice.IsChecked = ViewModel.CardStyle == CardStyles.Solid;
            ClaritySlider.Value = ViewModel.GlassClarity;
            OutlinesToggle.IsOn = ViewModel.GlassOutlines;
            InteractiveToggle.IsOn = ViewModel.GlassInteractive;
            ClarityLabel.Text = ViewModel.GlassClarityLabel + " - " + ViewModel.GlassClarity + "%";

            // Both controls only mean something on glass; on opaque paper they are noise.
            var liquid = ViewModel.CardStyle == CardStyles.Liquid;
            ClaritySlider.IsEnabled = liquid;
            InteractiveToggle.IsEnabled = liquid;
        }
        finally
        {
            _syncingLook = false;
        }
    }

    private void OnCardStyleChecked(object sender, RoutedEventArgs e)
    {
        if (_syncingLook || sender is not RadioButton { Tag: string id })
        {
            return;
        }

        ViewModel.CardStyle = id;
    }

    private void OnClarityChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_syncingLook)
        {
            return;
        }

        ViewModel.GlassClarity = (int)Math.Round(e.NewValue);
        ClarityLabel.Text = ViewModel.GlassClarityLabel + " - " + ViewModel.GlassClarity + "%";
    }

    private void OnOutlinesToggled(object sender, RoutedEventArgs e)
    {
        if (!_syncingLook)
        {
            ViewModel.GlassOutlines = OutlinesToggle.IsOn;
        }
    }

    private void OnInteractiveToggled(object sender, RoutedEventArgs e)
    {
        if (!_syncingLook)
        {
            ViewModel.GlassInteractive = InteractiveToggle.IsOn;
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(WorkspaceViewModel.CardStyle)
            or nameof(WorkspaceViewModel.GlassClarity)
            or nameof(WorkspaceViewModel.GlassOutlines)
            or nameof(WorkspaceViewModel.GlassInteractive))
        {
            SyncLookControls();
            return;
        }

        if (e.PropertyName != nameof(WorkspaceViewModel.Theme))
        {
            return;
        }

        if (_themeChoices.TryGetValue(ViewModel.Theme, out var choice) && choice.IsChecked != true)
        {
            _syncingTheme = true;
            choice.IsChecked = true;
            _syncingTheme = false;
        }
    }

    private async Task RefreshMicrophoneAsync()
    {
        try
        {
            ViewModel.SetMicrophoneStatus(await _readMicrophone());
        }
        catch (Exception ex)
        {
            AppLogger.Log("Could not read the microphone state", ex);
            ViewModel.SetMicrophoneStatus("Unknown");
        }

        ViewModel.RefreshPrivacyLabels();
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    private void OnEscapeInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        Close();
    }

    private void OnClosed(object sender, WindowEventArgs args)
    {
        ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
        _updates.Changed -= OnUpdateStateChanged;
    }

    // ======================================================================================
    // Updates. Everything here draws into this window only: nothing is ever surfaced on the
    // notch, the tray or a dialog, and the service is never asked for a check on a timer of its
    // own - opening Settings is what starts one.
    // ======================================================================================

    private void SyncUpdateControls()
    {
        _syncingUpdateMode = true;
        UpdateModeBox.SelectedIndex = UpdateModes.IsAutomatic(ViewModel.UpdateMode) ? 1 : 0;
        _syncingUpdateMode = false;
        RenderUpdateState();
    }

    private void OnUpdateModeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingUpdateMode)
        {
            return;
        }

        var mode = (UpdateModeBox.SelectedItem as ComboBoxItem)?.Tag as string ?? UpdateModes.Manual;
        ViewModel.SetUpdateMode(mode);
        RenderUpdateState();
    }

    private void OnUpdateStateChanged(object? sender, EventArgs e)
    {
        if (DispatcherQueue.HasThreadAccess)
        {
            RenderUpdateState();
        }
        else
        {
            DispatcherQueue.TryEnqueue(RenderUpdateState);
        }
    }

    /// <summary>
    /// The check that runs when this window opens. It goes through the six-hour cooldown, so a
    /// user who flips Settings open and shut does not hammer GitHub; the button is the bypass.
    /// </summary>
    private async Task CheckUpdatesOnOpenAsync()
    {
        try
        {
            if (!_updates.ShouldCheck(ViewModel.Settings))
            {
                RenderUpdateState();
                return;
            }

            await _updates.RefreshAsync(ViewModel.Settings, force: false);
            ViewModel.PersistSettings();
        }
        catch (Exception ex)
        {
            AppLogger.Log("Update check on opening Settings failed", ex);
        }
        finally
        {
            RenderUpdateState();
        }
    }

    private async void OnCheckUpdatesClick(object sender, RoutedEventArgs e)
    {
        try
        {
            await _updates.RefreshAsync(ViewModel.Settings, force: true);
            ViewModel.PersistSettings();
        }
        catch (Exception ex)
        {
            AppLogger.Log("Manual update check failed", ex);
        }
        finally
        {
            RenderUpdateState();
        }
    }

    private async void OnInstallUpdateClick(object sender, RoutedEventArgs e)
    {
        if (!_updates.IsReady)
        {
            _downloadingUpdate = true;
            RenderUpdateState();

            try
            {
                await _updates.DownloadPendingAsync();
            }
            catch (Exception ex)
            {
                AppLogger.Log("Downloading the update failed", ex);
            }
            finally
            {
                _downloadingUpdate = false;
                RenderUpdateState();
            }

            return;
        }

        // Verified file in hand: flush the note and the WAL, then let the silent installer replace
        // this build and start it again (/S /RELAUNCH, handled by installer/gungun.nsi).
        ViewModel.PrepareForUpdateRestart();
        if (!_updates.LaunchInstaller())
        {
            RenderUpdateState();
            return;
        }

        Application.Current.Exit();
    }

    private void RenderUpdateState()
    {
        var state = _updates.State;
        var release = _updates.Pending;
        var ready = _updates.IsReady;

        CheckUpdatesButton.IsEnabled = state != UpdateCheckState.Checking && !_downloadingUpdate;
        InstallUpdateButton.Visibility = state is UpdateCheckState.Available or UpdateCheckState.Ready
            ? Visibility.Visible
            : Visibility.Collapsed;
        InstallUpdateButton.Content = ready ? "Install update" : "Download update";
        InstallUpdateButton.IsEnabled = !_downloadingUpdate;

        UpdateStatusText.Text = state switch
        {
            UpdateCheckState.Idle =>
                "Checks run at most once every six hours and are shown here only - never over the notch. " +
                "Manual waits for this button; Automatic downloads quietly and installs on the next quit.",
            UpdateCheckState.Checking => "Asking GitHub for the latest release...",
            UpdateCheckState.UpToDate => "You are on the newest build.",
            UpdateCheckState.Available when _downloadingUpdate =>
                $"Downloading Gungun {release?.Version} - {_updates.Progress:P0}...",
            UpdateCheckState.Available =>
                $"Gungun {release?.Version} is available. The installer is checked against its published SHA-256 before it can run.",
            UpdateCheckState.Ready =>
                $"Gungun {release?.Version} is downloaded and its SHA-256 matched. Install it to restart into the new build.",
            _ => _updates.Failure ?? "The check could not reach GitHub.",
        };
    }

    private void OnOpenCalendarLinkClick(object sender, RoutedEventArgs e) => ViewModel.OpenCalendarLinkPanel();

    private void OnDisconnectCalendarClick(object sender, RoutedEventArgs e) => ViewModel.DisconnectCalendar();

    private void OnCalendarProviderGoogleClick(object sender, RoutedEventArgs e) =>
        ViewModel.SelectCalendarProvider(CalendarProviderKind.Google);

    private void OnCalendarProviderMicrosoftClick(object sender, RoutedEventArgs e) =>
        ViewModel.SelectCalendarProvider(CalendarProviderKind.Microsoft);

    private async void OnConnectCalendarClick(object sender, RoutedEventArgs e)
    {
        try
        {
            await ViewModel.ConnectCalendarAsync();
        }
        catch (Exception ex)
        {
            AppLogger.Log("Calendar linking failed", ex);
            ViewModel.ReportProblem($"Calendar linking failed: {ex.Message}");
        }
    }

    private async void OnCheckMicrophoneClick(object sender, RoutedEventArgs e) => await RefreshMicrophoneAsync();

    private void OnOpenMicrophoneSettingsClick(object sender, RoutedEventArgs e) =>
        OpenShellTarget("ms-settings:privacy-microphone");

    private void OnRevealDataFolderClick(object sender, RoutedEventArgs e)
    {
        var folder = ViewModel.DataFolderPath;
        if (string.IsNullOrEmpty(folder))
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(folder);
            OpenShellTarget("explorer.exe", $"\"{folder}\"");
        }
        catch (Exception ex)
        {
            AppLogger.Log("Could not open the data folder", ex);
        }
    }

    private void OnOpenSourceClick(object sender, RoutedEventArgs e) => OpenShellTarget(SourceUrl);

    /// <summary>
    /// Opens the prefilled bug report. The launcher owns both launch routes and the clipboard
    /// fallback; this only tells the person where the address went when no mail app answered.
    /// </summary>
    private async void OnReportBugClick(object sender, RoutedEventArgs e)
    {
        try
        {
            var version = BugReport.VersionText(typeof(App).Assembly.GetName().Version);
            var mailto = BugReport.Mailto(version, BugReportLauncher.OsDescription());
            var outcome = await BugReportLauncher.SendAsync(mailto, BugReport.Address);

            if (outcome == BugReportOutcome.MailClientOpened)
            {
                return;
            }

            var body = new TextBlock
            {
                Text = outcome == BugReportOutcome.AddressCopied
                    ? Loc.T(
                        "mainwindow.bug-report-no-mail-client",
                        "No mail app is set up on this PC, so {address} is on the clipboard instead.",
                        new { address = BugReport.Address })
                    : BugReport.Address,
                TextWrapping = TextWrapping.Wrap,
                IsTextSelectionEnabled = true,
            };

            var dialog = new ContentDialog
            {
                XamlRoot = Content.XamlRoot,
                Title = Loc.T("mainwindow.report-a-bug", "Report a bug"),
                Content = body,
                CloseButtonText = Loc.T("common.close", "Close"),
                DefaultButton = ContentDialogButton.Close,
            };

            await dialog.ShowAsync();
        }
        catch (Exception ex)
        {
            AppLogger.Log("Could not open the bug report mail", ex);
        }
    }

    private void OnSupportGungunClick(object sender, RoutedEventArgs e) => OpenShellTarget(SupportUrl);

    /// <summary>
    /// The notices ship next to the executable (see Gungun.csproj), so the licence text travels with
    /// the build instead of only living on the web page.
    /// </summary>
    private async void OnOpenLicencesClick(object sender, RoutedEventArgs e)
    {
        var body = new TextBlock
        {
            Text = ReadNotices(),
            TextWrapping = TextWrapping.Wrap,
            FontFamily = new FontFamily("Consolas"),
            FontSize = 12,
            IsTextSelectionEnabled = true,
        };

        var dialog = new ContentDialog
        {
            XamlRoot = Content.XamlRoot,
            Title = Loc.T("settingswindow.third-party-licences", "Third-party licences"),
            Content = new ScrollViewer
            {
                Content = body,
                MaxHeight = 460,
                Padding = new Thickness(0, 0, 12, 0),
            },
            CloseButtonText = Loc.T("common.close", "Close"),
            DefaultButton = ContentDialogButton.Close,
        };

        await dialog.ShowAsync();
    }

    private static string ReadNotices()
    {
        const string missing = ":( This build is missing THIRD_PARTY_NOTICES.md, so there is nothing to show here. It ships next to the executable and lives in the repository root.";

        try
        {
            var path = System.IO.Path.Combine(AppContext.BaseDirectory, "THIRD_PARTY_NOTICES.md");
            return System.IO.File.Exists(path) ? System.IO.File.ReadAllText(path) : missing;
        }
        catch (Exception ex)
        {
            AppLogger.Log("Could not read the third-party notices", ex);
            return missing;
        }
    }

    private void OnOpenReleasesClick(object sender, RoutedEventArgs e) => OpenShellTarget(ReleasesUrl);

    private async void OnResetClick(object sender, RoutedEventArgs e)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = Content.XamlRoot,
            Title = Loc.T("settingswindow.reset-title", "Reset to default?"),
            Content = Loc.T("settingswindow.reset-body", "Cards, focus length, sounds, the pill and the look return to their shipped values. Your shortcut, your linked calendar and your data are kept."),
            PrimaryButtonText = Loc.T("common.reset", "Reset"),
            CloseButtonText = Loc.T("common.cancel", "Cancel"),
            DefaultButton = ContentDialogButton.Close,
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return;
        }

        ViewModel.ResetCustomization();
    }

    /// <summary>
    /// Opens one of the handful of targets the app links to, and nothing else: the allowlist in
    /// <see cref="ShellTarget"/> is what keeps a crafted string from becoming a command. A missing
    /// Settings page or a locked-down shell must not take the window down.
    /// </summary>
    private static void OpenShellTarget(string file, string? arguments = null)
    {
        if (!ShellTarget.IsAllowed(file))
        {
            AppLogger.Log($"Refused to open {file}: not an allowed shell target.");
            return;
        }

        try
        {
            var info = new ProcessStartInfo(file) { UseShellExecute = true };
            if (arguments is not null)
            {
                info.Arguments = arguments;
            }

            Process.Start(info);
        }
        catch (Exception ex)
        {
            AppLogger.Log($"Could not open {file}", ex);
        }
    }
}
