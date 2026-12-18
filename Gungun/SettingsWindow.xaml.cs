using System.ComponentModel;
using System.Diagnostics;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Shapes;
using Gungun.Controls;
using Gungun.Data;
using Gungun.Hooks;
using Gungun.Interop;
using Gungun.Services;
using Gungun.Services.Backup;
using Gungun.Services.Calendar;
using Gungun.Services.Entitlement;
using Gungun.Services.Updates;
using Gungun.Services.Startup;
using Gungun.Settings;
using Gungun.ViewModels;
using Windows.Graphics;
using Windows.Storage.Pickers;
using WinColor = global::Windows.UI.Color;
using WinColors = Microsoft.UI.Colors;
using WinRT.Interop;
using Gungun.Localization;

namespace Gungun;

/// <summary>
/// Settings: a black split pane with a 260 px rail of sections and one scrolling pane of charcoal
/// cards. The rail carries the profile and search; the pane carries the page.
/// </summary>
public sealed partial class SettingsWindow : Window
{
    // The site is the durable address: it is served from Cloudflare and its download page points
    // at the installer's release asset, so neither button has to know which version is current or
    // repository lives this month. One constant, and it must match NEXT_PUBLIC_SITE_URL in
    // web/lib/site.ts.
    private const string SiteUrl = "https://getgungun.pages.dev";
    private const string WebsiteUrl = SiteUrl;
    private const string ReleasesUrl = SiteUrl + "/download-steps";

    private readonly Func<Task<string>> _readMicrophone;
    private readonly Func<uint, uint, string?> _trySetShortcut;
    private readonly Action _showTour;
    private readonly KeyboardCaptureService _capture;
    private readonly Dictionary<string, RadioButton> _themeChoices = new();
    private readonly Dictionary<string, FrameworkElement> _panels = new();
    private readonly Dictionary<string, (Button Button, TextBlock Label, SettingsIcon Icon)> _navButtons = new();
    private SupportPage? _supportPage;
    private Button? _supportButton;
    private TextBlock? _supportLabel;
    private SettingsIcon? _supportIcon;
    private bool _syncingTheme;
    private bool _capturingShortcut;
    private bool _settingStartupSwitch;
    private StartupNote _startupNote;
    private uint _windowModifiers;
    private AppearancePage? _appearancePage;
    private UpdatesPage? _updatesPage;
    private bool _offeredUpdate;
    private static readonly HashSet<string> Offered = new(StringComparer.Ordinal);
    private string _section = "appearance";

    public SettingsWindow(
        WorkspaceViewModel viewModel,
        Func<Task<string>> readMicrophone,
        Func<uint, uint, string?> trySetShortcut,
        Action showTour)
    {
        InitializeComponent();

        // The shell registers itself at startup; this window is created later and still has to
        // follow the app appearance, so it joins the same list before its first paint.
        AppearanceService.Register(Root);

        // The window fill is painted here rather than with a {ThemeResource} on the root: a theme
        // resource on the root element of a window has no theme scope to resolve against until the
        // tree is loaded, and an unresolved brush paints nothing at all - the window came up
        // see-through with the workspace legible behind it.
        Root.Loaded += (_, _) => PaintChrome();
        Root.ActualThemeChanged += (_, _) => PaintChrome();
        PaintChrome();

        ViewModel = viewModel;
        _readMicrophone = readMicrophone;
        _trySetShortcut = trySetShortcut;
        _showTour = showTour;

        // The chord is captured here now; the hook is installed only while the button is armed, and
        // the window keeps the settings shell in front of the user while they press it.
        _capture = new KeyboardCaptureService(DispatcherQueue);
        _capture.KeyDown += OnShortcutKeyPressed;

        // Windows sometimes accepts the hook and never calls it, which would leave the recorder
        // armed and deaf. The window is focused while recording anyway, so it also watches its own
        // keys; the hook stays primary because the shell it opens never takes focus.
        Root.AddHandler(UIElement.KeyDownEvent, new KeyEventHandler(OnWindowKeyDown), handledEventsToo: true);
        Root.AddHandler(UIElement.KeyUpEvent, new KeyEventHandler(OnWindowKeyUp), handledEventsToo: true);

        // A key released while another window had focus never reaches the handler above, so the
        // window starts each visit with no modifiers held rather than carrying a phantom one into
        // the next chord.
        Activated += (_, _) => _windowModifiers = 0;

        Title = Loc.T("window.settings-title", "Gungun settings");
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(TitleBarArea);
        SizeToContent();

        _panels["support"] = SectionSupport;
        _panels["shell"] = SectionShell;
        _panels["appearance"] = SectionAppearance;
        _panels["language"] = SectionLanguage;
        _panels["focus"] = SectionFocus;
        _panels["tasks"] = SectionTasks;
        _panels["workspace"] = SectionWorkspace;
        _panels["sync"] = SectionSync;
        _panels["phone"] = SectionPhone;
        _panels["clips"] = SectionClips;
        _panels["ai"] = SectionAi;
        _panels["calendars"] = SectionCalendars;
        _panels["privacy"] = SectionPrivacy;
        _panels["general"] = SectionGeneral;
        _panels["shortcuts"] = SectionShortcuts;
        _panels["touchpad"] = SectionTouchpad;
        _panels["updates"] = SectionUpdates;

        _appearancePage = new AppearancePage(viewModel, this);
        SectionAppearance.Children.Add(_appearancePage);

        // The support page owns its own content; the licence dialog stays on the window, because it
        // is the same dialog the rail has always opened.
        _supportPage = new SupportPage(this);
        SectionSupport.Children.Add(_supportPage);

        // Disk only, a few hundred bytes: the rail has to be drawn before the window is shown, so
        // this cannot be a request. The fetch below replaces it when the site answers.
        SupportFeedService.LoadCache();

        // Two pages, one view model: the finish and the palette read the same settings object, so a
        // slider on one page and a swatch on the other cannot disagree about what the shell wears.
        SectionShell.Children.Add(new ShellPage(_appearancePage.ViewModel, viewModel));

        // The language page owns its own rows: one per bundled locale, rebuilt when the list is
        // filtered or the language changes.
        SectionLanguage.Children.Add(new LanguagePage(viewModel));

        // The updates pane draws whichever release the shared service last saw, so the delayed
        // startup check and this page never disagree about what is waiting.
        _updatesPage = new UpdatesPage(viewModel);
        SectionUpdates.Children.Add(_updatesPage);

        // AI access renders in the section itself; nothing opens on top of settings any more.
        McpInline.Children.Add(new McpPage(viewModel));

        Localization.LocalizationService.Instance.RegisterRoot(Root);

        // The rail's titles, group headings and the pane's header are built from the catalogue, so a
        // language change has to redraw them as well as the keyed properties.
        Localization.LocalizationService.Instance.LanguageChanged += OnLanguageChanged;

        BuildNavigation();
        BuildThemeChoices();
        RefreshSupportFigures();
        RefreshProfile();
        RenderSync();
        Navigate("appearance");

        // An update that arrived quietly is offered once the window is actually on screen, and
        // only here: the notch and the tray are never interrupted by a release note.
        Activated += OfferUpdateOnFirstActivation;

        ViewModel.PropertyChanged += OnViewModelPropertyChanged;
        Closed += OnClosed;
        Closed += (_, _) =>
        {
            Localization.LocalizationService.Instance.LanguageChanged -= OnLanguageChanged;
            _capture.KeyDown -= OnShortcutKeyPressed;
            _capture.Dispose();
        };

        _ = RefreshMicrophoneAsync();
    }

    public WorkspaceViewModel ViewModel { get; }

    /// <summary>The rail and the pane header are generated, so they are regenerated on a switch.</summary>
    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        BuildNavigation();
        Navigate(_section);
        RefreshProfile();
        RenderStartupNotice();
        SyncStatus.Text = string.Empty;
        RenderSync();
        Bindings.Update();
    }

    public string VersionLabel
    {
        get
        {
            var version = typeof(App).Assembly.GetName().Version;
            return version is null ? "1.0" : $"v{version.Major}.{version.Minor}.{version.Build}";
        }
    }

    // ======================================================================================
    // Updates
    // ======================================================================================

    /// <summary>
    /// The first activation is the moment the window is genuinely on screen, which is when an
    /// update that arrived quietly may be offered. Before this the window has no XamlRoot to
    /// hang a dialog on, and after it the person is already reading Settings.
    /// </summary>
    private void OfferUpdateOnFirstActivation(object sender, WindowActivatedEventArgs args)
    {
        if (_offeredUpdate || args.WindowActivationState == WindowActivationState.Deactivated)
        {
            return;
        }

        _offeredUpdate = true;
        Activated -= OfferUpdateOnFirstActivation;
        DispatcherQueue.TryEnqueue(OfferPendingUpdate);
    }

    /// <summary>
    /// One dialog per release per session: the same build is never offered twice, and "Later"
    /// silences it until Gungun next starts rather than until the next visit to this window.
    /// </summary>
    private void OfferPendingUpdate()
    {
        var service = UpdateService.Shared;
        if (service.Pending is not { } release || Root.XamlRoot is null)
        {
            return;
        }

        if (service.State is not (UpdateCheckState.Available or UpdateCheckState.Ready))
        {
            return;
        }

        // One dialog per release for the life of the process: this window is built anew each
        // time Settings opens, so the record of "already offered" cannot live on the instance.
        if (!Offered.Add(release.Version))
        {
            return;
        }

        _ = ShowUpdateOfferAsync(service, release);
    }

    /// <summary>
    /// The release notes and two buttons. The primary installs in place - or, when Automatic
    /// mode has already downloaded and verified the setup, simply restarts into it.
    /// </summary>
    private async Task ShowUpdateOfferAsync(UpdateService service, UpdateInfo release)
    {
        var body = new StackPanel { Spacing = 10, MaxWidth = 460 };

        var notes = UpdatesPage.NotesPreview(release.Notes, 8);
        if (notes.Length > 0)
        {
            body.Children.Add(new ScrollViewer
            {
                MaxHeight = 200,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = new TextBlock
                {
                    Text = notes,
                    FontSize = Token("FontSizeAuxLabel"),
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = ThemeBrushes.Themed(Root, "SettingsTextSecondaryBrush"),
                },
            });
        }

        body.Children.Add(new TextBlock
        {
            Text = Loc.T(
            "updatespage.installs-in-place",
            "It installs over this version; your tasks, notes and settings stay where they are."),
            FontSize = Token("FontSizeAuxLabel"),
            TextWrapping = TextWrapping.Wrap,
            Foreground = ThemeBrushes.Themed(Root, "SettingsTextSecondaryBrush"),
        });

        var dialog = new ContentDialog
        {
            XamlRoot = Root.XamlRoot,
            Title = Loc.T(
            "updatespage.available-title",
            "Gungun v{version} is available",
            new { version = release.Version }),
            Content = body,
            PrimaryButtonText = service.IsReady
            ? Loc.T("updatespage.restart-to-update", "Restart to update")
            : Loc.T("updatespage.download-and-install", "Download & install"),
            CloseButtonText = Loc.T("updatespage.later", "Later"),
            DefaultButton = ContentDialogButton.Primary,
        };

        var answer = await dialog.ShowAsync();
        if (answer != ContentDialogResult.Primary)
        {
            return;
        }

        Navigate("updates");
        if (_updatesPage is { } page)
        {
            await page.InstallAsync();
        }
    }
    /// <summary>980 x 720 DIP, scaled by this window's DPI and capped to the display's work area.</summary>
    private void SizeToContent()
    {
        var scale = NativeMethods.GetDpiForWindow(WindowNative.GetWindowHandle(this)) / 96.0;
        var workArea = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;

        var width = Math.Min((int)(980 * scale), (int)(workArea.Width * 0.92));
        var height = Math.Min((int)(720 * scale), (int)(workArea.Height * 0.92));

        AppWindow.Resize(new SizeInt32(width, height));
        KeepOnScreen();
    }

    /// <summary>
    /// Moves the window back into a monitor it can be seen on.
    /// </summary>
    /// <remarks>
    /// Windows restores a window to the rectangle it was last closed at, and it does not check that
    /// the display is still there - the audit found the settings window opening at x=2619 on a
    /// 1920-wide desktop, entirely out of reach. The rectangle is validated against its monitor and
    /// slid back inside the work area: over the edges when it is only partly out, and into the
    /// middle of the primary display when it is on no monitor at all.
    /// </remarks>
    private void KeepOnScreen()
    {
        var handle = WindowNative.GetWindowHandle(this);

        // The window's own rect, not AppWindow.Position: a move requested earlier in the same
        // message is not in AppWindow's cached position yet, and a guard that reads a stale
        // rectangle guards nothing.
        if (!NativeMethods.GetWindowRect(handle, out var rect))
        {
            return;
        }

        var width0 = rect.Right - rect.Left;
        var height0 = rect.Bottom - rect.Top;

        // The monitor the window is mostly on, or the nearest one if it is on none.
        var monitor = NativeMethods.MonitorFromRect(ref rect, NativeMethods.MONITOR_DEFAULTTONEAREST);
        if (monitor == IntPtr.Zero)
        {
            return;
        }

        var info = new NativeMethods.MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.MONITORINFO>() };
        if (!NativeMethods.GetMonitorInfo(monitor, ref info))
        {
            return;
        }

        var work = info.rcWork;
        var maxWidth = Math.Max(1, work.Right - work.Left);
        var maxHeight = Math.Max(1, work.Bottom - work.Top);

        var width = Math.Min(width0, maxWidth);
        var height = Math.Min(height0, maxHeight);

        // A window wider than the work area is flush to its left edge; otherwise it is slid in
        // until the part that matters - the rail and the title bar - is visible.
        var x = Math.Clamp(rect.Left, work.Left, Math.Max(work.Left, work.Right - width));
        var y = Math.Clamp(rect.Top, work.Top, Math.Max(work.Top, work.Bottom - height));

        if (x != rect.Left || y != rect.Top || width != width0 || height != height0)
        {
            AppLogger.Log($"The settings window was moved back on screen to {x},{y} {width}x{height}.");
            AppWindow.MoveAndResize(new RectInt32(x, y, width, height));
        }
    }

    /// <summary>A typographic token from Theme.xaml. One place to read a size, no literals.</summary>
    private static double Token(string key) => (double)Application.Current.Resources[key];

    /// <summary>The rail entry for a section. Every section has one; a missing one is a bug.</summary>
    private static SettingsChrome ChromeFor(string id) =>
        SettingsChromeCatalogue.For(id) ?? throw new InvalidOperationException($"No rail entry for '{id}'.");

    // ======================================================================================
    // Navigation
    // ======================================================================================

    /// <summary>The rail, from the same catalogue the search reads.</summary>
    private void BuildNavigation()
    {
        NavList.Children.Clear();
        _navButtons.Clear();
        BuildSupportRow();

        foreach (var group in SettingsSearchIndex.Sections.GroupBy(section => section.Group))
        {
            NavList.Children.Add(new TextBlock
            {
                Text = SettingsSearchIndex.GroupTitle(group.Key),
                FontSize = Token("FontSizeSidebarGroup"),
                FontWeight = Microsoft.UI.Text.FontWeights.Medium,
                Foreground = ThemeBrushes.Themed(Root, "SettingsTextTertiaryBrush"),
                CharacterSpacing = (int)Application.Current.Resources["LetterSpacingGroup"],
                Margin = new Thickness(8, 10, 0, 2),
            });

            foreach (var section in group)
            {
                // Support is the one row above the groups, so it is not repeated in the list.
                if (section.Id == "support")
                {
                    continue;
                }

                NavList.Children.Add(CreateNavButton(section));
            }
        }

        StyleNavigation();
    }

    /// <summary>
    /// The rail's support row: the coloured heart tile, the section's name, and the month's funding
    /// bar underneath it. It sits above the groups, the way the reference design puts it under the
    /// profile, because it is the one row that is a status as much as a destination.
    /// </summary>
    /// <summary>
    /// Rebuilds the rail row and the support page from figures fetched after the window was built.
    /// Both read the same snapshot, which is what stops the rail and the page disagreeing.
    /// </summary>
    private async void RefreshSupportFigures()
    {
        var snapshot = await SupportFeedService.RefreshAsync();

        Root.DispatcherQueue.TryEnqueue(() =>
        {
            BuildSupportRow();
            _supportPage?.Apply(snapshot);
        });
    }

    private void BuildSupportRow()
    {
        SupportRowHost.Children.Clear();

        var chrome = ChromeFor("support");
        var icon = new SettingsIcon(chrome.Glyph, chrome.Accent)
        {
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 1, 0, 0),
            MotionAllowed = () => AppearanceService.AnimationsAllowed(ViewModel.Settings),
        };

        var label = new TextBlock
        {
            Text = SettingsSearchIndex.SectionTitle("support"),
            FontSize = Token("FontSizeSidebarItem"),
            FontWeight = Microsoft.UI.Text.FontWeights.Medium,
            CharacterSpacing = (int)Application.Current.Resources["LetterSpacingSidebarItem"],
            Foreground = ThemeBrushes.Themed(Root, "SettingsTextInactiveBrush"),
        };

        var goal = SupportCopy.Goal(DateTime.Today, SupportFeedService.Current);
        var percent = new TextBlock
        {
            Text = goal.PercentText,
            VerticalAlignment = VerticalAlignment.Bottom,
            FontSize = Token("FontSizeAuxLabel"),
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground = ThemeBrushes.Themed(Root, "SettingsGoalBrush"),
        };

        var bar = new ProgressBar
        {
            Value = goal.Percent,
            Height = 6,
            Maximum = 100,
            VerticalAlignment = VerticalAlignment.Center,
            Background = ThemeBrushes.Themed(Root, "SettingsRowBrush"),
            Foreground = ThemeBrushes.Themed(Root, "SettingsGoalBrush"),
        };
        AutomationProperties.SetName(
            bar,
            Loc.T(
                "settingswindow.goal-funded",
                "{title}: {percent} funded",
                new { title = goal.Title, percent = goal.PercentText }));

        var meter = new Grid { ColumnSpacing = 8 };
        meter.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        meter.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        meter.Children.Add(bar);
        Grid.SetColumn(percent, 1);
        meter.Children.Add(percent);

        var text = new StackPanel { Spacing = 5 };
        text.Children.Add(label);
        text.Children.Add(meter);

        var row = new Grid { ColumnSpacing = 10 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.Children.Add(icon);
        Grid.SetColumn(text, 1);
        row.Children.Add(text);

        // One control, one name. Left alone, the label TextBlock answers to the same words as the
        // button, so an automation client that looks the row up by name finds the text - which has
        // no Invoke pattern - and concludes the row cannot be activated. Raw keeps the visuals out
        // of the content view; the button is what a reader or a client meets.
        AutomationProperties.SetAccessibilityView(row, AccessibilityView.Raw);

        var button = new Button
        {
            Tag = "support",
            Content = row,
            Padding = new Thickness(8, 8, 10, 9),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Background = new SolidColorBrush(WinColors.Transparent),
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(10),
            Style = (Style)Application.Current.Resources["SettingsNavButtonStyle"],
        };
        AutomationProperties.SetName(
            button,
            Loc.T(
                "supportpage.support-development-funded",
                "Support development, {percent} funded",
                new { percent = goal.PercentText }));
        AutomationProperties.SetAutomationId(button, "SupportRowButton");
        button.Click += (_, _) => Navigate("support");
        button.PointerEntered += (_, _) => icon.PlayHover();
        button.PointerExited += (_, _) => icon.PlayRest();
        button.GotFocus += (_, _) => icon.PlayHover();
        button.LostFocus += (_, _) => icon.PlayRest();

        _supportButton = button;
        _supportLabel = label;
        _supportIcon = icon;
        SupportRowHost.Children.Add(button);
    }

    private Button CreateNavButton(SettingsSection section)
    {
        var chrome = ChromeFor(section.Id);

        // The rail reads its name from the locale file, in the section's own words: the catalogue
        // holds the English the key was written from, not the only name this row may have.
        var title = SettingsSearchIndex.SectionTitle(section.Id);

        // One tile, one glyph, one ink. The row drives the motion from anywhere on it, so the
        // pointer does not have to find the 28 px square for the animation to play.
        var icon = new SettingsIcon(chrome.Glyph, chrome.Accent)
        {
            // Windows' "reduce motion" outranks the switch on the appearance page.
            MotionAllowed = () => AppearanceService.AnimationsAllowed(ViewModel.Settings),
        };

        var label = new TextBlock
        {
            Text = title,
            VerticalAlignment = VerticalAlignment.Center,
            FontSize = Token("FontSizeSidebarItem"),
            FontWeight = Microsoft.UI.Text.FontWeights.Medium,
            CharacterSpacing = (int)Application.Current.Resources["LetterSpacingSidebarItem"],
            Foreground = ThemeBrushes.Themed(Root, "SettingsTextInactiveBrush"),
        };

        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        row.Children.Add(icon);
        row.Children.Add(label);

        var button = new Button
        {
            Tag = section.Id,
            Content = row,
            Style = (Style)Application.Current.Resources["SettingsNavButtonStyle"],
        };
        AutomationProperties.SetName(button, title);
        AutomationProperties.SetAutomationId(button, "Nav_" + section.Id);

        // The row's rows are decoration: the button carries the name and the Invoke pattern, and a
        // client that searched by name should land on the control it can press.
        AutomationProperties.SetAccessibilityView(row, AccessibilityView.Raw);
        button.Click += (_, _) => Navigate(section.Id);

        // Hover and keyboard focus are the same trigger: the whole row is the hit area.
        button.PointerEntered += (_, _) => icon.PlayHover();
        button.PointerExited += (_, _) => icon.PlayRest();
        button.GotFocus += (_, _) => icon.PlayHover();
        button.LostFocus += (_, _) => icon.PlayRest();

        _navButtons[section.Id] = (button, label, icon);
        return button;
    }

    /// <summary>Opens the window on a named section, for the routes that arrive from the notch.</summary>
    internal void ShowSection(string sectionId)
    {
        if (_panels.ContainsKey(sectionId))
        {
            Navigate(sectionId);
        }
    }

    /// <summary>Shows one section, and paints the selected rail item as a raised pill.</summary>
    private void Navigate(string sectionId)
    {
        _section = sectionId;

        if (sectionId == "updates")
        {
            // "Last checked" is a clock reading, not a stored value, so it is drawn when shown.
            _updatesPage?.Render();
        }

        foreach (var (id, panel) in _panels)
        {
            panel.Visibility = id == sectionId ? Visibility.Visible : Visibility.Collapsed;
        }

        SectionTitle.Text = SettingsSearchIndex.SectionTitle(sectionId);
        SectionSubtitle.Text = SettingsChromeCatalogue.SubtitleOf(sectionId);
        StyleNavigation();

        if (sectionId == "general")
        {
            // The next-prompt line is a clock reading, not a stored value.
            ViewModel.RefreshWrapPrompt();

            // Start-up belongs to Windows, not to us, so it is read every time the page is shown.
            RefreshStartup();
        }
    }

    private void StyleNavigation()
    {
        var raised = ThemeBrushes.Themed(Root, "SettingsRowBrush");
        var activeInk = ThemeBrushes.Themed(Root, "SettingsTextPrimaryBrush");
        var idleInk = ThemeBrushes.Themed(Root, "SettingsTextInactiveBrush");

        if (_supportButton is not null && _supportLabel is not null && _supportIcon is not null)
        {
            var supportActive = _section == "support";
            _supportButton.Background = supportActive ? raised : new SolidColorBrush(WinColors.Transparent);
            _supportLabel.Foreground = supportActive ? activeInk : idleInk;
            _supportIcon.SetSelected(supportActive);
        }

        foreach (var (id, (button, label, icon)) in _navButtons)
        {
            var active = id == _section;

            // Weight stays at Medium either way: switching to SemiBold on selection re-measures the
            // label and shifts the whole rail by a pixel when the selection moves. The pill, the
            // step from #F2F2F7 to #FFFFFF and the icon's accent carry the state instead.
            button.Background = active ? raised : new SolidColorBrush(WinColors.Transparent);
            label.Foreground = active ? activeInk : idleInk;
            label.FontWeight = Microsoft.UI.Text.FontWeights.Medium;
            icon.SetSelected(active);
        }
    }

    // ======================================================================================
    // Search
    // ======================================================================================

    private void OnSearchTextChanged(object sender, TextChangedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(SearchBox.Text))
        {
            BuildNavigation();
            return;
        }

        NavList.Children.Clear();
        _navButtons.Clear();

        var hits = SettingsSearchIndex.Search(SearchBox.Text);
        if (hits.Count == 0)
        {
            NavList.Children.Add(new TextBlock
            {
                Text = Loc.T("settingswindow.no-settings-match", "No settings match that."),
                Margin = new Thickness(8, 10, 0, 0),
                FontSize = Token("FontSizeAuxLabel"),
                Foreground = ThemeBrushes.Themed(Root, "SettingsTextSecondaryBrush"),
            });
            return;
        }

        foreach (var hit in hits)
        {
            NavList.Children.Add(CreateResultButton(hit));
        }
    }

    private Button CreateResultButton(SettingsEntry hit)
    {
        var chrome = ChromeFor(hit.SectionId);

        var label = new StackPanel { Spacing = 1 };
        label.Children.Add(new TextBlock
        {
            Text = hit.Title,
            FontSize = Token("FontSizeSidebarItem"),
            FontWeight = Microsoft.UI.Text.FontWeights.Medium,
            Foreground = ThemeBrushes.Themed(Root, "SettingsTextPrimaryBrush"),
        });
        label.Children.Add(new TextBlock
        {
            Text = SettingsSearchIndex.SectionTitle(hit.SectionId),
            FontSize = Token("FontSizeAuxLabel"),
            Foreground = ThemeBrushes.Themed(Root, "SettingsTextSecondaryBrush"),
        });

        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        var icon = new SettingsIcon(chrome.Glyph, chrome.Accent);
        row.Children.Add(icon);
        row.Children.Add(label);

        var button = new Button
        {
            Content = row,
            Style = (Style)Application.Current.Resources["SettingsNavButtonStyle"],
            Padding = new Thickness(8, 6, 8, 6),
        };
        AutomationProperties.SetName(button, hit.Title);
        button.Click += (_, _) =>
        {
            Navigate(hit.SectionId);
            Flash(hit.Title);
        };
        button.PointerEntered += (_, _) => icon.PlayHover();
        button.PointerExited += (_, _) => icon.PlayRest();

        return button;
    }

    /// <summary>
    /// Draws the eye to the control a search result named. The panel is already visible; the
    /// control is found by the automation name it carries for accessibility anyway, and it fades
    /// down and back rather than getting a permanent ring.
    /// </summary>
    private void Flash(string automationName)
    {
        var target = FindByName(SectionPanel(_section), automationName);
        if (target is null)
        {
            return;
        }

        target.Opacity = 0.25;
        var timer = DispatcherQueue.CreateTimer();
        timer.Interval = TimeSpan.FromMilliseconds(220);
        timer.IsRepeating = true;

        var ticks = 0;
        timer.Tick += (_, _) =>
        {
            ticks++;
            target.Opacity = ticks >= 2 ? 1 : 0.25;
            if (ticks >= 2)
            {
                timer.Stop();
            }
        };
        timer.Start();
    }

    private FrameworkElement SectionPanel(string id) =>
        _panels.TryGetValue(id, out var panel) ? panel : SectionAppearance;

    private static FrameworkElement? FindByName(DependencyObject root, string name)
    {
        if (root is FrameworkElement element && AutomationProperties.GetName(element) == name)
        {
            return element;
        }

        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            if (FindByName(VisualTreeHelper.GetChild(root, i), name) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    // ======================================================================================
    // Profile and Pro
    // ======================================================================================

    private void RefreshProfile()
    {
        ProfileName.Text = ViewModel.DisplayName;
        ProfileInitial.Text = ViewModel.ProfileInitial;

        var photo = ViewModel.PhotoPath;
        if (!string.IsNullOrEmpty(photo) && File.Exists(photo))
        {
            ProfilePhoto.Fill = new ImageBrush
            {
                ImageSource = new BitmapImage(new Uri(photo)),
                Stretch = Stretch.UniformToFill,
            };
            ProfilePhoto.Visibility = Visibility.Visible;
            ProfileInitial.Visibility = Visibility.Collapsed;
            ProfileInitialCircle.Visibility = Visibility.Collapsed;
        }
        else
        {
            ProfilePhoto.Visibility = Visibility.Collapsed;
            ProfileInitial.Visibility = Visibility.Visible;
            ProfileInitialCircle.Visibility = Visibility.Visible;
        }
    }

    private async void OnEditProfileClick(object sender, RoutedEventArgs e)
    {
        string? photo = ViewModel.PhotoPath;

        var nameBox = new TextBox
        {
            Text = ViewModel.DisplayName,
            PlaceholderText = Loc.T("settingswindow.display-name", "Display name"),
        };

        var photoStatus = new TextBlock
        {
            Text = string.IsNullOrEmpty(photo)
 ? Loc.T("settingswindow.no-photo-chosen", "No photo chosen")
 : System.IO.Path.GetFileName(photo),
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = ThemeBrushes.Themed(Root, "SettingsTextSecondaryBrush"),
        };

        var choose = new Button { Content = Loc.T("settingswindow.choose-photo", "Choose photo") };
        choose.Click += async (_, _) =>
        {
            var picker = new FileOpenPicker();
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));
            picker.FileTypeFilter.Add(".png");
            picker.FileTypeFilter.Add(".jpg");
            picker.FileTypeFilter.Add(".jpeg");

            var file = await picker.PickSingleFileAsync();
            if (file is null)
            {
                return;
            }

            try
            {
                // Copied beside the database, because a picture picked from a temp folder or a
                // removable drive would otherwise turn into a broken avatar later.
                var folder = AppData.Root;
                Directory.CreateDirectory(folder);

                var target = System.IO.Path.Combine(folder, "profile" + System.IO.Path.GetExtension(file.Name));
                File.Copy(file.Path, target, overwrite: true);
                photo = target;
                photoStatus.Text = System.IO.Path.GetFileName(target);
            }
            catch (Exception ex)
            {
                AppLogger.Log("The profile picture could not be copied", ex);
                photoStatus.Text = Loc.T("settingswindow.photo-copy-failed", "That picture could not be copied.");
            }
        };

        var photoRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        photoRow.Children.Add(choose);
        photoRow.Children.Add(photoStatus);

        var panel = new StackPanel { Spacing = 12 };
        panel.Children.Add(new TextBlock
        {
            Text = Loc.T("settingswindow.profile-hint", "This name and picture appear on the settings rail and nowhere else."),
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            Foreground = ThemeBrushes.Themed(Root, "SettingsTextSecondaryBrush"),
        });
        panel.Children.Add(nameBox);
        panel.Children.Add(photoRow);

        var dialog = new ContentDialog
        {
            XamlRoot = Content.XamlRoot,
            Title = Loc.T("settingswindow.profile-title", "Your profile"),
            Content = panel,
            PrimaryButtonText = Loc.T("common.save", "Save"),
            CloseButtonText = Loc.T("common.cancel", "Cancel"),
            DefaultButton = ContentDialogButton.Primary,
        };

        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            ViewModel.SetProfile(nameBox.Text, photo);
            RefreshProfile();
        }
    }

    // ======================================================================================
    // Card palettes (Workspace & Cards)
    // ======================================================================================

    private void BuildThemeChoices()
    {
        _syncingTheme = true;
        ThemeChoices.Children.Clear();
        _themeChoices.Clear();

        foreach (var theme in AppTheme.Options)
        {
            // Every row is the same Border, and the RadioButton inside it is see-through: the
            // template's own checked state paints its Background, which is why the checked row -
            // Paper on a fresh profile - used to render with no rounded container at all.
            var swatches = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
            foreach (var color in PalettePreview.Dots(theme, AppTheme.IsLight))
            {
                var rim = ThemeColor.Argb(PalettePreview.RimFor(AppTheme.IsLight));

                swatches.Children.Add(new Ellipse
                {
                    Width = PalettePreview.DotSize,
                    Height = PalettePreview.DotSize,
                    Fill = new SolidColorBrush(color.ToColor()),
                    Stroke = new SolidColorBrush(rim.ToColor()),
                    StrokeThickness = 1,
                });
            }

            var text = new StackPanel { Spacing = 2 };
            text.Children.Add(new TextBlock
            {
                Text = theme.Name,
                FontSize = 13,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                Foreground = ThemeBrushes.Themed(Root, "SettingsInkBrush"),
            });
            text.Children.Add(new TextBlock
            {
                Text = theme.Hint,
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Foreground = ThemeBrushes.Themed(Root, "SettingsMutedBrush"),
            });

            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 9 };
            row.Children.Add(swatches);
            row.Children.Add(text);

            var choice = new RadioButton
            {
                GroupName = "GungunTheme",
                Content = row,
                Tag = theme.Id,
                IsChecked = string.Equals(theme.Id, ViewModel.Theme, StringComparison.OrdinalIgnoreCase),
                Padding = new Thickness(0),
                MinHeight = 0,
                Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
            };

            var container = new Border
            {
                Background = ThemeBrushes.Themed(Root, "SettingsRowBrush"),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(9, 6, 9, 6),
                Child = choice,
            };

            choice.Checked += OnThemeChecked;
            _themeChoices[theme.Id] = choice;
            ThemeChoices.Children.Add(container);
        }

        _syncingTheme = false;
    }

    private void OnThemeChecked(object sender, RoutedEventArgs e)
    {
        if (_syncingTheme || sender is not RadioButton { Tag: string id })
        {
            return;
        }

        ViewModel.Theme = id;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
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

    // ======================================================================================
    // Section actions
    // ======================================================================================

    private void OnFocusMinusClick(object sender, RoutedEventArgs e) => ViewModel.NudgeDefaultFocus(-5);

    private void OnFocusPlusClick(object sender, RoutedEventArgs e) => ViewModel.NudgeDefaultFocus(5);

    private void OnChimeMinusClick(object sender, RoutedEventArgs e) => ViewModel.NudgeChimeVolume(-10);

    private void OnChimePlusClick(object sender, RoutedEventArgs e) => ViewModel.NudgeChimeVolume(10);

    private void OnDayEndMinusClick(object sender, RoutedEventArgs e) => ViewModel.NudgeDayEndHour(-1);

    private void OnDayEndPlusClick(object sender, RoutedEventArgs e) => ViewModel.NudgeDayEndHour(1);

    private void OnRolloverMinusClick(object sender, RoutedEventArgs e) => ViewModel.NudgeRolloverHour(-1);

    private void OnRolloverPlusClick(object sender, RoutedEventArgs e) => ViewModel.NudgeRolloverHour(1);

    private void OnOpenGeneralClick(object sender, RoutedEventArgs e) => Navigate("general");

    private void OnOpenWorkspaceClick(object sender, RoutedEventArgs e) => App.Shared?.ShowWorkspaceFromSettings();

    private void OnWrapUpNowClick(object sender, RoutedEventArgs e)
    {
        Close();
        App.Shared?.ShowWrapFromSettings();
    }

    /// <summary>
    /// Paints the start-up switch from Windows' own records rather than from a cached
    /// preference. Task Manager's Startup tab and Settings' Startup page write those same
    /// records, so a copy inside Gungun's settings file could sit there claiming Gungun starts
    /// when Windows has been told not to run it.
    /// </summary>
    private void RefreshStartup()
    {
        _startupNote = StartupRegistration.IsRegistered() && StartupRegistration.IsBlocked()
            ? StartupNote.Blocked
            : StartupNote.None;

        SetStartupSwitch(StartupRegistration.IsEnabled());
        RenderStartupNotice();
    }

    private void OnStartupToggled(object sender, RoutedEventArgs e)
    {
        if (_settingStartupSwitch)
        {
            // Setting IsOn from Windows' state raises this event too: that is a read being
            // painted, not the user asking for something.
            return;
        }

        var wanted = StartupSwitch.IsOn;
        if (StartupRegistration.TrySet(wanted))
        {
            _startupNote = StartupNote.None;
        }
        else
        {
            // A policy, or a key nobody may write, can refuse the write. Say so and put the
            // switch back rather than leaving a toggle that lies about what is stored.
            _startupNote = StartupNote.Failed;
            SetStartupSwitch(!wanted);
        }

        RenderStartupNotice();
    }

    private void SetStartupSwitch(bool on)
    {
        _settingStartupSwitch = true;
        try
        {
            StartupSwitch.IsOn = on;
        }
        finally
        {
            _settingStartupSwitch = false;
        }
    }

    /// <summary>Paints the window fill for the current theme.</summary>
    private void PaintChrome() => Root.Background = ThemeBrushes.Themed(Root, "SettingsWindowBrush");

    private void RenderStartupNotice()
    {
        StartupNotice.Text = _startupNote switch
        {
            StartupNote.Blocked => Loc.T(
                "settingswindow.windows-has-this-switched-off",
                "Windows has this switched off in Startup apps. Switching it on here lifts that block."),
            StartupNote.Failed => Loc.T(
                "settingswindow.windows-would-not-save-the-startup",
                "Windows would not save the start-up entry. Try again, or add Gungun in Startup apps."),
            _ => string.Empty,
        };

        StartupNotice.Visibility =
            _startupNote == StartupNote.None ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>What the start-up card has to add beyond the switch itself.</summary>
    private enum StartupNote
    {
        /// <summary>Nothing: the switch says the whole of it.</summary>
        None,

        /// <summary>An entry exists but Task Manager or Settings has switched it off.</summary>
        Blocked,

        /// <summary>Windows refused the write outright.</summary>
        Failed,
    }

    /// <summary>
    /// Arms chord capture: the next non-modifier key becomes the open gesture. The registration
    /// itself belongs to the shell, which owns the hotkey, so this asks it and reports its answer.
    /// </summary>
    private void OnShortcutClick(object sender, RoutedEventArgs e)
    {
        if (_capturingShortcut)
        {
            CancelShortcutCapture();
            return;
        }

        _capturingShortcut = true;
        _windowModifiers = 0;
        ViewModel.BeginShortcutCapture();
        ShortcutHint.Text = Loc.T("settingswindow.shortcut-press-keys", "Press the keys you want. Esc cancels.");

        if (!_capture.Start())
        {
            // No hook means no chord can arrive: an armed recorder that hears nothing is worse than
            // a refusal, because the last shortcut is still in place either way.
            FailShortcutCapture("The shortcut recorder could not start. Try again, or keep the current chord.");
        }
    }

    /// <summary>
    /// The fallback for a hook Windows accepted but never calls. Only runs while the recorder is
    /// armed, and leaves a press alone when the hook has already delivered that same key.
    /// </summary>
    private void OnWindowKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (!_capturingShortcut)
        {
            return;
        }

        var key = (uint)e.Key;

        // Followed before the hook is consulted, and from the window's own key events the way the
        // hook follows them from its stream: the asynchronous key state can still read idle while a
        // fast chord is in flight, and a modifier on its own is never a chord.
        var modifier = KeyboardCaptureService.ModifierFor((int)key);
        if (modifier != 0)
        {
            _windowModifiers |= modifier;
            return;
        }

        if (key == 0 || _capture.Heard(key))
        {
            return;
        }

        AppLogger.Log("The shortcut capture hook was silent; the settings window took the chord instead.");
        e.Handled = true;
        OnShortcutKeyPressed(
            this,
            new KeyboardCaptureService.CapturedKey(key, _windowModifiers | KeyboardCaptureService.ReadModifiers()));
    }

    private void OnWindowKeyUp(object sender, KeyRoutedEventArgs e)
    {
        _windowModifiers &= ~KeyboardCaptureService.ModifierFor((int)e.Key);
    }

    private void OnShortcutKeyPressed(object? sender, KeyboardCaptureService.CapturedKey captured)
    {
        if (!_capturingShortcut)
        {
            return;
        }

        if (captured.Key == NativeMethods.VK_ESCAPE)
        {
            CancelShortcutCapture();
            return;
        }

        if (GlobalHotKeyService.IsModifierKey(captured.Key))
        {
            return;
        }

        if (captured.Modifiers == 0)
        {
            FailShortcutCapture("A shortcut needs Ctrl, Alt, Shift or Win.");
            return;
        }

        var name = GlobalHotKeyService.Describe(captured.Modifiers, captured.Key);
        var failure = _trySetShortcut(captured.Modifiers, captured.Key);
        if (failure is not null)
        {
            FailShortcutCapture(failure);
            return;
        }

        // The shell logs the registration; this side only reports the result where it was asked for.
        FinishShortcutCapture();
        ShortcutHint.Text = Loc.T(
            "settingswindow.shortcut-captured",
            "{name} now opens and closes the notch.",
            new { name });
    }

    private void FinishShortcutCapture()
    {
        _capturingShortcut = false;
        _capture.Stop();
        ViewModel.EndShortcutCapture();
    }

    private void CancelShortcutCapture()
    {
        if (!_capturingShortcut)
        {
            return;
        }

        FinishShortcutCapture();
        ShortcutHint.Text = Loc.T("settingswindow.shortcut-press-chord", "Press the chord you want. It has to include Ctrl, Alt, Shift or Win.");
        AppLogger.Log("Shortcut change cancelled.");
    }

    /// <summary>A refused chord leaves the previous one in place, so there is never no way in.</summary>
    private void FailShortcutCapture(string message)
    {
        FinishShortcutCapture();
        ShortcutHint.Text = message;
    }

    private void OnOpenClipsClick(object sender, RoutedEventArgs e) => App.Shared?.ShowClipsFromSettings();

    // ======================================================================================
    // Cloud Sync (encrypted backup into a folder the user picks)
    // ======================================================================================

    /// <summary>Draws the chosen folder, the detected sync folders, and the last backup state.</summary>
    private bool _renderingSync;

    private void RenderSync()
    {
        _renderingSync = true;
        var folder = ViewModel.Settings.BackupFolder;
        SyncFolderText.Text = string.IsNullOrWhiteSpace(folder)
            ? Loc.T("settingswindow.no-folder-chosen", "No folder chosen")
            : folder;

        SyncSuggestions.Children.Clear();
        foreach (var (provider, path) in CloudBackup.SuggestedFolders())
        {
            if (string.Equals(path, folder, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var button = new Button
            {
                Content = Loc.T("settingswindow.use-detected-folder", "Use {provider}", new { provider }),
                Tag = path,
                HorizontalAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(10, 5, 10, 5),
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(0),
                Background = ThemeBrushes.Themed(Root, "SettingsRowBrush"),
                Foreground = ThemeBrushes.Themed(Root, "SettingsInkBrush"),
                FontSize = Token("FontSizeAuxLabel"),
            };
            ToolTipService.SetToolTip(button, path);
            button.Click += OnUseDetectedBackupFolderClick;
            SyncSuggestions.Children.Add(button);
        }

        if (string.IsNullOrEmpty(SyncStatus.Text))
        {
            RefreshCloudSyncStatus();
        }

        SyncOnStartToggle.IsOn = ViewModel.Settings.AutoSyncOnStart;
        BackupOnExitToggle.IsOn = ViewModel.Settings.AutoBackupOnExit;
        SyncRememberPassphrase.IsChecked = SyncPassphraseStore.HasPassphrase;
        RenderSyncConflicts();
        _renderingSync = false;
    }

    /// <summary>Updates the visible last-sync time and last error from the saved settings.</summary>
    internal void RefreshCloudSyncStatus()
    {
        var exitMessage = BackupAutomation.ExitNoticeMessage(
            ViewModel.Settings,
            (key, english, values) => Loc.T(key, english, values));
        if (!string.IsNullOrEmpty(exitMessage))
        {
            SyncStatus.Text = exitMessage;
            return;
        }

        var lines = new List<string>();
        var last = ViewModel.Settings.LastSyncUtc;
        lines.Add(last is { } stamp
            ? Loc.T(
                "settingswindow.last-sync",
                "Last sync: {time}",
                new { time = Dates.When(DateShape.Time, stamp.ToLocalTime()) })
            : Loc.T("settingswindow.no-sync-yet", "No sync yet."));
        if (!string.IsNullOrWhiteSpace(ViewModel.Settings.LastSyncError))
        {
            lines.Add(Loc.T(
                "settingswindow.last-sync-failed",
                "Last sync failed: {reason}",
                new { reason = ViewModel.Settings.LastSyncError }));
        }

        SyncStatus.Text = string.Join(Environment.NewLine, lines);
    }

    /// <summary>Draws the unresolved conflicts from the last sync, each with a choice of copy.</summary>
    internal void RenderSyncConflicts()
    {
        SyncConflictsList.Children.Clear();
        var key = DatabaseEncryption.TryLoadKey();
        if (key is null)
        {
            SyncConflictsPanel.Visibility = Visibility.Collapsed;
            return;
        }

        var databasePath = System.IO.Path.Combine(ViewModel.DataFolderPath, CloudBackup.DatabaseFileName);
        var conflicts = CloudBackup.GetConflicts(databasePath, key);
        if (conflicts.Count == 0)
        {
            SyncConflictsPanel.Visibility = Visibility.Collapsed;
            return;
        }

        SyncConflictsPanel.Visibility = Visibility.Visible;
        foreach (var conflict in conflicts)
        {
            var localText = conflict.LocalDeleted
                ? Loc.T("settingswindow.sync-conflict-deleted", "Deleted")
                : string.IsNullOrWhiteSpace(conflict.LocalSummary)
                    ? Loc.T("settingswindow.sync-conflict-changed", "Changed")
                    : CloudBackup.LocalizeColumnSummary(conflict.LocalSummary);
            var remoteText = conflict.RemoteDeleted
                ? Loc.T("settingswindow.sync-conflict-deleted", "Deleted")
                : string.IsNullOrWhiteSpace(conflict.RemoteSummary)
                    ? Loc.T("settingswindow.sync-conflict-changed", "Changed")
                    : CloudBackup.LocalizeColumnSummary(conflict.RemoteSummary);

            var panel = new StackPanel { Spacing = 4 };
            panel.Children.Add(new TextBlock
            {
                // l10n-ignore: punctuation joining a localized label and an id
                Text = $"{EntityLabel(conflict.Entity)} · {conflict.EntityId}",
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap,
            });
            panel.Children.Add(new TextBlock
            {
                // l10n-ignore: punctuation joining localized halves
                Text = $"{Loc.T("settingswindow.sync-conflict-this-pc", "This PC")}: {localText}",
                TextWrapping = TextWrapping.Wrap,
            });
            panel.Children.Add(new TextBlock
            {
                // l10n-ignore: punctuation joining localized halves
                Text = $"{Loc.T("settingswindow.sync-conflict-other-device", "Other device")}: {remoteText}",
                TextWrapping = TextWrapping.Wrap,
            });

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            var keep = new Button
            {
                Content = Loc.T("settingswindow.sync-conflict-keep-this-pc", "Keep this PC"),
                Tag = conflict.Id,
                Padding = new Thickness(10, 5, 10, 5),
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(0),
                Background = ThemeBrushes.Themed(Root, "SettingsAccentBrush"),
                Foreground = new SolidColorBrush(Microsoft.UI.Colors.White),
                FontSize = Token("FontSizeAuxLabel"),
            };
            keep.Click += OnKeepLocalConflictClick;
            var use = new Button
            {
                Content = Loc.T("settingswindow.sync-conflict-use-other", "Use other device"),
                Tag = conflict.Id,
                Padding = new Thickness(10, 5, 10, 5),
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(0),
                Background = ThemeBrushes.Themed(Root, "SettingsRowBrush"),
                Foreground = ThemeBrushes.Themed(Root, "SettingsInkBrush"),
                FontSize = Token("FontSizeAuxLabel"),
            };
            use.Click += OnUseRemoteConflictClick;
            buttons.Children.Add(keep);
            buttons.Children.Add(use);
            panel.Children.Add(buttons);

            SyncConflictsList.Children.Add(new Border
            {
                Background = ThemeBrushes.Themed(Root, "SettingsRowBrush"),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10),
                Child = panel,
            });
        }
    }

    private static string EntityLabel(string entity) => entity switch
    {
        SyncLog.Task => Loc.T("mainwindow.tasks", "Tasks"),
        SyncLog.Category => Loc.T("settingswindow.categories", "Categories"),
        SyncLog.Focus => Loc.T("workspace.focus-session", "Focus session"),
        SyncLog.Journal => Loc.T("settingswindow.sync-conflict-journal", "Journal"),
        SyncLog.Note => Loc.T("settingswindow.sync-conflict-note", "Note"),
        SyncLog.Layout => Loc.T("settingswindow.sync-conflict-layout", "Card layout"),
        SyncLog.Preference => Loc.T("settingswindow.sync-conflict-preferences", "App preferences"),
        _ => entity,
    };

    private async void OnKeepLocalConflictClick(object sender, RoutedEventArgs e) =>
        await ResolveConflictAsync(sender, keepLocal: true);

    private async void OnUseRemoteConflictClick(object sender, RoutedEventArgs e) =>
        await ResolveConflictAsync(sender, keepLocal: false);

    private async Task ResolveConflictAsync(object sender, bool keepLocal)
    {
        if (sender is not Button { Tag: long conflictId })
        {
            return;
        }

        var key = DatabaseEncryption.TryLoadKey();
        if (key is null)
        {
            SyncStatus.Text = Loc.T("settingswindow.backup-key-missing", "Gungun could not read its local database key.");
            return;
        }

        var databasePath = System.IO.Path.Combine(ViewModel.DataFolderPath, CloudBackup.DatabaseFileName);
        var resolved = await Task.Run(() => CloudBackup.ResolveConflict(databasePath, key, conflictId, keepLocal));
        if (!resolved)
        {
            SyncStatus.Text = Loc.T(
                "settingswindow.sync-conflict-resolve-failed",
                "The conflict could not be resolved.");
            return;
        }

        await ViewModel.InitializeAsync();
        SyncStatus.Text = Loc.T(
            "settingswindow.sync-conflict-resolved",
            "Conflict resolved. Run Sync now to share the result.");
        RenderSyncConflicts();
    }

    private void SetBackupFolder(string folder)
    {
        ViewModel.Settings.BackupFolder = folder.Trim();
        ViewModel.SaveSettings();
        SyncStatus.Text = string.Empty;
        RenderSync();
    }

    private void OnUseDetectedBackupFolderClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string path })
        {
            SetBackupFolder(path);
        }
    }

    private async void OnChooseBackupFolderClick(object sender, RoutedEventArgs e)
    {
        try
        {
            var picker = new FolderPicker { SuggestedStartLocation = PickerLocationId.DocumentsLibrary };
            picker.FileTypeFilter.Add("*");
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));
            var folder = await picker.PickSingleFolderAsync();
            if (folder is not null)
            {
                SetBackupFolder(folder.Path);
            }
        }
        catch (Exception ex)
        {
            AppLogger.Log("The backup folder could not be chosen", ex);
            SyncStatus.Text = Loc.T(
                "settingswindow.choose-folder-failed",
                "The folder could not be chosen: {reason}",
                new { reason = ex.Message });
        }
    }

    private async void OnSyncNowClick(object sender, RoutedEventArgs e)
    {
        var folder = ViewModel.Settings.BackupFolder;
        if (string.IsNullOrWhiteSpace(folder))
        {
            SyncStatus.Text = Loc.T("settingswindow.backup-needs-folder", "Choose a backup folder first.");
            return;
        }

        var passphrase = SyncPassphrase.Password;
        switch (BackupAutomation.CheckPassphrase(passphrase, SyncPassphraseConfirm.Password))
        {
            case PassphraseCheck.Missing:
                SyncStatus.Text = Loc.T("settingswindow.backup-needs-passphrase", "Type a passphrase of at least 8 characters.");
                return;
            case PassphraseCheck.Mismatch:
                SyncStatus.Text = Loc.T("settingswindow.backup-passphrase-mismatch", "The passphrases do not match.");
                return;
        }

        var key = DatabaseEncryption.TryLoadKey();
        if (key is null)
        {
            SyncStatus.Text = Loc.T("settingswindow.backup-key-missing", "Gungun could not read its local database key.");
            return;
        }

        await BackupAutomation.SyncLock.WaitAsync();
        try
        {
            var databasePath = System.IO.Path.Combine(ViewModel.DataFolderPath, CloudBackup.DatabaseFileName);
            var result = await Task.Run(() => CloudBackup.Sync(databasePath, key, folder, passphrase));
            if (result.HasConflicts)
            {
                BackupAutomation.RecordSyncResult(ViewModel.Settings, result);
                ViewModel.SaveSyncStatus();
                RenderSyncConflicts();
                SyncStatus.Text = BackupAutomation.ConflictNotice(result.Conflicts);
                return;
            }

            if (!result.Success)
            {
                BackupAutomation.RecordSyncResult(ViewModel.Settings, result);
                ViewModel.SaveSyncStatus();
                SyncStatus.Text = Loc.T(
                    "settingswindow.sync-failed",
                    "Could not sync: {reason}",
                    new { reason = result.Error });
                return;
            }

            // The merge may have added rows from the other device; reload the workspace so
            // the lists behind Settings show them.
            await ViewModel.InitializeAsync();
            RenderSyncConflicts();

            var now = DateTime.UtcNow;
            if (SyncRememberPassphrase.IsChecked == true)
            {
                if (!SyncPassphraseStore.Save(passphrase))
                {
                    SyncStatus.Text = Loc.T(
                        "settingswindow.sync-failed",
                        "Could not sync: {reason}",
                        new { reason = "Could not save the remembered sync passphrase on this PC." });
                }
            }
            else
            {
                SyncPassphraseStore.Clear();
            }

            BackupAutomation.RecordSyncResult(ViewModel.Settings, result, now);
            ViewModel.SaveSyncStatus();
            SyncPassphrase.Password = string.Empty;
            SyncPassphraseConfirm.Password = string.Empty;
            SyncStatus.Text = Loc.T(
                "settingswindow.sync-done",
                "Synced {time}.",
                new { time = Dates.When(DateShape.Time, now.ToLocalTime()) });
        }
        catch (Exception ex)
        {
            AppLogger.Log("Shared-folder sync failed", ex);
            BackupAutomation.RecordSyncResult(ViewModel.Settings, BackupResult.Fail(ex.Message));
            ViewModel.SaveSyncStatus();
            SyncStatus.Text = Loc.T(
                "settingswindow.sync-failed",
                "Could not sync: {reason}",
                new { reason = ex.Message });
        }
        finally
        {
            BackupAutomation.SyncLock.Release();
        }
    }

    private async void OnChangePassphraseClick(object sender, RoutedEventArgs e)
    {
        var folder = ViewModel.Settings.BackupFolder;
        if (string.IsNullOrWhiteSpace(folder))
        {
            SyncStatus.Text = Loc.T("settingswindow.backup-needs-folder", "Choose a backup folder first.");
            return;
        }

        var oldBox = new PasswordBox
        {
            PlaceholderText = Loc.T("settingswindow.current-passphrase", "Current passphrase"),
        };
        var newBox = new PasswordBox
        {
            PlaceholderText = Loc.T("settingswindow.new-passphrase", "New passphrase"),
        };
        var confirmBox = new PasswordBox
        {
            PlaceholderText = Loc.T("settingswindow.backup-passphrase-confirm", "Confirm passphrase"),
        };

        var panel = new StackPanel { Spacing = 10 };
        panel.Children.Add(new TextBlock
        {
            Text = Loc.T(
                "settingswindow.change-passphrase-hint",
                "This re-encrypts the shared backup file. Other devices must enter the new passphrase."),
            TextWrapping = TextWrapping.Wrap,
        });
        panel.Children.Add(new TextBlock
        {
            Text = Loc.T("settingswindow.current-passphrase", "Current passphrase"),
        });
        panel.Children.Add(oldBox);
        panel.Children.Add(new TextBlock
        {
            Text = Loc.T("settingswindow.new-passphrase", "New passphrase"),
        });
        panel.Children.Add(newBox);
        panel.Children.Add(new TextBlock
        {
            Text = Loc.T("settingswindow.backup-passphrase-confirm", "Confirm passphrase"),
        });
        panel.Children.Add(confirmBox);
        panel.Children.Add(new TextBlock
        {
            Text = Loc.T(
                "settingswindow.backup-passphrase-hint",
                "At least 8 characters. You need it to restore; Gungun cannot recover it."),
            TextWrapping = TextWrapping.Wrap,
        });

        var dialog = new ContentDialog
        {
            XamlRoot = Content.XamlRoot,
            Title = Loc.T("settingswindow.change-passphrase", "Change passphrase"),
            Content = panel,
            PrimaryButtonText = Loc.T("settingswindow.change-passphrase", "Change passphrase"),
            CloseButtonText = Loc.T("common.cancel", "Cancel"),
            DefaultButton = ContentDialogButton.Close,
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return;
        }

        var oldPassphrase = oldBox.Password;
        if (string.IsNullOrWhiteSpace(oldPassphrase))
        {
            SyncStatus.Text = Loc.T("settingswindow.change-passphrase-needs-old", "Type the current passphrase.");
            return;
        }

        var newPassphrase = newBox.Password;
        switch (BackupAutomation.CheckPassphrase(newPassphrase, confirmBox.Password))
        {
            case PassphraseCheck.Missing:
                SyncStatus.Text = Loc.T("settingswindow.backup-needs-passphrase", "Type a passphrase of at least 8 characters.");
                return;
            case PassphraseCheck.Mismatch:
                SyncStatus.Text = Loc.T("settingswindow.backup-passphrase-mismatch", "The passphrases do not match.");
                return;
        }

        try
        {
            var result = await Task.Run(() => CloudBackup.ChangePassphrase(folder, oldPassphrase, newPassphrase));
            if (!result.Success)
            {
                SyncStatus.Text = Loc.T(
                    "settingswindow.change-passphrase-failed",
                    "Could not change the passphrase: {reason}",
                    new { reason = result.Error });
                return;
            }

            if (SyncRememberPassphrase.IsChecked == true || SyncPassphraseStore.HasPassphrase)
            {
                if (!SyncPassphraseStore.Save(newPassphrase))
                {
                    SyncStatus.Text = Loc.T(
                        "settingswindow.change-passphrase-save-failed",
                        "The shared backup was re-encrypted, but the saved passphrase could not be updated. Type the new passphrase and run Sync now.");
                    return;
                }
            }

            SyncPassphrase.Password = string.Empty;
            SyncPassphraseConfirm.Password = string.Empty;
            SyncStatus.Text = Loc.T(
                "settingswindow.change-passphrase-done",
                "Passphrase changed. Other devices must enter the new passphrase.");
        }
        catch (Exception ex)
        {
            AppLogger.Log("The passphrase could not be changed", ex);
            SyncStatus.Text = Loc.T(
                "settingswindow.change-passphrase-failed",
                "Could not change the passphrase: {reason}",
                new { reason = ex.Message });
        }
    }

    private void OnSyncOnStartToggled(object sender, RoutedEventArgs e)
    {
        if (_renderingSync)
        {
            return;
        }

        ViewModel.Settings.AutoSyncOnStart = SyncOnStartToggle.IsOn;
        ViewModel.SaveSettings();
    }

    private void OnBackupOnExitToggled(object sender, RoutedEventArgs e)
    {
        if (_renderingSync)
        {
            return;
        }

        ViewModel.Settings.AutoBackupOnExit = BackupOnExitToggle.IsOn;
        ViewModel.SaveSettings();
        if (BackupOnExitToggle.IsOn
            && !BackupAutomation.CanBackUpOnExit(ViewModel.Settings, SyncPassphraseStore.Load()))
        {
            SyncStatus.Text = Loc.T(
                "settingswindow.backup-exit-needs-setup",
                "Automatic backup on exit needs a backup folder and a remembered passphrase.");
        }
    }

    private void OnSyncRememberUnchecked(object sender, RoutedEventArgs e)
    {
        SyncPassphraseStore.Clear();
        if (ViewModel.Settings.AutoBackupOnExit)
        {
            SyncStatus.Text = Loc.T(
                "settingswindow.backup-exit-needs-setup",
                "Automatic backup on exit needs a backup folder and a remembered passphrase.");
        }
    }

    private async void OnRestoreBackupClick(object sender, RoutedEventArgs e)
    {
        string? backupPath;
        try
        {
            var picker = new FileOpenPicker();
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));
            picker.FileTypeFilter.Add(".gcbackup");
            var file = await picker.PickSingleFileAsync();
            backupPath = file?.Path;
        }
        catch (Exception ex)
        {
            AppLogger.Log("The backup file could not be chosen", ex);
            return;
        }

        if (string.IsNullOrEmpty(backupPath))
        {
            return;
        }

        var passBox = new PasswordBox
        {
            PlaceholderText = Loc.T("settingswindow.backup-passphrase", "Passphrase"),
        };
        var panel = new StackPanel { Spacing = 10 };
        panel.Children.Add(new TextBlock
        {
            Text = Loc.T(
                "settingswindow.restore-confirm",
                "This replaces all Gungun data with the backup. Gungun closes after the restore."),
            TextWrapping = TextWrapping.Wrap,
        });
        panel.Children.Add(passBox);

        var dialog = new ContentDialog
        {
            XamlRoot = Content.XamlRoot,
            Title = Loc.T("settingswindow.restore-title", "Restore from backup?"),
            Content = panel,
            PrimaryButtonText = Loc.T("settingswindow.restore-from-backup", "Restore from backup"),
            CloseButtonText = Loc.T("common.cancel", "Cancel"),
            DefaultButton = ContentDialogButton.Close,
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return;
        }

        var passphrase = passBox.Password;
        if (string.IsNullOrWhiteSpace(passphrase))
        {
            SyncStatus.Text = Loc.T("settingswindow.restore-needs-passphrase", "Type the passphrase for this backup.");
            return;
        }

        var key = DatabaseEncryption.TryLoadKey();
        if (key is null)
        {
            SyncStatus.Text = Loc.T("settingswindow.backup-key-missing", "Gungun could not read its local database key.");
            return;
        }

        try
        {
            ViewModel.FlushNoteOnExit();
            ViewModel.CheckpointDatabase();
            var databasePath = System.IO.Path.Combine(ViewModel.DataFolderPath, CloudBackup.DatabaseFileName);
            var result = await Task.Run(() => CloudBackup.Restore(backupPath, passphrase, databasePath, key));
            if (!result.Success)
            {
                SyncStatus.Text = Loc.T(
                    "settingswindow.restore-failed",
                    "The backup could not be restored: {reason}",
                    new { reason = result.Error });
                return;
            }
        }
        catch (Exception ex)
        {
            AppLogger.Log("Backup restore failed", ex);
            SyncStatus.Text = Loc.T(
                "settingswindow.restore-failed",
                "The backup could not be restored: {reason}",
                new { reason = ex.Message });
            return;
        }

        var done = new ContentDialog
        {
            XamlRoot = Content.XamlRoot,
            Title = Loc.T("settingswindow.restore-title", "Restore from backup?"),
            Content = Loc.T(
                "settingswindow.restore-done",
                "Backup restored. Gungun will close now. Open it again to use the restored data."),
            CloseButtonText = Loc.T("common.close", "Close"),
            DefaultButton = ContentDialogButton.Close,
        };
        await done.ShowAsync();
        App.Shared?.ExitAfterRestore();
    }

    private void OnClosed(object sender, WindowEventArgs args) => ViewModel.PropertyChanged -= OnViewModelPropertyChanged;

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

    private void OnOpenReleasesClick(object sender, RoutedEventArgs e) => OpenShellTarget(ReleasesUrl);

    /// <summary>Replays the welcome tour; the tour window opens over the workspace after Settings closes.</summary>
    private void OnShowTourClick(object sender, RoutedEventArgs e)
    {
        _showTour();
        Close();
    }

    /// <summary>
    /// The About card's Ko-fi link. It reads the same constant as the Support page, so the two
    /// can never point at different campaigns.
    /// </summary>
    private void OnOpenKofiClick(object sender, RoutedEventArgs e) => OpenShellTarget(SupportCopy.KofiUrl);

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
        BuildThemeChoices();
    }

    /// <summary>A missing Settings page or a locked-down shell must not take the window down.</summary>
    private static void OpenShellTarget(string file, string? arguments = null)
    {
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
