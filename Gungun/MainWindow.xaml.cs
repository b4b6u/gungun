using System.Diagnostics;
using Gungun.Data;
using Gungun.Hooks;
using Gungun.Interop;
using Gungun.Services;
using Gungun.Services.Backup;
using Gungun.Services.Displays;
using Gungun.Services.Notifications;
using Gungun.Services.Updates;
using Gungun.Controls;
using Gungun.Services.Calendar;
using Gungun.Services.Layout;
using Gungun.Services.Tasks;
using Gungun.Services.Dictation;
using Gungun.Services.Hardware;
using Gungun.Services.Insights;
using Gungun.Services.Media;
using Gungun.Services.Privacy;
using Gungun.Settings;
using Gungun.Pro.Clips;
using Gungun.Pro.Nlp;
using Gungun.Pro.Shelf;
using Gungun.Pro.Tray;
using Gungun.ViewModels;
using Gungun.Windows;
using Microsoft.UI;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Windows.Graphics;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.Storage.Streams;
using VirtualKey = Windows.System.VirtualKey;
using Windows.UI;
using Windows.UI.Core;
using WinRT.Interop;
using Gungun.Localization;

namespace Gungun;

/// <summary>
/// The overlay host. Owns the hidden→pill→workspace state machine, the Win32 plumbing that keeps
/// the window non-activating and top-anchored, and the glue between the workspace view model and
/// the XAML storyboards.
/// </summary>
public sealed partial class MainWindow : Window, IDisposable
{
    private const double ExpandedWidth = 1000;
    private const double ExpandedHeight = 340;
    private const double WorkspaceContentHeight = 364;

    /// <summary>
    /// Everything the shell adds around its content: the top bar's 34 DIP plus the padding. Fixed
    /// on purpose - deriving it from the content height meant that a taller workspace was drawn
    /// inside a shell that never grew, which clipped the add-task row clean off the card.
    /// </summary>
    private const double ShellChrome = ExpandedHeight - 320;
    private const double InsightsContentHeight = 430;
    private const double WeekContentHeight = 460;
    private const double ClipsContentHeight = 320;

    /// <summary>How tall the drop strip is on screen, in DIP: deep enough to aim at, shallow enough to miss.</summary>
    private const double ShelfBandHeight = 54;
    private readonly Dictionary<string, CardResizer> _resizers = new(StringComparer.Ordinal);

    private DateStripView? _dateStrip;
    private MediaSessionService? _media;
    private PrivacyMonitor? _privacy;
    private PrivacyIndicators? _privacyLamps;
    private TouchpadEdgeSlideService? _edgeSlide;
    private HardwareLevelMessenger? _levels;
    private NotchHitTest? _hitTest;
    private HardwareHudPill? _hardwareHud;
    private HardwareHudWindow? _hudWindow;

    /// <summary>How much taller the workspace tab has to be than its default, because of resizing.</summary>
    private double _workspaceExtraHeight;

    // The last size and bottom radius asked for, so the silhouette can be reshaped before the
    // window has finished resizing.
    private double _shellWidth = PillWidth;
    private double _shellHeight = PillHeight;
    private double _shellRadius = PillCornerRadius;

    private const double PillWidth = 200;
    private const double PillHeight = 30;

    /// <summary>Focus-expiry tray: a compact strip that drops down when a session runs out.</summary>
    private const double TrayWidth = 560;
    private const double TrayHeight = 92;

    /// <summary>How far down the shell the header's darkening wash reaches.</summary>
    private const double HeaderScrimHeight = 72;

    /// <summary>The pill's bottom corner radius; the silhouette uses it while the shell is folded.</summary>
    private const double PillCornerRadius = 15;

    /// <summary>The reminder and shelf trays' bottom corner radius.</summary>
    private const double TrayCornerRadius = 12;

    /// <summary>The shelf's own bounds: never a sliver, never the whole screen.</summary>
    private const double ShelfTrayMinHeight = 168;
    private const double ShelfTrayMaxHeight = 420;

    /// <summary>Top-edge hover band, 240x6 DIP scaled to physical pixels.</summary>
    private const double TriggerZoneWidth = 240;
    private const double TriggerZoneHeight = 6;

    private enum OverlayState
    {
        Hidden,
        Collapsed,
        Expanded,
    }

    /// <summary>Which pair of actions the shared tray is showing.</summary>
    private enum TrayMode
    {
        Focus,
        Reminder,
    }

    private readonly WorkspaceRepository _repository = new();
    private readonly LinkedCalendarService _calendar = new();
    private readonly FocusTimerService _timer;
    private readonly ReminderScheduler _reminders;
    private readonly CompletionChime _chime = new();
    private readonly SpeechDictationService _dictation;

    private readonly IntPtr _hwnd;
    private readonly WindowId _windowId;
    private readonly AppWindow _appWindow;
    private readonly OverlayWindowController _overlay;
    private readonly WindowGeometryService _geometry;
    private readonly DisplayHandoffService _displays;
    private Gungun.Pro.Mcp.McpServer? _mcp;
    private bool _hiddenForFullscreen;
    private readonly FocusGate _focusGate;
    private readonly WindowMessageRouter _router;
    private readonly GlobalHotKeyService _hotKeys;
    private readonly PointerProbeService _pointerProbe;
    private readonly DispatcherQueueTimer _collapseTimer;
    private readonly DispatcherQueueTimer _agendaTimer;
    private readonly DispatcherQueueTimer _syncTimer;
    private readonly DispatcherQueueTimer _wrapPromptTimer;
    private bool _autoSyncRunning;

    /// <summary>
    /// True while the end-of-day sheet is up because the clock offered it. An automatic sheet has
    /// no pointer in it, so the usual "pointer left the notch" rule would fold it away a second
    /// after it appeared; it stays until the sheet is dismissed or another tab is chosen.
    /// </summary>
    private bool _wrapPromptOpen;
    private readonly DispatcherQueue _dispatcher;

    private SettingsWindow? _settingsWindow;
    private OnboardingWindow? _onboardingWindow;
    private WhatsNewWindow? _whatsNewWindow;
    private readonly TaskNotificationService _notifications = new();
    private TaskReminderService? _taskReminders;
    private WeekView? _weekView;
    private ClipsView? _clipsView;
    private ShelfView? _shelfView;
    private bool _shelfTrayVisible;
    private OverlayState _shelfReturnState = OverlayState.Expanded;
    private DispatcherQueueTimer? _shelfHideTimer;
    private DispatcherQueueTimer? _hoverHoldTimer;
    private bool _shelfLoaded;
    private ShelfEdgeWindow? _shelfWindow;
    private WrapView? _wrapView;
    private ClipboardWatcher? _clipWatcher;
    private ClipOcrService? _clipOcr;
    private TrayIcon? _tray;
    private ClipToastWindow? _clipToast;

    /// <summary>Clipboard history lives as long as the overlay does, whether or not a board is open.</summary>
    private readonly ClipStore _clips = new();

    /// <summary>The shelf is a place to put things down, so it outlives every view that shows it.</summary>
    private readonly ShelfStore _shelf = new();
    private OverlayState _state = OverlayState.Hidden;
    private OverlayMode _modeBeforeFullscreen = OverlayMode.Hidden;
    private DispatcherQueueTimer? _fullscreenWatchdog;
    private bool _loadingNote;
    private bool _disposed;
    private bool _exitBackupRan;

    /// <summary>True while the expiry tray occupies the window instead of the pill/workspace.</summary>
    private bool _trayVisible;

    /// <summary>The state the tray interrupted, so dismissing it restores the right surface.</summary>
    private OverlayState _trayReturnState = OverlayState.Collapsed;

    private TrayMode _trayMode = TrayMode.Focus;

    private ReminderScheduler.Reminder? _activeReminder;

    public MainWindow()
    {
        var dispatcher = DispatcherQueue.GetForCurrentThread()
            ?? throw new InvalidOperationException("Gungun must be created on the UI thread.");
        _dispatcher = dispatcher;

        // Before the XAML island exists: the redirection bitmap is allocated when it is first laid
        // out, and a flag set after that leaves it in place. See WindowTransparency.
        _hwnd = WindowNative.GetWindowHandle(this);
        WindowTransparency.Hide(_hwnd);
        WindowTransparency.Apply(_hwnd);
        _dictation = new SpeechDictationService(dispatcher);

        _timer = new FocusTimerService(dispatcher);
        // Expiry is handled here rather than in the view model because it depends on overlay
        // state; the chime itself is gated by the Completion sound switch.
        _timer.SessionCompleted += OnFocusTimerExpired;
        _reminders = new ReminderScheduler(dispatcher);
        _reminders.Due += OnReminderDue;
        ViewModel = new WorkspaceViewModel(_repository, _calendar, _reminders, _timer, dispatcher);
        ViewModel.HoverToOpenChanged += OnHoverToOpenChanged;
        ViewModel.ShowPillChanged += OnShowPillChanged;

        InitializeComponent();

        // The shell's own silhouette decides what is on screen, so the backdrop paints nothing at
        // all: the bites beside the two ears and the margins beside a folded pill are holes, and the
        // desktop shows through them. An acrylic or mica backdrop is a blur over the whole window
        // rectangle, which is exactly the box the silhouette replaces. What fills the surface is the
        // tint and the liquid layers, which stay as opaque or as clear as the settings ask.
        try
        {
            SystemBackdrop = new TransparentBackdrop();
        }
        catch (Exception ex)
        {
            AppLogger.Log("The transparent backdrop could not be attached; the ears will sit on black", ex);
        }

        // The backdrop controller rewrites GWL_EXSTYLE when it connects, so the alpha path is
        // re-established after it rather than only before it.
        WindowTransparency.Apply(_hwnd);

        // Windows' own accessibility switches first: whether transparency is welcome and whether
        // motion is welcome decide what Apply is allowed to paint.
        SystemAppearanceService.Attach(dispatcher);
        SystemAppearanceService.Changed += OnSystemAppearanceChanged;

        AppearanceService.Register(Root);
        AppearanceService.Apply(ViewModel.Settings);
        AppearanceService.Changed += OnAppearanceChanged;
        ApplyGlassEdge();

        AttachCardResizers();
        AttachDateStrip();
        AttachMediaSession();
        AttachPrivacyMonitor();
        AttachTouchpadEdge();
        ViewModel.Timer.PropertyChanged += OnTimerPropertyChanged;
        RenderTimerDots();

        _hitTest = new NotchHitTest(_hwnd);
        _windowId = Win32Interop.GetWindowIdFromWindow(_hwnd);
        _appWindow = AppWindow.GetFromWindowId(_windowId);

        // Chrome, taskbar/switcher visibility, always-on-top, rounded corners.
        _overlay = new OverlayWindowController(_appWindow, _hwnd);
        _overlay.Configure();

        // Configure() sets the presenter, which rewrites GWL_EXSTYLE and drops the alpha path, so the
        // re-apply belongs here, after the last thing that rewrites the style. The silhouette is
        // drawn, not framed: with the backdrop cleared and the glass extended into the client area,
        // everything the XAML leaves unpainted is the desktop, including the bites beside the ears.
        WindowTransparency.Apply(_hwnd);

        // Clarity and card transparency live in the brushes, never in the window: the acrylic
        // backdrop lets the desktop through the surfaces, so every glyph and icon drawn over them
        // stays opaque.

        // Top-centre anchoring + display change tracking.
        _geometry = new WindowGeometryService(_appWindow, _windowId);

        // The window is wider than the surfaces it holds: one ear's worth on each side, which is
        // where the silhouette flares. The body stays centred in the display because the extra width
        // is added symmetrically.
        _geometry.HorizontalBleed = NotchSilhouette.EarSize;
        _geometry.AttachToScreenEdge = true;
        _geometry.SetScale(GetScale());
        _geometry.GeometryChanged += OnGeometryChanged;

        // Follow the cursor between screens, and step aside for full-screen video.
        _displays = new DisplayHandoffService(_hwnd, DispatcherQueue);
        _displays.DisplayChanged += OnDisplayChanged;
        _displays.ObscuredChanged += OnObscuredChanged;

        // Local MCP server: AI clients reach the same list this window shows. Off unless the person
        // turned it on, and started/stopped with the setting, so no socket exists by default.
        ViewModel.McpSettingsChanged += OnMcpSettingsChanged;
        ApplyMcpServer();

        // Focus policy: WS_EX_NOACTIVATE, lifted only for text entry.
        _focusGate = new FocusGate(_hwnd);
        _focusGate.InteractiveChanged += OnInteractiveChanged;

        // Message loop hooks: WM_HOTKEY / WM_MOUSEACTIVATE / WM_ACTIVATE / WM_DPICHANGED / Esc.
        _router = new WindowMessageRouter(_hwnd)
        {
            MouseActivateEvaluator = _focusGate.EvaluateMouseActivate,
        };
        _router.HotKeyPressed += OnHotKeyPressed;
        _router.ActivationChanged += OnActivationChanged;
        _router.DpiChanged += OnDpiChanged;
        _router.DisplaySettingsChanged += OnDisplaySettingsChanged;
        _router.EscapePressed += OnEscapePressed;
        _router.QueryEndSession += OnQueryEndSession;
        _router.EndSession += OnEndSession;
        _router.Attach();

        _hotKeys = new GlobalHotKeyService();
        _hotKeys.Register(_hwnd, (uint)ViewModel.HotKeyModifiers, (uint)ViewModel.HotKeyKey);

        _pointerProbe = new PointerProbeService(dispatcher);
        _pointerProbe.TriggerZoneEntered += OnTriggerZoneEntered;
        _pointerProbe.PointerLeftWindow += OnPointerLeftWindow;
        _pointerProbe.ShelfDragEntered += OnShelfDragEntered;
        _pointerProbe.ShelfDragLeft += OnShelfDragLeft;
        _pointerProbe.Start();

        _collapseTimer = dispatcher.CreateTimer();
        _collapseTimer.Interval = TimeSpan.FromMilliseconds(1100);
        _collapseTimer.IsRepeating = false;
        _collapseTimer.Tick += OnCollapseTick;

        // While the shell is open this asks Windows where the pointer actually is, rather than
        // trusting the last mouse message. A pointer that rests still inside the notch sends no
        // further messages, so a motion-driven timer would fold the shell out from under somebody
        // who is reading it.
        _hoverHoldTimer = dispatcher.CreateTimer();
        _hoverHoldTimer.Interval = TimeSpan.FromMilliseconds(250);
        _hoverHoldTimer.IsRepeating = true;
        _hoverHoldTimer.Tick += OnHoverHoldTick;

        _agendaTimer = dispatcher.CreateTimer();
        _agendaTimer.Interval = TimeSpan.FromMinutes(10);
        _agendaTimer.IsRepeating = true;
        _agendaTimer.Tick += OnAgendaTick;

        _syncTimer = dispatcher.CreateTimer();
        _syncTimer.Interval = TimeSpan.FromMinutes(5);
        _syncTimer.IsRepeating = true;
        _syncTimer.Tick += OnSyncTimerTick;

        // The end-of-day sheet. Half a minute is fine for an hour-resolution prompt, and
        // DayBoundary owns both halves of the decision: the hour, and which day it belongs to.
        _wrapPromptTimer = dispatcher.CreateTimer();
        _wrapPromptTimer.Interval = TimeSpan.FromSeconds(30);
        _wrapPromptTimer.IsRepeating = true;
        _wrapPromptTimer.Tick += OnWrapPromptTick;
        _wrapPromptTimer.Start();

        // A second opinion while the overlay is hiding for a full-screen app: the poll only raises
        // an event on a change, so this makes a missed or false positive recoverable.
        _fullscreenWatchdog = dispatcher.CreateTimer();
        _fullscreenWatchdog.Interval = TimeSpan.FromSeconds(2);
        _fullscreenWatchdog.IsRepeating = true;
        _fullscreenWatchdog.Tick += OnFullscreenWatchdog;

        // Always on: it is the net that catches a failed restore, not just a missed event.
        _fullscreenWatchdog.Start();

        // The acrylic backdrop is attached once in the constructor; showing the window re-asserts
        // the frame and the top-most band, not the material.

        // Start life as a tiny, invisible pill anchored to the top edge.
        FitShell(PillWidth, PillHeight, PillCornerRadius);
        UpdateTriggerZone();
        _pointerProbe.SetWindowBounds(default);

        Closed += OnWindowClosed;
        _ = LoadWorkspaceAsync();
    }

    public WorkspaceViewModel ViewModel { get; }

    /// <summary>Shortcut for the Insights bindings; owned by the workspace view model.</summary>
    public InsightsViewModel Insights => ViewModel.Insights;

    // ======================================================================================
    // Lifecycle
    // ======================================================================================

    /// <summary>
    /// Brings the folded pill on screen without waiting for the top edge to be touched. Used when
    /// the user has asked for the pill to be always there: the app still starts as a background
    /// agent, but its surface is already painted.
    /// </summary>
    internal void ShowPillNow()
    {
        if (!ViewModel.ShowPill || _trayVisible || _overlay.IsVisible)
        {
            return;
        }

        PillSurface.Visibility = Visibility.Visible;
        _state = OverlayState.Collapsed;
        _overlay.Show();
        FitShell(PillWidth, PillHeight, PillCornerRadius);
        _pointerProbe.SetWindowBounds(_geometry.Bounds);
    }

    /// <summary>Called by App.OnLaunched: the app starts as a background agent, not a window.</summary>
    internal void HideToBackground()
    {
        _state = OverlayState.Hidden;

        // A reminder can come due while startup is still finishing (the scheduler starts right
        // after the database opens). The tray already owns the surface in that case, and hiding
        // the window here would leave an invisible tray until it was dismissed.
        if (_trayVisible)
        {
            return;
        }

        _overlay.Hide();
        _pointerProbe.SetWindowBounds(default);
    }

    private async Task LoadWorkspaceAsync()
    {
        try
        {
            if (_overlay.SetupWarning is { Length: > 0 } overlayWarning)
            {
                ViewModel.ReportProblem(overlayWarning);
            }

            if (_hotKeys.Error is { Length: > 0 } hotkeyError)
            {
                ViewModel.ReportProblem(hotkeyError);
            }

            if (_pointerProbe.Error is { Length: > 0 } probeError)
            {
                ViewModel.ReportProblem(probeError);
            }

            ShowPendingBackupExitNotice();

            BackupResult? startupSyncResult = null;
            if (ViewModel.Settings.AutoSyncOnStart)
            {
                var rememberedPassphrase = SyncPassphraseStore.Load();
                var syncKey = DatabaseEncryption.TryLoadKey();
                var databasePath = System.IO.Path.Combine(ViewModel.DataFolderPath, CloudBackup.DatabaseFileName);
                startupSyncResult = await Task.Run(() => BackupAutomation.SyncOnStart(
                    ViewModel.Settings, rememberedPassphrase, syncKey, databasePath));
                if (startupSyncResult is not null)
                {
                    if (startupSyncResult.HasConflicts)
                    {
                        ViewModel.ReportProblem(BackupAutomation.ConflictNotice(startupSyncResult.Conflicts));
                    }
                    else if (!startupSyncResult.Success)
                    {
                        ViewModel.ReportProblem(Loc.T(
                            "settingswindow.sync-failed",
                            "Could not sync: {reason}",
                            new { reason = startupSyncResult.Error }));
                    }
                }
            }

            // Apply merged remote preferences before writing the local Preferences row,
            // so a sync that merged newer remote settings is not overwritten by the
            // local timestamp.
            await ViewModel.InitializeAsync();
            if (startupSyncResult is not null)
            {
                ViewModel.SaveSyncStatus();
                _settingsWindow?.RefreshCloudSyncStatus();
                _settingsWindow?.RenderSyncConflicts();
            }
            ApplyCardHeights();
            RefreshDateStrip();
            _agendaTimer.Start();
            _syncTimer.Start();
            _reminders.Start();
        }
        catch (Exception ex)
        {
            AppLogger.Log("Workspace initialization failed", ex);
            ViewModel.ReportProblem($"Gungun could not finish starting: {ex.Message}");
        }
    }

    private async void OnSyncTimerTick(DispatcherQueueTimer sender, object args)
    {
        if (_autoSyncRunning || !ViewModel.Settings.AutoSyncOnStart)
        {
            return;
        }

        var rememberedPassphrase = SyncPassphraseStore.Load();
        var syncKey = DatabaseEncryption.TryLoadKey();
        var databasePath = System.IO.Path.Combine(ViewModel.DataFolderPath, CloudBackup.DatabaseFileName);
        if (string.IsNullOrWhiteSpace(rememberedPassphrase)
            || syncKey is null
            || string.IsNullOrWhiteSpace(ViewModel.Settings.BackupFolder))
        {
            return;
        }

        if (!await BackupAutomation.SyncLock.WaitAsync(0))
        {
            // A manual "Sync now" is already running; skip this tick.
            return;
        }

        _autoSyncRunning = true;
        try
        {
            // Save the debounced note first so the reload after a merge cannot replace it.
            await ViewModel.SaveNoteNowAsync();
            var previousError = ViewModel.Settings.LastSyncError;
            var syncResult = await Task.Run(() => BackupAutomation.SyncInBackground(
                ViewModel.Settings, rememberedPassphrase, syncKey, databasePath));
            if (syncResult is null)
            {
                return;
            }

            // Apply merged remote preferences before writing the local Preferences row.
            await ViewModel.InitializeAsync();
            ViewModel.SaveSyncStatus();
            _settingsWindow?.RefreshCloudSyncStatus();
            _settingsWindow?.RenderSyncConflicts();
            if (syncResult.HasConflicts)
            {
                ViewModel.ReportProblem(BackupAutomation.ConflictNotice(syncResult.Conflicts));
            }
            else if (!syncResult.Success
                && !string.Equals(previousError, ViewModel.Settings.LastSyncError, StringComparison.Ordinal))
            {
                ViewModel.ReportProblem(Loc.T(
                    "settingswindow.sync-failed",
                    "Could not sync: {reason}",
                    new { reason = ViewModel.Settings.LastSyncError }));
            }
        }
        catch (Exception ex)
        {
            AppLogger.Log("Background sync failed", ex);
            ViewModel.Settings.LastSyncError = ex.Message;
            ViewModel.SaveSyncStatus();
            _settingsWindow?.RefreshCloudSyncStatus();
        }
        finally
        {
            _autoSyncRunning = false;
            BackupAutomation.SyncLock.Release();
        }
    }

    private void OnWindowClosed(object sender, WindowEventArgs args)
    {
        try
        {
            // Flush the debounced note synchronously: the process is about to end.
            ViewModel.FlushNoteOnExit();
        }
        catch (Exception ex)
        {
            AppLogger.Log("Note flush on exit failed", ex);
        }

        RunAutoBackupOnExit();
        Dispose();
    }

    private void RunAutoBackupOnExit()
    {
        if (_exitBackupRan)
        {
            return;
        }

        _exitBackupRan = true;
        try
        {
            if (!ViewModel.Settings.AutoBackupOnExit)
            {
                return;
            }

            var result = BackupAutomation.BackUpOnExit(
                ViewModel.Settings,
                SyncPassphraseStore.Load(),
                DatabaseEncryption.TryLoadKey(),
                System.IO.Path.Combine(ViewModel.DataFolderPath, CloudBackup.DatabaseFileName));
            ViewModel.SaveSettings();
            if (result is { Success: true })
            {
                AppLogger.Log("Automatic backup on exit written.");
            }
            else
            {
                AppLogger.Log($"Automatic backup on exit did not run: {ViewModel.Settings.BackupExitNotice} {ViewModel.Settings.BackupExitError}".Trim());
            }
        }
        catch (Exception ex)
        {
            NoteBackupExitProblem(WorkspaceSettings.BackupExitFailed, ex.Message);
        }
    }

    private void NoteBackupExitProblem(string notice, string error = "")
    {
        ViewModel.Settings.BackupExitNotice = notice;
        ViewModel.Settings.BackupExitError = error;
        ViewModel.SaveSettings();
        AppLogger.Log($"Automatic backup on exit did not run: {notice} {error}".Trim());
    }

    private void ShowPendingBackupExitNotice()
    {
        var message = BackupAutomation.ConsumeExitNotice(
            ViewModel.Settings,
            (key, english, values) => Loc.T(key, english, values));
        if (string.IsNullOrEmpty(message))
        {
            return;
        }

        ViewModel.ReportProblem(message);
        _notifications.ShowBackupFailure(message);
        ViewModel.SaveSettings();
    }

    private void OnQueryEndSession(object? sender, EventArgs e)
    {
        try
        {
            // Flush the debounced note and checkpoint the database before Windows shuts down,
            // restarts or logs off: the message gives us a short window to finish writing.
            ViewModel.FlushNoteOnExit();
            ViewModel.CheckpointDatabase();
        }
        catch (Exception ex)
        {
            AppLogger.Log("Note flush on session end failed", ex);
        }
    }

    private void OnEndSession(object? sender, EventArgs e)
    {
        try
        {
            ViewModel.FlushNoteOnExit();
            ViewModel.CheckpointDatabase();
        }
        catch (Exception ex)
        {
            AppLogger.Log("Note flush on session end failed", ex);
        }

        // Windows is shutting down or logging off. Run the same exit backup as a window close;
        // a failure is stored in settings and shown on the next launch.
        RunAutoBackupOnExit();
        Dispose();
        try
        {
            Application.Current.Exit();
        }
        catch (Exception ex)
        {
            AppLogger.Log("Exit on session end failed", ex);
        }
    }

    // ======================================================================================
    // State machine
    // ======================================================================================

    /// <summary>
    /// One grip per lane card. The keys are stable names, not positions, so a card keeps its height
    /// even if the lane is reordered later.
    /// </summary>
    private void AttachCardResizers()
    {
        Attach(TasksCard, "workspace.tasks");
        Attach(NotesCard, "workspace.notes");
        Attach(EventsCard, "workspace.events");
        Attach(TimerCard, "workspace.timer");
    }

    /// <summary>
    /// The week strip in the Events card. It always shows one Monday-to-Sunday calendar week: choosing
    /// a day moves the highlight and nothing else, and the week itself only changes when the card's
    /// chevrons are pressed or Monday arrives. Nothing is filtered; the strip is how you read the week
    /// the agenda belongs to.
    /// </summary>
    private void AttachDateStrip()
    {
        _dateStrip = new DateStripView();
        DateStripHost.Child = _dateStrip;

        _dateStrip.DateChosen += (_, date) => ViewModel.SelectedDate = date;
        ViewModel.SelectedDateChanged += (_, _) => RefreshDateStrip();
        ViewModel.CalendarWeekChanged += (_, _) => RefreshDateStrip();

        // A new task or a refreshed calendar changes the dots, so the strip follows both.
        ViewModel.Tasks.CollectionChanged += (_, _) => RefreshDateStrip();
        ViewModel.Agenda.CollectionChanged += (_, _) => RefreshDateStrip();
    }

    private void RefreshDateStrip() =>
        _dateStrip?.Update(ViewModel.CalendarWeekStart, ViewModel.SelectedDate, ViewModel.ActivityOn);

    /// <summary>The tasks card's chevrons move the chosen day by one day; the week is the Events card's job.</summary>
    private void OnDatePreviousClick(object sender, RoutedEventArgs e) => ViewModel.ShiftSelectedDate(-1);

    private void OnDateNextClick(object sender, RoutedEventArgs e) => ViewModel.ShiftSelectedDate(1);

    private void OnDateTodayClick(object sender, RoutedEventArgs e) => ViewModel.SelectedDate = DateTime.Today;

    /// <summary>The "To do" chip opens the chosen day's open tasks.</summary>
    private void OnTaskOpenPaneClick(object sender, RoutedEventArgs e) => ViewModel.ShowOpenTasks();

    /// <summary>The "Completed" chip opens the chosen day's finished tasks.</summary>
    private void OnTaskDonePaneClick(object sender, RoutedEventArgs e) => ViewModel.ShowCompletedTasks();

    private void OnCalendarWeekPreviousClick(object sender, RoutedEventArgs e) => ViewModel.NudgeCalendarWeek(-1);

    private void OnCalendarWeekNextClick(object sender, RoutedEventArgs e) => ViewModel.NudgeCalendarWeek(1);

    private void Attach(Border card, string key)
    {
        // Sideways the drag is a share of the lane, not a width: reported back to the grid through
        // LaneWeight, never applied to the card as pixels.
        var resizer = CardResizer.Attach(card, key, () => LaneWeight(key));
        resizer.Changed += (_, _) =>
        {
            if (resizer.Weight is not null)
            {
                RebalanceLane(key);
                ApplyCardLaneColumns();
            }

            ApplyWorkspaceHeight();
        };
        resizer.Committed += async (_, size) =>
        {
            await ViewModel.SaveCardHeightAsync(key, size.Height);

            if (size.Weight is { } weight)
            {
                await ViewModel.SaveCardWeightAsync(key, weight);
            }
        };
        _resizers[key] = resizer;
    }

    /// <summary>
    /// Re-applies what was saved. A card with no stored height keeps its natural size, which is the
    /// only sensible meaning of "never dragged".
    /// </summary>
    private void ApplyCardHeights()
    {
        foreach (var (key, resizer) in _resizers)
        {
            if (ViewModel.CardHeights.TryGetValue(key, out var height))
            {
                resizer.Restore(height);
            }

            if (ViewModel.CardWeights.TryGetValue(key, out var weight))
            {
                resizer.RestoreWeight(weight);
            }
        }

        // Stored weights are snaps from older launches; put them back on the lane's own scale so
        // the first drag does not jump.
        RebalanceLane(null);
        ApplyCardLaneColumns();
        ApplyWorkspaceHeight();
    }

    /// <summary>
    /// Hands the lane's spare width to the card being dragged and takes it back from the rest in
    /// proportion, so the weights always add up to the row. Without this the dragged card would
    /// only grow by its share of the row and the grip would lag behind the pointer.
    /// </summary>
    private void RebalanceLane(string? driver)
    {
        var visible = ViewModel.CardRows.Where(row => row.IsVisible).Select(row => row.Id).ToList();
        if (visible.Count == 0)
        {
            return;
        }

        var lane = LaneWidth();

        if (driver is null || !visible.Contains(driver))
        {
            var fitted = CardSizing.FitTo(visible.Select(LaneWeight).ToList(), lane);
            for (var index = 0; index < visible.Count; index++)
            {
                ApplyWeight(visible[index], fitted[index]);
            }

            return;
        }

        var others = visible.Where(id => id != driver).ToList();
        var rest = CardSizing.FitTo(others.Select(LaneWeight).ToList(), lane - LaneWeight(driver));

        for (var index = 0; index < others.Count; index++)
        {
            ApplyWeight(others[index], rest[index]);
        }
    }

    private void ApplyWeight(string id, double weight)
    {
        if (_resizers.TryGetValue(id, out var resizer))
        {
            resizer.ApplyWeight(weight);
        }
    }

    /// <summary>The width the cards actually share: the lane, less the gaps between them.</summary>
    private double LaneWidth()
    {
        var gaps = CardLane.ColumnSpacing * Math.Max(0, ViewModel.CardRows.Count(row => row.IsVisible) - 1);
        return CardLane.ActualWidth > 0 ? CardLane.ActualWidth - gaps : CardSizing.LaneWidth;
    }

    /// <summary>
    /// The lane is as tall as its tallest card, so resizing one card grows or shrinks the shell
    /// rather than clipping the card at the old edge.
    /// </summary>
    private void ApplyWorkspaceHeight()
    {
        var baseline = _resizers.Values
            .Select(resizer => resizer.Baseline)
            .DefaultIfEmpty(CardSizing.DefaultHeight)
            .Max();

        _workspaceExtraHeight = CardSizing.ExtraFor(
            _resizers.Values
                .Where(resizer => resizer.Height is not null)
                .Select(resizer => resizer.Height!.Value),
            baseline);

        if (WorkspaceView.Visibility != Visibility.Visible)
        {
            return;
        }

        ShellContent.Height = WorkspaceContentHeight + _workspaceExtraHeight;

        if (_state == OverlayState.Expanded)
        {
            WorkspaceSurface.Height = DesiredShellHeight;
            FitShell(ExpandedWidth, DesiredShellHeight, NotchSilhouette.BodyCornerRadius);
            _pointerProbe.SetWindowBounds(_geometry.Bounds);
        }
    }

    /// <summary>
    /// The timer's digits are dots, redrawn whenever the remaining time changes. The brush is the
    /// palette's ink instance, so a theme change repaints them without this method running.
    /// </summary>
    private void RenderTimerDots()
    {
        var ink = Application.Current.Resources.TryGetValue("GungunInkBrush", out var brush) && brush is Brush inkBrush
            ? inkBrush
            : (Brush)new SolidColorBrush(Microsoft.UI.Colors.Black);

        DotTimeRenderer.Render(TimerDots, ViewModel.Timer.Display, ink);
    }

    private void OnTimerPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(FocusTimerService.Display))
        {
            RenderTimerDots();
        }
    }

    /// <summary>Shell height that matches the currently visible content.</summary>
    private double DesiredShellHeight =>
        Math.Round(ShellContent.Height + ShellChrome);

    private static void SetShellHeightAnimation(Storyboard board, double height, bool from = false)
    {
        if (board.Children.Count == 0 || board.Children[0] is not DoubleAnimation animation)
        {
            return;
        }

        if (from)
        {
            animation.From = height;
        }
        else
        {
            animation.To = height;
        }
    }

    private void Expand()
    {
        if (_state == OverlayState.Expanded)
        {
            return;
        }

        CancelCollapse();
        _state = OverlayState.Expanded;

        // The notch is taking the surface over, so a level pill left over from a parked shell goes
        // away rather than sitting on top of the header.
        _hudWindow?.Hide();

        // An open workspace supersedes the expiry tray.
        _trayVisible = false;
        TimerExpiryTray.Visibility = Visibility.Collapsed;

        _overlay.Show();
        FitShell(ExpandedWidth, DesiredShellHeight, NotchSilhouette.BodyCornerRadius);
        _pointerProbe.SetWindowBounds(_geometry.Bounds);

        // From here the shell is held open by where the pointer is, not by whether it moved.
        _hoverHoldTimer?.Start();

        // The timers do not run while the machine sleeps, so a resume can land in a new week.
        ViewModel.RefreshCalendarWeek();

        // DWM recomputes the frame when the window is first presented and resized, which can
        // restore the 1 px system border. Re-clear it once composition has settled.
        _dispatcher.TryEnqueue(DispatcherQueuePriority.Low, _overlay.ApplyDwmPolish);

        PillSurface.Visibility = Visibility.Collapsed;
        WorkspaceSurface.Visibility = Visibility.Visible;
        WorkspaceSurface.Height = 0;
        WorkspaceSurface.Opacity = 0;

        if (AppearanceService.AnimationsAllowed(ViewModel.Settings) && Root.Resources["ExpandStoryboard"] is Storyboard expand)
        {
            (Root.Resources["CollapseStoryboard"] as Storyboard)?.Stop();
            SetShellHeightAnimation(expand, DesiredShellHeight);
            if (Root.Resources["CollapseStoryboard"] is Storyboard collapse)
            {
                SetShellHeightAnimation(collapse, DesiredShellHeight, from: true);
            }

            expand.Begin();
        }
        else
        {
            WorkspaceSurface.Height = DesiredShellHeight;
            WorkspaceSurface.Opacity = 1;
        }
    }

    /// <summary>A setting changed in the Appearance window: restyle without rebuilding the tree.</summary>
    private void OnAppearanceChanged(object? sender, EventArgs e) => ApplyGlassEdge();

    private void ApplyGlassEdge()
    {
        ShellEdge.Visibility = AppearanceService.ShowEdges(ViewModel.Settings) ? Visibility.Visible : Visibility.Collapsed;

        var liquid = AppearanceService.ShowLiquid(ViewModel.Settings) ? Visibility.Visible : Visibility.Collapsed;
        LiquidRim.Visibility = liquid;
        LiquidSheen.Visibility = liquid;
        LiquidHeaderScrim.Visibility = liquid;

        // The inner ring traces the open workspace's perimeter; on the folded pill its insets would
        // swallow the whole capsule, so it belongs to the tall surface only. The rim, the sheen and
        // the header wash all follow the silhouette, which is the pill's own shape when folded.
        LiquidInnerRing.Visibility = liquid == Visibility.Visible && _shellHeight > PillHeight * 2
            ? Visibility.Visible
            : Visibility.Collapsed;

        // As the tint goes, the hairline is the only thing left marking the notch's edge, so it is
        // drawn stronger. At the tinted end this is exactly the 1 px it has always been.
        var edge = AppearanceService.EdgeBoost(ViewModel.Settings);
        ShellEdge.Opacity = edge;
        LiquidRim.Opacity = edge;
    }

    private void Collapse(bool hideAfter)
    {
        _wrapPromptOpen = false;

        // The shelf tray is a surface of its own, like the expiry tray: folding the shell takes it
        // away rather than leaving it stranded over the pill. The collapse is the restore, so the
        // tray does not go looking for one of its own.
        HideShelfTray(restore: false);

        // With the pill switched off there is no surface to fold back to: park the window.
        hideAfter |= !ViewModel.ShowPill;

        if (_state != OverlayState.Expanded)
        {
            if (hideAfter && _overlay.IsVisible)
            {
                HideToBackground();
            }

            return;
        }

        CancelCollapse();
        _focusGate.EndInteractive();
        _state = hideAfter ? OverlayState.Hidden : OverlayState.Collapsed;

        // Hero animations off: the shell is simply already folded, with no motion in between.
        if (!AppearanceService.AnimationsAllowed(ViewModel.Settings) || Root.Resources["CollapseStoryboard"] is not Storyboard collapse)
        {
            FinishCollapse(hideAfter);
            return;
        }

        (Root.Resources["ExpandStoryboard"] as Storyboard)?.Stop();

        EventHandler<object>? completed = null;
        completed = (_, _) =>
        {
            collapse.Completed -= completed;
            FinishCollapse(hideAfter);
        };

        collapse.Completed += completed;
        collapse.Begin();
    }

    private void FinishCollapse(bool hideAfter)
    {

        // A collapse animation that lands after the tray appeared must not shrink the window
        // back to the pill: the tray owns the surface until it is dismissed.
        if (_trayVisible)
        {
            return;
        }

        WorkspaceSurface.Visibility = Visibility.Collapsed;
        WorkspaceSurface.Height = 0;
        WorkspaceSurface.Opacity = 0;
        PillSurface.Visibility = ViewModel.ShowPill ? Visibility.Visible : Visibility.Collapsed;

        if (hideAfter)
        {
            _overlay.Hide();
            _state = OverlayState.Hidden;
        }
        else
        {
            FitShell(PillWidth, PillHeight, PillCornerRadius);
            _state = OverlayState.Collapsed;
        }

        _hoverHoldTimer?.Stop();
        _pointerProbe.SetWindowBounds(_overlay.IsVisible ? _geometry.Bounds : default);
    }

    private void Toggle()
    {
        if (_state == OverlayState.Expanded)
        {
            Collapse(hideAfter: false);
        }
        else
        {
            Expand();
        }
    }

    private void ScheduleCollapse()
    {
        if (_state != OverlayState.Expanded || _focusGate.IsInteractive || _wrapPromptOpen)
        {
            return;
        }

        _collapseTimer.Stop();
        _collapseTimer.Start();
    }

    private void CancelCollapse() => _collapseTimer.Stop();

    private void OnCollapseTick(DispatcherQueueTimer sender, object args)
    {
        sender.Stop();

        if (_state != OverlayState.Expanded || _focusGate.IsInteractive)
        {
            return;
        }

        if (IsCursorOverShell())
        {
            return;
        }

        Collapse(hideAfter: false);
    }

    /// <summary>
    /// Whether the pointer is inside the shell right now.
    /// </summary>
    /// <remarks>
    /// The low-level hook only updates its cached flags when the mouse moves, so it answers "where
    /// was the pointer at the last event" - the wrong question for a shell that has to stay open
    /// while somebody reads it. This asks the window station instead, in physical pixels, which is
    /// the space the window rectangle is already in.
    /// </remarks>
    private bool IsCursorOverShell()
    {
        if (!_overlay.IsVisible)
        {
            return false;
        }

        if (!NativeMethods.GetCursorPos(out var cursor))
        {
            // No reading means no evidence the pointer left, and folding on a failed read would be
            // exactly the bug this exists to fix.
            return true;
        }

        var bounds = _geometry.Bounds;
        return cursor.X >= bounds.X && cursor.X < bounds.X + bounds.Width
            && cursor.Y >= bounds.Y && cursor.Y < bounds.Y + bounds.Height;
    }

    private void OnHoverHoldTick(DispatcherQueueTimer sender, object args)
    {
        if (_state != OverlayState.Expanded)
        {
            sender.Stop();
            return;
        }

        if (!IsCursorOverShell())
        {
            return;
        }

        // The fold is cancelled for as long as the pointer stays inside; scheduling it again is the
        // job of the leave path, which runs the moment the pointer actually goes.
        CancelCollapse();
    }

    /// <summary>
    /// Offers the wrap-up once the configured hour has passed. It waits while the notch is open -
    /// nobody wants a sheet folding over what they are doing - and while a full-screen app is in
    /// front, because the overlay is deliberately hidden then.
    /// </summary>
    private async void OnWrapPromptTick(DispatcherQueueTimer sender, object args)
    {
        // The Events card follows the calendar: when the date rolls into a new week the strip moves
        // to it, unchanged by any day the user picked inside the old one.
        ViewModel.RefreshCalendarWeek();

        if (_state == OverlayState.Expanded || _displays.IsObscuredNow())
        {
            return;
        }

        var now = DateTime.Now;
        if (!ViewModel.ShouldPromptWrap(now))
        {
            return;
        }

        ViewModel.MarkWrapPrompted(now);
        AppLogger.Log("End of day: opening the wrap-up.");

        _wrapPromptOpen = true;
        Expand();
        await OpenWrapAsync();
    }

    private void OnAgendaTick(DispatcherQueueTimer sender, object args) =>
        _ = ViewModel.RefreshAgendaAsync(force: true);

    // ======================================================================================
    // Focus expiry: tray + chime
    // ======================================================================================

    /// <summary>
    /// 00:00 hook. The chime plays in every state; the tray is strictly conditional — if the
    /// workspace is on screen the session simply ends there and no notification appears.
    /// </summary>
    private void OnFocusTimerExpired(int minutes)
    {
        // One signal, one owner. The bird call is the completion sound: the Focus switch
        // decides whether it plays, and the volume (0%) is the second way to mute it. Nothing
        // else in the app beeps at 00:00.
        if (ViewModel.CompletionSound)
        {
            _chime.Volume = ViewModel.ChimeVolume / 100d;
            _chime.Play();
        }
        else
        {
            AppLogger.Log($"Focus session ({minutes} min) ended with the completion sound switched off.");
        }

        if (_state == OverlayState.Expanded)
        {
            AppLogger.Log($"Focus session ({minutes} min) ended with the workspace open: no tray.");
            return;
        }

        if (!ViewModel.ExpiryTray)
        {
            AppLogger.Log($"Focus session ({minutes} min) ended: the expiry tray is switched off.");
            return;
        }

        AppLogger.Log($"Focus session ({minutes} min) ended with the workspace closed: showing tray.");
        ShowExpiryTray();
    }

    private void ShowExpiryTray() =>
        ShowTray(ViewModel.FocusTaskTitle, Dates.When(DateShape.Time, DateTime.Now), TrayMode.Focus);

    /// <summary>
    /// Drops the shared tray. The focus expiry and a calendar reminder use the same surface and
    /// the same bird; only the action pair differs (Extend/Done versus Snooze/Okay).
    /// </summary>
    private void ShowTray(string title, string timeText, TrayMode mode)
    {
        // A reminder can land while the shelf is out; the expiry tray takes the surface from it
        // rather than drawing a second tray of the same width underneath.
        HideShelfTray(restore: false);

        _trayReturnState = _state;
        _trayVisible = true;
        _trayMode = mode;

        TrayTaskName.Text = title;
        TrayTimeLabel.Text = timeText;

        var reminder = mode == TrayMode.Reminder;
        TrayFocusActions.Visibility = reminder ? Visibility.Collapsed : Visibility.Visible;
        TrayReminderActions.Visibility = reminder ? Visibility.Visible : Visibility.Collapsed;

        PillSurface.Visibility = Visibility.Collapsed;
        WorkspaceSurface.Visibility = Visibility.Collapsed;
        WorkspaceSurface.Height = 0;
        WorkspaceSurface.Opacity = 0;
        TimerExpiryTray.Visibility = Visibility.Visible;

        CancelCollapse();
        _overlay.Show();
        FitShell(TrayWidth, TrayHeight, TrayCornerRadius);
        _pointerProbe.SetWindowBounds(_geometry.Bounds);
    }

    /// <summary>Puts the overlay back the way the tray found it.</summary>
    private void HideExpiryTray()
    {
        if (!_trayVisible)
        {
            return;
        }

        _trayVisible = false;
        _activeReminder = null;
        _trayMode = TrayMode.Focus;
        TimerExpiryTray.Visibility = Visibility.Collapsed;

        if (_trayReturnState == OverlayState.Expanded)
        {
            // A reminder can arrive while the workspace is open; re-open it afterwards.
            _state = OverlayState.Collapsed;
            Expand();
            return;
        }

        if (_trayReturnState == OverlayState.Hidden)
        {
            _state = OverlayState.Hidden;
            _overlay.Hide();
            _pointerProbe.SetWindowBounds(default);
            return;
        }

        if (!ViewModel.ShowPill)
        {
            _state = OverlayState.Hidden;
            PillSurface.Visibility = Visibility.Collapsed;
            _overlay.Hide();
            _pointerProbe.SetWindowBounds(default);
            return;
        }

        _state = OverlayState.Collapsed;
        PillSurface.Visibility = Visibility.Visible;
        FitShell(PillWidth, PillHeight, PillCornerRadius);
        _pointerProbe.SetWindowBounds(_geometry.Bounds);
    }

    /// <summary>Adds the clicked chip's minutes (5 / 10 / 15) and folds the tray away.</summary>
    private void OnTrayExtendClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string minutes } || !int.TryParse(minutes, out var amount))
        {
            return;
        }

        _chime.Stop();
        ViewModel.ExtendFocus(amount);
        AppLogger.Log($"Focus session extended by {amount} min from the tray.");
        HideExpiryTray();
    }

    private void OnTrayDoneClick(object sender, RoutedEventArgs e)
    {
        _chime.Stop();
        ViewModel.CompleteFocusTask();
        ViewModel.Timer.Reset();
        HideExpiryTray();
    }

    // ======================================================================================
    // Calendar reminders: same tray, Snooze / Okay instead of Extend / Done
    // ======================================================================================

    private void OnReminderDue(object? sender, ReminderScheduler.Reminder reminder)
    {
        // The reminder ring has its own switch: silencing the focus completion must not silence
        // calendar alerts, and vice versa. The tray appears either way; only the sound is gated.
        if (ViewModel.ReminderSound)
        {
            _chime.Volume = ViewModel.ChimeVolume / 100d;
            _chime.Play();
        }
        else
        {
            AppLogger.Log($"Reminder \"{reminder.Title}\" is due with the reminder sound switched off.");
        }

        _activeReminder = reminder;

        ShowTray(reminder.Title, $"Reminder · {reminder.StartsAt:h:mm tt}", TrayMode.Reminder);
        AppLogger.Log($"Reminder \"{reminder.Title}\" is due: showing tray.");
    }

    /// <summary>Pushes the same reminder back by five minutes; the tray folds away meanwhile.</summary>
    private void OnTraySnoozeClick(object sender, RoutedEventArgs e)
    {
        if (_activeReminder is not { } reminder)
        {
            return;
        }

        _chime.Stop();
        _reminders.Snooze(reminder, TimeSpan.FromMinutes(ReminderScheduler.DefaultSnoozeMinutes));
        HideExpiryTray();
    }

    private void OnTrayOkayClick(object sender, RoutedEventArgs e)
    {
        if (_activeReminder is not { } reminder)
        {
            return;
        }

        _chime.Stop();
        _reminders.Dismiss(reminder);
        HideExpiryTray();
    }

    // ======================================================================================
    // General: open shortcut, hover and calendar linking
    // ======================================================================================

    /// <summary>
    /// Registers a chord the settings window captured. The shell owns the hotkey, so the decision of
    /// whether the system will give it to us stays here; on refusal the previous chord goes straight
    /// back so the app is never left without a way in. Returns null on success, or the reason.
    /// </summary>
    internal string? TrySetShortcut(uint modifiers, uint key)
    {
        var previousModifiers = (uint)ViewModel.HotKeyModifiers;
        var previousKey = (uint)ViewModel.HotKeyKey;

        if (_hotKeys.Register(_hwnd, modifiers, key))
        {
            ViewModel.ApplyShortcut(modifiers, key);
            AppLogger.Log($"Open shortcut changed to {GlobalHotKeyService.Describe(modifiers, key)}.");
            return null;
        }

        var name = GlobalHotKeyService.Describe(modifiers, key);
        var failure = _hotKeys.Error ?? $"{name} could not be registered.";

        _hotKeys.Register(_hwnd, previousModifiers, previousKey);
        AppLogger.Log($"Open shortcut refused: {failure}");
        return failure;
    }

    /// <summary>Windows changed an accessibility switch: repaint with whatever it now allows.</summary>
    private void OnSystemAppearanceChanged(object? sender, EventArgs e) =>
        AppearanceService.Apply(ViewModel.Settings);

    private void OnHoverToOpenChanged(object? sender, EventArgs e) => UpdateTriggerZone();

    private void OnShowPillChanged(object? sender, EventArgs e) => UpdatePillVisibility();

    /// <summary>
    /// Applies the pill switch to the live window: off parks Gungun completely, on brings the
    /// pill back the next time the workspace folds away.
    /// </summary>
    private void UpdatePillVisibility()
    {
        if (_trayVisible)
        {
            return;
        }

        if (ViewModel.ShowPill)
        {
            if (_state != OverlayState.Hidden)
            {
                return;
            }

            PillSurface.Visibility = Visibility.Visible;
            _state = OverlayState.Collapsed;
            _overlay.Show();
            FitShell(PillWidth, PillHeight, PillCornerRadius);
            _pointerProbe.SetWindowBounds(_geometry.Bounds);
            return;
        }

        if (_state != OverlayState.Collapsed)
        {
            return;
        }

        PillSurface.Visibility = Visibility.Collapsed;
        _state = OverlayState.Hidden;
        _overlay.Hide();
        _pointerProbe.SetWindowBounds(default);
    }

    /// <summary>The Events card's empty state opens Settings with the link panel already showing.</summary>
    private void OnLinkCalendarFromAgendaClick(object sender, RoutedEventArgs e) => OpenSettings(openCalendarLink: true);

    /// <summary>The gear beside the tabs. One window at a time; the second click raises it.</summary>
    private void OnSettingsClick(object sender, RoutedEventArgs e) => OpenSettings();

    /// <summary>
    /// The week board lives in its own window because it needs the room: four days plus the inbox do
    /// not fit a 1000x340 notch. The tab is a door, not a panel.
    /// </summary>
    /// <summary>
    /// Starts clipboard capture once. The watcher outlives the board window: copying something with
    /// the board closed still puts it on the line, which is the only behaviour that makes a history
    /// useful.
    /// </summary>
    private void StartClips()
    {
        if (_clipWatcher is not null)
        {
            return;
        }

        _clips.Load();
        _clipWatcher = new ClipboardWatcher(_clips, DispatcherQueue, OnClipCaptured);
        _clipWatcher.Start();

        // Shots captured before this feature existed are read once in the background, a few at a
        // time, so an old screenshot grows its "Copy Text" action without anyone remembering it.
        _clipOcr = new ClipOcrService(_clips, DispatcherQueue);
        _clipOcr.Warm();
    }

    private void OnClipsClick(object sender, RoutedEventArgs e) => OpenClips();

    // ======================================================================================
    // System media transport: the pill between the wrap-up chip and the view tabs
    // ======================================================================================

    /// <summary>
    /// Listens to the system's media sessions for as long as the window lives. Nothing is polled:
    /// the pill follows CurrentSessionChanged, MediaPropertiesChanged and PlaybackInfoChanged.
    /// </summary>
    private void AttachMediaSession()
    {
        _media = new MediaSessionService(_dispatcher);
        _media.Changed += OnMediaChanged;
        _ = _media.StartAsync();
    }

    private void OnMediaChanged(object? sender, EventArgs e) => RenderMediaPill();

    // ======================================================================================
    // Privacy lamps: microphone and camera, beside the bug button
    // ======================================================================================

    /// <summary>
    /// Follows the machine's capture sessions for as long as the window lives. There is no event to
    /// subscribe to, so the monitor polls the consent store off the UI thread once a second and only
    /// calls back when one of the two answers actually flips.
    /// </summary>
    private void AttachPrivacyMonitor()
    {
        _privacyLamps = new PrivacyIndicators(PrivacySlot);

        _privacy = new PrivacyMonitor(_dispatcher);
        _privacy.Changed += OnPrivacyChanged;
        _privacy.Start();
    }

    private void OnPrivacyChanged(object? sender, EventArgs e) => RenderPrivacyLamps();

    // ======================================================================================
    // Touchpad edge slide: brightness on one edge, volume on the other
    // ======================================================================================

    /// <summary>
    /// Joins the raw-input listener to the notch. The availability probe runs even while the
    /// feature is off, because Settings has to know whether the switch can be offered at all; the
    /// listener itself only starts when the switch is on, so "off" really is zero work.
    /// </summary>
    private void AttachTouchpadEdge()
    {
        _levels = new HardwareLevelMessenger(_dispatcher);
        _levels.Subscribe(this, OnHardwareLevelChanged);

        _hardwareHud = new HardwareHudPill(HardwareHud, _dispatcher, PillContent);

        ViewModel.TouchpadSettingsChanged += OnTouchpadSettingsChanged;
        var touchpad = TouchpadEdgeSlideService.ProbePrecisionTouchpad();
        ViewModel.SetTouchpadAvailability(touchpad);
        AppLogger.Log($"Precision touchpad detected: {touchpad}.");

        ApplyTouchpadEdge();
    }

    private void OnMcpSettingsChanged(object? sender, EventArgs e) => ApplyMcpServer();

    /// <summary>Starts, restarts or retires the listener so it matches the setting and the token.</summary>
    private void ApplyMcpServer()
    {
        _mcp?.Dispose();
        _mcp = null;

        if (!ViewModel.McpEnabled)
        {
            ViewModel.ReportMcpStatus("Off — turn it on to let a client connect.");
            return;
        }

        var server = new Gungun.Pro.Mcp.McpServer(ViewModel, DispatcherQueue, ViewModel.McpToken);

        // The server runs on socket threads; the bound collection and status text do not.
        server.StatusChanged += (_, status) =>
            DispatcherQueue.TryEnqueue(() => ViewModel.ReportMcpStatus(status));
        server.Logged += (_, line) =>
            DispatcherQueue.TryEnqueue(() => ViewModel.ReportMcpLog(line));

        _mcp = server;
        server.Start();
    }

    private void OnTouchpadSettingsChanged(object? sender, EventArgs e) => ApplyTouchpadEdge();

    /// <summary>Starts or stops the listener so it matches the setting.</summary>
    private void ApplyTouchpadEdge()
    {
        var wanted = ViewModel.TouchpadEdge && ViewModel.TouchpadAvailable;

        if (wanted)
        {
            if (_edgeSlide is null && _levels is not null)
            {
                _edgeSlide = new TouchpadEdgeSlideService(
                    () => TouchpadSlideOptions.FromSettings(ViewModel.Settings),
                    _levels);

                _edgeSlide.Start();
                AppLogger.Log($"Touchpad edge slide armed (touchpad available: {_edgeSlide.IsPrecisionTouchpadAvailable}).");
            }

            return;
        }

        if (_edgeSlide is null)
        {
            return;
        }

        _edgeSlide.Dispose();
        _edgeSlide = null;
        _hardwareHud?.Hide();
        AppLogger.Log("Touchpad edge slide disarmed; raw input released.");
    }

    /// <summary>
    /// Draws the level pill. Only while the shell is folded: a slide must never open the workspace,
    /// and with the notch hidden there is no surface to draw on, so the level still changes silently.
    /// </summary>
    private void OnHardwareLevelChanged(HardwareLevelChangedMessage message)
    {
        if (!ViewModel.TouchpadHud)
        {
            return;
        }

        if (_overlay.IsVisible)
        {
            // The notch is on screen: draw the reading inside the folded pill. An expanded sheet is
            // left alone - the finger is already looking at the workspace.
            if (_state == OverlayState.Collapsed)
            {
                _hardwareHud?.Show(message.Kind, message.Value);
            }

            return;
        }

        // The notch is parked, which is the normal state when the idle pill is switched off. The
        // reading still has to appear, so it gets a window of its own in the same place.
        _hudWindow ??= CreateHudWindow();
        _hudWindow?.Show(message.Kind, message.Value);
    }

    private HardwareHudWindow? CreateHudWindow()
    {
        try
        {
            return new HardwareHudWindow(_dispatcher);
        }
        catch (Exception ex)
        {
            AppLogger.Log("The level window could not be created", ex);
            return null;
        }
    }


    private void RenderPrivacyLamps()
    {
        if (_privacyLamps is null)
        {
            return;
        }

        _privacyLamps.Render(
            microphoneActive: _privacy?.MicrophoneInUse ?? false,
            cameraActive: _privacy?.CameraInUse ?? false);
    }

    /// <summary>
    /// Paints the pill from one snapshot. It is shown only while a session exists, so an idle
    /// machine looks exactly as it did before the feature arrived.
    /// </summary>
    private void RenderMediaPill()
    {
        var snapshot = _media?.Snapshot ?? MediaSnapshot.Empty;

        MediaPill.Visibility = snapshot.HasSession ? Visibility.Visible : Visibility.Collapsed;
        if (!snapshot.HasSession)
        {
            return;
        }

        var artwork = _media!.Artwork;
        MediaArtworkImage.Source = artwork;
        MediaArtworkImage.Visibility = artwork is null ? Visibility.Collapsed : Visibility.Visible;
        MediaArtworkGlyph.Visibility = artwork is null ? Visibility.Visible : Visibility.Collapsed;

        // The title is capped and trimmed in XAML, so a podcast episode becomes an ellipsis rather
        // than a wider pill. A session with nothing to name keeps the transport keys and drops the
        // label instead of leaving a gap.
        var title = snapshot.Title.Length > 0 ? snapshot.Title : snapshot.Artist;
        MediaTitle.Text = title;
        MediaTitle.Visibility = title.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        ToolTipService.SetToolTip(MediaTitle, snapshot.Description);

        var accent = (Brush)Application.Current.Resources["GungunShellTextBrush"];
        var quiet = (Brush)Application.Current.Resources["GungunShellTextMutedBrush"];

        MediaPlayPauseGlyph.Glyph = snapshot.PlayPauseGlyph;
        MediaShuffleGlyph.Glyph = MediaSnapshot.ShuffleGlyph;
        MediaRepeatGlyph.Glyph = MediaRepeatCycle.Glyph(snapshot.Repeat);

        // An engaged toggle earns the bright ink; a dormant one stays as quiet as the transport.
        MediaShuffleGlyph.Foreground = snapshot.Shuffle ? accent : quiet;
        MediaRepeatGlyph.Foreground = MediaRepeatCycle.IsOn(snapshot.Repeat) ? accent : quiet;

        Link(MediaShuffleButton, snapshot.ShuffleLabel, snapshot.CanShuffle);
        Link(MediaPreviousButton, "Previous track", snapshot.CanPrevious);
        Link(MediaPlayPauseButton, $"{snapshot.PlayPauseLabel} — {snapshot.Description}", snapshot.CanPlayPause);
        Link(MediaNextButton, "Next track", snapshot.CanNext);
        Link(MediaRepeatButton, MediaRepeatCycle.Label(snapshot.Repeat), snapshot.CanRepeat);

        // The pill is icon-only, so the track it is playing has to be readable somewhere: its own
        // tooltip, plus an accessible name for each button that says what it will do.
        ToolTipService.SetToolTip(MediaPill, snapshot.Description);
        AutomationProperties.SetName(
            MediaPill,
            Loc.T("media.now-playing", "Now playing: {description}", new { description = snapshot.Description }));
    }

    /// <summary>One transport button: its tooltip, its accessible name, and whether it is offered.</summary>
    private static void Link(Button button, string label, bool enabled)
    {
        button.IsEnabled = enabled;
        ToolTipService.SetToolTip(button, label);
        AutomationProperties.SetName(button, label);
    }

    private void OnMediaShuffleClick(object sender, RoutedEventArgs e) => _ = _media?.ToggleShuffleAsync();

    private void OnMediaPreviousClick(object sender, RoutedEventArgs e) => _ = _media?.SkipPreviousAsync();

    private void OnMediaPlayPauseClick(object sender, RoutedEventArgs e) => _ = _media?.TogglePlayPauseAsync();

    private void OnMediaNextClick(object sender, RoutedEventArgs e) => _ = _media?.SkipNextAsync();

    private void OnMediaRepeatClick(object sender, RoutedEventArgs e) => _ = _media?.CycleRepeatAsync();

    /// <summary>The settings window's way into the notch: the end-of-day sheet, opened on demand.</summary>
    internal void ShowWrapFromSettings()
    {
        Expand();
        _ = OpenWrapAsync();
    }

    /// <summary>Opens the notch on the workspace, where a task's tag is the category editor.</summary>
    internal void ShowWorkspaceFromSettings()
    {
        Expand();
        SelectTab(ShellTab.Workspace);
    }

    internal void ShowClipsFromSettings()
    {
        Expand();
        OpenClips();
    }

    private void OpenClips()
    {
        StartClips();
        _clipToast?.Hide();

        if (_clipsView is null)
        {
            _clipsView = new ClipsView(_clips, _clipWatcher!, _clipOcr);
            Grid.SetRow(_clipsView, 1);
            ShellContent.Children.Add(_clipsView);
        }

        // The line lives inside the shell now: opening it is a tab change, not a window.
        Expand();
        SelectTab(ShellTab.Clips);
    }

    /// <summary>
    /// The notification-area icon: a single click opens the clip line, right click offers the menu.
    /// Added once; if the shell refuses it the chip in the notch still opens the board.
    /// </summary>
    private void StartTray()
    {
        if (_tray is not null)
        {
            return;
        }

        // The notification area draws 16 or 20 pixels; gungun-tray.ico is drawn at those sizes
        // rather than downscaled from the 256 px executable icon.
        var iconPath = System.IO.Path.Combine(AppContext.BaseDirectory, "Assets", "gungun-tray.ico");
        _tray = new TrayIcon(_hwnd, iconPath, "Gungun - Clips");
        _tray.Opened += OnTrayOpened;
        _tray.CommandChosen += OnTrayCommand;
        _router.TrayMessage += OnTrayMessage;
        _tray.TryAdd();
    }

    /// <summary>
    /// A clip just landed. Show the peek only when the board is not already in front of them, so a
    /// capture never puts a toast over the thing it is describing.
    /// </summary>
    private void OnClipCaptured(ClipItem clip)
    {
        if (clip.Kind == ClipKind.Image)
        {
            // Read the shot as it lands: by the time the card is noticed the action is usually ready.
            _ = _clipOcr?.ReadAsync(clip);
        }

        if (_clipsView is { Visibility: Visibility.Visible })
        {
            return;
        }

        _clipToast ??= new ClipToastWindow(OpenClips);

        var headline = clip.Kind switch
        {
            ClipKind.Link => "Link on the line",
            ClipKind.Image => "Shot on the line",
            _ => "Text on the line",
        };

        var detail = clip.Kind == ClipKind.Image
            ? clip.Caption
            : clip.Domain ?? clip.Preview;

        _clipToast.Show(headline, detail, clip.HasImage ? _clips.ThumbnailOf(clip) : null);
    }

    private void OnTrayOpened(object? sender, EventArgs e) => OpenClips();

    private void OnTrayMessage(object? sender, int message) => _tray?.HandleMouseMessage(message);

    private void OnTrayCommand(object? sender, TrayCommand command)
    {
        switch (command)
        {
            case TrayCommand.OpenClips:
                OpenClips();
                break;

            case TrayCommand.OpenShelf:
                OpenShelf();
                break;

            case TrayCommand.OpenGungun:
                Activate();
                break;

            case TrayCommand.Quit:
                // The note is flushed first: the tray's Quit is the app's only exit, and a quit
                // 700 ms after the last keystroke would otherwise lose them.
                Quit();
                break;
        }
    }

    private void OnWeekTabClick(object sender, RoutedEventArgs e)
    {
        if (_weekView is null)
        {
            _weekView = new WeekView(ViewModel);
            Grid.SetRow(_weekView, 1);
            ShellContent.Children.Add(_weekView);
        }

        Expand();
        SelectTab(ShellTab.Week);
    }

    private void OpenSettings(bool openCalendarLink = false)
    {
        if (_settingsWindow is not null)
        {
            _settingsWindow.Activate();
            return;
        }

        if (openCalendarLink)
        {
            ViewModel.OpenCalendarLinkPanel();
        }

        // The shell is a topmost overlay, so leaving it open would paint the notch across the top
        // of the settings window. Opening a window that has its own frame is the shell stepping
        // aside, the same way it does for the week board and the shelf.
        if (_state != OverlayState.Hidden)
        {
            _hoverHoldTimer?.Stop();
            PillSurface.Visibility = Visibility.Collapsed;
            _state = OverlayState.Hidden;
            _overlay.Hide();
            _pointerProbe.SetWindowBounds(default);
        }

        _settingsWindow = new SettingsWindow(ViewModel, _dictation.DescribeMicrophoneAsync, TrySetShortcut, ShowOnboarding);
        _settingsWindow.Closed += OnSettingsWindowClosed;
        _settingsWindow.Activate();
    }

    private void OnSettingsWindowClosed(object sender, WindowEventArgs args) => _settingsWindow = null;

    /// <summary>
    /// Opens the first-run tour. Called once by App on a brand-new profile; closing the tour marks
    /// it done and leaves the folded pill on screen so the workspace is one click away.
    /// </summary>
    internal void ShowOnboarding()
    {
        if (_onboardingWindow is not null)
        {
            _onboardingWindow.Activate();
            return;
        }

        _onboardingWindow = new OnboardingWindow();
        _onboardingWindow.Closed += OnOnboardingClosed;
        _onboardingWindow.Activate();
    }

    private void OnOnboardingClosed(object sender, WindowEventArgs args)
    {
        _onboardingWindow = null;
        ViewModel.MarkOnboardingDone();
        ShowPillNow();
    }

    /// <summary>
    /// Opens the short "What's new" note after an update. Closing it leaves the folded pill on
    /// screen when the profile asks for it, the same way the first-run tour does.
    /// </summary>
    internal void ShowWhatsNew(string previousVersion, string currentVersion)
    {
        if (_whatsNewWindow is not null)
        {
            _whatsNewWindow.Activate();
            return;
        }

        _whatsNewWindow = new WhatsNewWindow(previousVersion, currentVersion);
        _whatsNewWindow.Closed += OnWhatsNewClosed;
        _whatsNewWindow.Activate();
    }

    private void OnWhatsNewClosed(object sender, WindowEventArgs args)
    {
        _whatsNewWindow = null;
        if (ViewModel.Settings.PillAlways && ViewModel.Settings.ShowPill)
        {
            ShowPillNow();
        }
    }

    /// <summary>
    /// The tag on a task row: file it under a category, unfiled it, or make a new one if the tier
    /// still has room. A free install stops at two and the menu says so rather than hiding the entry.
    /// </summary>
    private void OnSortModeClick(object sender, RoutedEventArgs e)
    {
        if (sender is MenuFlyoutItem { Tag: string tag } && Enum.TryParse<TaskSortMode>(tag, out var mode))
        {
            ViewModel.SetSortMode(mode);
        }
    }

    private void OnTaskCategoryClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: TaskRow row } button)
        {
            return;
        }

        var flyout = new MenuFlyout();

        var unfiled = new MenuFlyoutItem { Text = Loc.T("mainwindow.no-category", "No category") };
        unfiled.Click += async (_, _) => await ViewModel.AssignCategoryAsync(row, null);
        flyout.Items.Add(unfiled);

        if (ViewModel.Categories.Count > 0)
        {
            flyout.Items.Add(new MenuFlyoutSeparator());
        }

        foreach (var category in ViewModel.Categories)
        {
            var choice = category;
            var filed = row.Model.CategoryId == choice.Id;
            var item = new MenuFlyoutItem
            {
                // MenuFlyoutItem has no check state, so the filed one carries a mark in its text.
                Text = filed ? "✓ " + choice.Name : choice.Name,
            };

            item.Click += async (_, _) => await ViewModel.AssignCategoryAsync(row, choice);
            flyout.Items.Add(item);
        }

        flyout.Items.Add(new MenuFlyoutSeparator());

        foreach (var priority in PriorityRules.All)
        {
            var level = priority;
            var flagged = row.Model.Priority == level;

            // MenuFlyoutItem has no check state, so the current level carries a mark in its text.
            var item = new MenuFlyoutItem
            {
                Text = (flagged ? "\u2713 " : string.Empty) + PriorityRules.Label(level),
            };

            item.Click += async (_, _) => await ViewModel.SetPriorityAsync(row, level);
            flyout.Items.Add(item);
        }

        flyout.Items.Add(new MenuFlyoutSeparator());

        if (ViewModel.CanAddCategory)
        {
            var create = new MenuFlyoutItem { Text = Loc.T("mainwindow.new-category", "New category") };
            create.Click += async (_, _) => await PromptNewCategoryAsync(row, button);
            flyout.Items.Add(create);
        }
        else
        {
            flyout.Items.Add(new MenuFlyoutItem
            {
                Text = Loc.T(
                    "mainwindow.free-stops-at-categories",
                    "Free stops at {count} categories",
                    new { count = ViewModel.CategoryLimit }),
                IsEnabled = false,
            });
        }

        flyout.ShowAt(button);
    }

    private async Task PromptNewCategoryAsync(TaskRow row, FrameworkElement anchor)
    {
        var input = new TextBox { PlaceholderText = Loc.T("mainwindow.category-name", "Category name"), Width = 260 };

        var dialog = new ContentDialog
        {
            Title = Loc.T("mainwindow.new-category", "New category"),
            Content = input,
            PrimaryButtonText = Loc.T("common.add", "Add"),
            CloseButtonText = Loc.T("common.cancel", "Cancel"),
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = anchor.XamlRoot,
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return;
        }

        var created = await ViewModel.AddCategoryAsync(input.Text);
        if (created is not null)
        {
            await ViewModel.AssignCategoryAsync(row, created);
        }
    }

    /// <summary>Bell on an event row: pick a lead time, or drop an existing reminder.</summary>
    private void OnEventReminderClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: CalendarEventRow row } button)
        {
            return;
        }

        var flyout = new MenuFlyout();

        foreach (var lead in new[] { 0, 5, 10 })
        {
            var minutes = lead;
            var item = new MenuFlyoutItem
            {
                Text = lead == 0 ? "At the start" : $"{lead} min before",
            };

            item.Click += (_, _) => ViewModel.SetReminder(row, minutes);
            flyout.Items.Add(item);
        }

        if (row.HasReminder)
        {
            flyout.Items.Add(new MenuFlyoutSeparator());

            var remove = new MenuFlyoutItem { Text = Loc.T("mainwindow.remove-reminder", "Remove reminder") };
            remove.Click += (_, _) => ViewModel.ClearReminder(row);
            flyout.Items.Add(remove);
        }

        flyout.ShowAt(button);
    }

    // ======================================================================================
    // Hooks / message plumbing
    // ======================================================================================
    private void OnHotKeyPressed(object? sender, int id)
    {
        if (_hotKeys.Matches(id))
        {
            Toggle();
        }
    }

    private void OnTriggerZoneEntered(object? sender, EventArgs e)
    {
        if (_state != OverlayState.Expanded)
        {
            Expand();
        }
    }

    private void OnPointerLeftWindow(object? sender, EventArgs e) => ScheduleCollapse();

    private void OnActivationChanged(object? sender, bool activated)
    {
        if (activated)
        {
            CancelCollapse();
        }
        else
        {
            _focusGate.EndInteractive();
            ScheduleCollapse();
        }
    }

    private void OnInteractiveChanged(object? sender, bool interacting)
    {
        if (interacting)
        {
            CancelCollapse();
        }
        else
        {
            ScheduleCollapse();
        }
    }

    private void OnDisplayChanged(object? sender, DisplayChangedEventArgs e)
    {
        _geometry.Follow(e.WorkArea, e.ScreenBounds, e.Scale);
        _displays.Rescan();
        RebuildGeometry();
    }

    /// <summary>
    /// A full-screen window took the display: the overlay gets out of the way, and comes back in
    /// the state it left. Nothing is closed, so a paused video does not cost the user their place.
    /// </summary>
    private void OnObscuredChanged(object? sender, bool obscured)
    {
        if (obscured)
        {
            if (!_overlay.IsVisible && !_hiddenForFullscreen)
            {
                return;
            }

            // Remember exactly what was on screen, not merely that something was: a pill must come
            // back a pill, and an expanded workspace must come back expanded.
            _modeBeforeFullscreen = _state switch
            {
                OverlayState.Expanded => OverlayMode.Expanded,
                OverlayState.Collapsed => OverlayMode.Pill,
                _ => OverlayMode.Hidden,
            };

            _hiddenForFullscreen = OverlayRestore.ShowsWindow(_modeBeforeFullscreen);
            _overlay.Hide();
            return;
        }

        if (!_hiddenForFullscreen)
        {
            return;
        }

        RestoreAfterFullscreen();
    }

    /// <summary>
    /// The watchdog: while the overlay is parked for a full-screen app, ask whether that is still
    /// true. A window that closed between polls, a monitor that went away, or a foreground window
    /// that was never really full screen all end here rather than leaving the overlay hidden.
    /// </summary>
    private void OnFullscreenWatchdog(DispatcherQueueTimer sender, object args)
    {
        if (_displays.IsObscuredNow())
        {
            return;
        }

        if (_hiddenForFullscreen)
        {
            AppLogger.Log("Full-screen cover ended without an event; restoring the overlay.");
            RestoreAfterFullscreen();
            return;
        }

        // Last line of defence: the overlay believes it is on screen (pill or sheet) but the window
        // is not visible and nothing covers the display. Show it again rather than stay a ghost.
        if (_state != OverlayState.Hidden && !_overlay.IsVisible)
        {
            AppLogger.Log("The overlay was expected on screen but hidden; showing it again.");
            RebuildGeometry();
            _overlay.ShowWithoutActivation();
            _pointerProbe.SetWindowBounds(_geometry.Bounds);
        }
    }

    /// <summary>
    /// Puts back exactly what left and always drops the parked flag, so no failure below can leave
    /// the overlay stuck hidden.
    /// </summary>
    private void RestoreAfterFullscreen()
    {
        var mode = _modeBeforeFullscreen;
        _hiddenForFullscreen = false;
        _modeBeforeFullscreen = OverlayMode.Hidden;

        try
        {
            var restored = OverlayRestore.AfterFullscreen(mode, stillObscured: false, ViewModel.ShowPill);

            if (!OverlayRestore.ShowsWindow(restored))
            {
                // The pill was switched off while a video was playing: staying parked is the
                // truthful result, rather than conjuring a surface the user no longer wants.
                HideToBackground();
                return;
            }

            _state = restored == OverlayMode.Expanded ? OverlayState.Expanded : OverlayState.Collapsed;

            // Size and place it first, then show without activating, so it never flashes at the old
            // geometry or pulls focus away from whatever is in front.
            RebuildGeometry();
            _overlay.ShowWithoutActivation();

            if (!_overlay.IsVisible)
            {
                // ShowWindow can be refused while the presenter still thinks it is hidden. The
                // presenter's own Show is the fallback; WS_EX_NOACTIVATE keeps it from activating.
                AppLogger.Log("Show without activation did not take; using the presenter.");
                _overlay.Show();
            }

            // If it is still not on screen the watchdog sees the same gap (the shell believes it is
            // shown) and tries again, so there is no second retry loop here.
            _pointerProbe.SetWindowBounds(_geometry.Bounds);

            if (_state == OverlayState.Expanded)
            {
                _dispatcher.TryEnqueue(DispatcherQueuePriority.Low, _overlay.ApplyDwmPolish);
            }
        }
        catch (Exception ex)
        {
            AppLogger.Log("The overlay could not be restored after full screen", ex);
        }
    }

    private void OnDpiChanged(object? sender, EventArgs e) => RebuildGeometry();

    /// <summary>Resolution / monitor / work-area change: re-anchor immediately.</summary>
    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        // DWM resets the extended style when the display topology changes.
        WindowTransparency.Apply(_hwnd);
        RebuildGeometry();

        // WM_SETTINGCHANGE also carries an accessibility switch being flipped, and high contrast is
        // read through the system parameters now, so this is where a mid-session change lands.
        SystemAppearanceService.Refresh(DispatcherQueue);
    }

    /// <summary>
    /// Sizes the window and reshapes the shell in one step. The silhouette's bottom radius follows
    /// whatever surface is on screen - 15 for the pill, 28 for the workspace, 12 for a tray - because
    /// a tint drawn with a wider corner shows outside the surface it is meant to underlie.
    /// </summary>
    private void FitShell(double width, double height, double cornerRadius)
    {
        _shellWidth = width;
        _shellHeight = height;
        _shellRadius = cornerRadius;
        _geometry.Fit(width, height);
        UpdateSilhouette();
    }

    /// <summary>
    /// Rebuilds the single outline every shell layer paints to: the tint, the sheen, the lit rim and
    /// the decorative edge. They used to be separate shapes - a rounded border with two ear paths
    /// laid on top - and the seams where they met were what made the top edge look misaligned and
    /// left the two top corners without the rim the rest of the edge carried.
    /// </summary>
    private void UpdateSilhouette()
    {
        var width = Root.ActualWidth > 1 ? Root.ActualWidth : _shellWidth + (2 * NotchSilhouette.EarSize);
        var height = Root.ActualHeight > 1 ? Root.ActualHeight : _shellHeight;

        // Each layer gets its own geometry instance: a WinUI geometry belongs to the path that
        // holds it, so the same one cannot be handed to a second path.
        GlassFill.Data = BuildGeometry(NotchSilhouette.Outline(width, height, _shellRadius));
        LiquidSheen.Data = BuildGeometry(NotchSilhouette.Outline(width, height, _shellRadius));
        ShellEdge.Data = BuildGeometry(NotchSilhouette.Outline(width, height, _shellRadius, inset: 1));
        LiquidRim.Data = BuildGeometry(NotchSilhouette.Outline(width, height, _shellRadius, inset: 1));
        LiquidHeaderScrim.Data = BuildGeometry(NotchSilhouette.Band(width, height, HeaderScrimHeight, inset: 1));

        // Folding and unfolding changes what fits inside the outline, so the layers are re-decided
        // with the shape rather than only when a setting moves.
        ApplyGlassEdge();
    }

    /// <summary>Turns the silhouette's steps into the path geometry WinUI draws.</summary>
    private static Geometry BuildGeometry(IReadOnlyList<NotchSilhouette.OutlineStep> steps)
    {
        var figure = new PathFigure
        {
            StartPoint = new global::Windows.Foundation.Point(steps[0].X, steps[0].Y),
            IsClosed = true,
            IsFilled = true,
        };

        for (var i = 1; i < steps.Count; i++)
        {
            var step = steps[i];
            var end = new global::Windows.Foundation.Point(step.X, step.Y);

            if (step.IsArc)
            {
                figure.Segments.Add(new ArcSegment
                {
                    Point = end,
                    Size = new global::Windows.Foundation.Size(step.Radius, step.Radius),
                    SweepDirection = step.Clockwise ? SweepDirection.Clockwise : SweepDirection.Counterclockwise,
                    IsLargeArc = false,
                });
            }
            else
            {
                figure.Segments.Add(new LineSegment { Point = end });
            }
        }

        var geometry = new PathGeometry();
        geometry.Figures.Add(figure);
        return geometry;
    }

    private void RebuildGeometry()
    {
        _geometry.ReAnchor(_hwnd);
        UpdateTriggerZone();

        if (_state == OverlayState.Expanded)
        {
            FitShell(ExpandedWidth, DesiredShellHeight, NotchSilhouette.BodyCornerRadius);
        }
        else
        {
            FitShell(PillWidth, PillHeight, PillCornerRadius);
        }

        _pointerProbe.SetWindowBounds(_overlay.IsVisible ? _geometry.Bounds : default);
    }

    private void OnEscapePressed(object? sender, EventArgs e)
    {

        if (_trayVisible)
        {
            _chime.Stop();

            // Esc on a reminder counts as Okay: the user has seen it and no longer needs it.
            if (_trayMode == TrayMode.Reminder && _activeReminder is { } reminder)
            {
                _reminders.Dismiss(reminder);
            }

            HideExpiryTray();
            return;
        }

        if (_shelfTrayVisible)
        {
            // Esc is the shelf's own dismissal, the same key the expiry tray answers to.
            HideShelfTray();
            return;
        }

        if (_state == OverlayState.Expanded)
        {
            Collapse(hideAfter: false);
        }
    }

    private void OnGeometryChanged(object? sender, EventArgs e)
    {
        if (_overlay.IsVisible)
        {
            _pointerProbe.SetWindowBounds(_geometry.Bounds);
        }
    }

    private void UpdateTriggerZone()
    {
        if (!ViewModel.HoverToOpen)
        {
            // Hover opening switched off: the top-edge band stops answering.
            _pointerProbe.SetTriggerZone(default);
            return;
        }

        var width = Math.Max(8, (int)Math.Round(TriggerZoneWidth * _geometry.Scale));
        var height = Math.Max(4, (int)Math.Round(TriggerZoneHeight * _geometry.Scale));

        try
        {
            var area = DisplayArea.GetFromWindowId(_windowId, DisplayAreaFallback.Primary);
            var work = area.WorkArea;
            _pointerProbe.SetTriggerZone(new RectInt32(work.X + (work.Width - width) / 2, work.Y, width, height));
            _pointerProbe.SetShelfZone(ShelfBand(work));
        }
        catch (Exception)
        {
            _pointerProbe.SetTriggerZone(new RectInt32(0, 0, width, height));
            _pointerProbe.SetShelfZone(default);
        }
    }

    /// <summary>
    /// The top edge of the work area, full width: everything dragged here is offered the shelf. It
    /// is a landing pad for the last few millimetres of a drag, not a place to click, so it only
    /// answers while a button is held (the probe decides that, the shell just says where it is).
    /// </summary>
    private RectInt32 ShelfBand(RectInt32 work)
    {
        var height = Math.Max(8, (int)Math.Round(ShelfBandHeight * _geometry.Scale));
        return new RectInt32(work.X, work.Y, work.Width, height);
    }

    /// <summary>
    /// The index is read once, the first time the shelf is needed. Doing it up front would make the
    /// shelf cost something to people who never use it.
    /// </summary>
    private void EnsureShelfLoaded()
    {
        if (_shelfLoaded)
        {
            return;
        }

        _shelfLoaded = true;
        _shelf.Load();
        _shelf.Changed += (_, _) => RefreshShelfCount();
        RefreshShelfCount();
    }

    private void OnShelfDragEntered(object? sender, EventArgs e)
    {
        try
        {
            var work = DisplayArea.GetFromWindowId(_windowId, DisplayAreaFallback.Primary).WorkArea;
            _shelfWindow ??= CreateShelfWindow();
            _shelfWindow.ShowOn(work, _geometry.Scale);
            Services.AppLogger.Log($"Shelf strip shown on {work.X},{work.Y} {work.Width}x{work.Height}.");
        }
        catch (Exception ex)
        {
            Services.AppLogger.Log("The shelf strip could not be shown", ex);
        }
    }

    /// <summary>
    /// The button came up. A drop lands a few milliseconds later, so the strip waits before it
    /// disappears - otherwise it vanishes between the release and the drop and the file has nowhere
    /// to go.
    /// </summary>
    private void OnShelfDragLeft(object? sender, EventArgs e)
    {
        _shelfHideTimer ??= CreateShelfHideTimer();
        _shelfHideTimer.Stop();
        _shelfHideTimer.Start();
    }

    private DispatcherQueueTimer CreateShelfHideTimer()
    {
        var timer = _dispatcher.CreateTimer();
        timer.Interval = TimeSpan.FromMilliseconds(400);
        timer.IsRepeating = false;
        timer.Tick += (_, _) =>
        {
            if (_shelfWindow is { IsDragOver: false })
            {
                _shelfWindow.Hide();
            }
        };

        return timer;
    }

    private ShelfEdgeWindow CreateShelfWindow()
    {
        var window = new ShelfEdgeWindow();
        window.Dropped += OnShelfDropped;
        return window;
    }

    /// <summary>
    /// Something was let go over the top edge. The shelf takes the paths and shows itself, because a
    /// drop the user cannot see afterwards is indistinguishable from a drop that did nothing.
    /// </summary>
    private void OnShelfDropped(object? sender, IReadOnlyList<string> paths)
    {
        _shelfHideTimer?.Stop();
        EnsureShelfLoaded();

        var added = _shelf.Add(paths);

        Services.AppLogger.Log(added > 0
            ? $"Shelved {added} of {paths.Count} dropped item(s)."
            : $"A drop of {paths.Count} item(s) added nothing new to the shelf.");

        OpenShelf();
    }

    /// <summary>The shelf chip in the header: the same board a drop opens, on demand.</summary>
    private void OnShelfClick(object sender, RoutedEventArgs e) => OpenShelf();

    /// <summary>Echoes the shelf's size on its chip, so the counts is visible without opening it.</summary>
    private void RefreshShelfCount()
    {
        var count = _shelf.Items.Count;

        ShelfCountLabel.Text = count.ToString();
        ShelfCountLabel.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
        AutomationProperties.SetName(
            ShelfButton,
            count == 0 ? "Open the shelf, empty" : $"Open the shelf, {count} item{(count == 1 ? string.Empty : "s")}");
    }

    /// <summary>
    /// Drops the shelf tray. Same terms as the expiry tray: the same pinned surface, the same
    /// corners, shown on demand and folded away when the pointer leaves or Esc is pressed - the
    /// shelf no longer takes over the workspace's tab, so the cards are never covered by it.
    /// </summary>
    private void OpenShelf()
    {
        EnsureShelfLoaded();
        ShowShelfTray();
    }

    /// <summary>
    /// How tall the shelf wants to be: its own content, clamped to a sane window.
    /// </summary>
    private double MeasureShelfTray()
    {
        ShelfTrayHost.Measure(new global::Windows.Foundation.Size(ShelfTray.Width, double.PositiveInfinity));
        var wanted = ShelfTrayHost.DesiredSize.Height;
        if (double.IsNaN(wanted) || wanted < 1)
        {
            return ShelfTrayMinHeight;
        }

        return Math.Clamp(Math.Ceiling(wanted), ShelfTrayMinHeight, ShelfTrayMaxHeight);
    }

    private void ShowShelfTray()
    {
        _shelfView ??= new ShelfView(_shelf);

        if (ShelfTrayHost.Content is null)
        {
            ShelfTrayHost.Content = _shelfView;
        }

        // Where the surface goes back to when the tray is dismissed. The chip that opens the shelf
        // lives in the open workspace, so that is the usual answer - but the tray menu can open it
        // while the window is parked, and that case has to return to parked, not to the workspace.
        _shelfReturnState = _state;
        _shelfTrayVisible = true;

        // The tray owns the surface while it is out, so the normal collapse path folds it.
        _state = OverlayState.Expanded;

        PillSurface.Visibility = Visibility.Collapsed;
        WorkspaceSurface.Visibility = Visibility.Collapsed;
        WorkspaceSurface.Height = 0;
        WorkspaceSurface.Opacity = 0;
        ShelfTray.Visibility = Visibility.Visible;

        CancelCollapse();
        _overlay.Show();

        // The window is the tray, so the tray is sized to what it holds. It used to be a fixed 300
        // whether the shelf had eight files or none, which left a band of empty glass at the bottom
        // for the desktop to show through.
        ShelfTray.Height = MeasureShelfTray();
        FitShell(ShelfTray.Width, ShelfTray.Height, TrayCornerRadius);
        _pointerProbe.SetWindowBounds(_geometry.Bounds);
    }

    /// <summary>
    /// Puts the shelf away and hands the surface back to whatever it interrupted. Same contract as
    /// <see cref="HideExpiryTray"/>: the tray remembers whether it opened over the workspace, over
    /// the pill, or while the window was parked, and returns there.
    /// </summary>
    /// <param name="restore">False when a collapse is already on its way to the pill: restoring here
    /// would fight the animation and re-open the shell the user just closed.</param>
    private void HideShelfTray(bool restore = true)
    {
        if (!_shelfTrayVisible)
        {
            return;
        }

        _shelfTrayVisible = false;
        ShelfTray.Visibility = Visibility.Collapsed;

        if (!restore)
        {
            return;
        }

        if (_shelfReturnState == OverlayState.Expanded)
        {
            _state = OverlayState.Collapsed;
            Expand();
            return;
        }

        if (_shelfReturnState == OverlayState.Hidden || !ViewModel.ShowPill)
        {
            _state = OverlayState.Hidden;
            PillSurface.Visibility = Visibility.Collapsed;
            _overlay.Hide();
            _pointerProbe.SetWindowBounds(default);
            return;
        }

        _state = OverlayState.Collapsed;
        PillSurface.Visibility = Visibility.Visible;
        FitShell(PillWidth, PillHeight, PillCornerRadius);
        _pointerProbe.SetWindowBounds(_geometry.Bounds);
    }

    private double GetScale()
    {
        try
        {
            var dpi = NativeMethods.GetDpiForWindow(_hwnd);
            return dpi > 0 ? dpi / 96d : 1d;
        }
        catch (Exception)
        {
            return 1d;
        }
    }

    // ======================================================================================
    // UI handlers
    // ======================================================================================

    private void OnRootLoaded(object sender, RoutedEventArgs e)
    {
        // The window's text follows the language from here on: Indic scripts get zero tracking and
        // taller lines, and a switch re-fills every keyed property in place.
        Localization.LocalizationService.Instance.RegisterRoot(Root);

        // Clipboard capture starts with the overlay, not with the board: a history that only
        // begins once you open it is not a history.
        StartClips();
        StartTray();

        // The silhouette is drawn from one outline that must match the window's own size, and the
        // window is resized for every state the shell has.
        Root.SizeChanged += (_, _) => UpdateSilhouette();
        UpdateSilhouette();

        // The XAML island's child windows exist now that the tree has been laid out; each needs the
        // empty class brush or it paints its own white behind the translucent shell.
        WindowTransparency.ApplyToChildren(_hwnd);

        // TextBox handles PointerPressed internally, so subscribe with handledEventsToo.
        NoteBox.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler(OnTextSurfacePressed), true);
        AddTaskBox.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler(OnTextSurfacePressed), true);

        _loadingNote = true;
        NoteBox.Text = ViewModel.NoteText;
        _loadingNote = false;

        _pointerProbe.SetWindowBounds(_overlay.IsVisible ? _geometry.Bounds : default);

        ViewModel.CardLayoutChanged += OnCardLayoutChanged;
        SelectTab(ShellTab.Workspace);
        ApplyCardLayout();

        // Task reminder banners: the clock runs while the app does, and every button on the banner
        // comes back through the same activation event.
        _notifications.TryRegister();
        _notifications.Activated += OnReminderActivated;
        _taskReminders = new TaskReminderService(ViewModel, _notifications, DispatcherQueue);
        _taskReminders.Start();
    }

    private void OnPillPointerEntered(object sender, PointerRoutedEventArgs e) => Expand();

    private void OnWorkspacePointerEntered(object sender, PointerRoutedEventArgs e) => CancelCollapse();

    private void OnWorkspacePointerExited(object sender, PointerRoutedEventArgs e) => ScheduleCollapse();

    private void OnCloseClick(object sender, RoutedEventArgs e) => Collapse(hideAfter: false);

    /// <summary>
    /// The bell on a row. Presets instead of a picker: a reminder is usually "soon", and a time
    /// picker inside a 34-pixel row is a fight the user does not need.
    /// </summary>
    /// <summary>Play on a row: bind the session to that task, length and all.</summary>
    /// <summary>The join card's button: open the meeting in the client that owns it.</summary>
    private async void OnJoinMeetingClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel.JoinableEvent?.Meeting is not { } meeting)
        {
            return;
        }

        try
        {
            await global::Windows.System.Launcher.LaunchUriAsync(meeting.LaunchUri);
        }
        catch (Exception ex)
        {
            AppLogger.Log("The meeting could not be opened", ex);
        }
    }

    private void OnTaskPlayClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: TaskRow row })
        {
            ViewModel.StartFocusForTask(row);
        }
    }

    /// <summary>How long a focus session for this row should run.</summary>
    private void OnTaskFocusTimeClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: TaskRow row } target)
        {
            return;
        }

        var flyout = new MenuFlyout();

        void Add(string label, int? minutes)
        {
            var item = new MenuFlyoutItem { Text = label };
            item.Click += async (_, _) => await ViewModel.SetFocusMinutesAsync(row, minutes);
            flyout.Items.Add(item);
        }

        Add("15 minutes", 15);
        Add("25 minutes", 25);
        Add("45 minutes", 45);
        Add("60 minutes", 60);

        if (row.HasFocusMinutes)
        {
            flyout.Items.Add(new MenuFlyoutSeparator());
            Add("Use the default length", null);
        }

        flyout.ShowAt(target);
    }

    /// <summary>
    /// The bug button: a mail to the address the project publishes, with the version and the OS
    /// already filled in. Everything else in the body is a heading waiting for a sentence.
    /// </summary>
    /// <remarks>
    /// The launch is quiet on purpose. A machine with no mail client is not a failure the person
    /// can fix from here, so the address goes to the clipboard and the log gets the reason.
    /// </remarks>
    private async void OnBugReportClick(object sender, RoutedEventArgs e)
    {
        var version = BugReport.VersionText(typeof(MainWindow).Assembly.GetName().Version);
        var os = BugReportLauncher.OsDescription();
        var outcome = await BugReportLauncher.SendAsync(BugReport.Mailto(version, os), BugReport.Address);

        if (outcome != BugReportOutcome.AddressCopied)
        {
            return;
        }

        // A flyout on the button itself: the button is where the person just clicked, and a
        // dialog for a copied address would be louder than the problem.
        var notice = new Flyout
        {
            Content = new TextBlock
            {
                Text = Loc.T(
                    "mainwindow.bug-report-no-mail-client",
                    "No mail app is set up on this PC, so {address} is on the clipboard instead.",
                    new { address = BugReport.Address }),
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 280,
            },
        };

        notice.ShowAt(sender as FrameworkElement ?? Root);
    }

    /// <summary>The loop badge opens the cadences; the rule is stored as an RFC 5545 RRULE.</summary>
    private void OnTaskRepeatClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: TaskRow row } target)
        {
            return;
        }

        var flyout = new MenuFlyout();

        void Add(string label, string? rrule)
        {
            var item = new MenuFlyoutItem { Text = label };
            item.Click += async (_, _) => await ViewModel.SetRepeatAsync(row, rrule);
            flyout.Items.Add(item);
        }

        Add(Loc.T("recurrence.every-day", "Every day"), RecurrenceRules.Daily);
        Add(Loc.T("recurrence.every-weekday", "Every weekday"), RecurrenceRules.Weekdays);
        Add(Loc.T("recurrence.every-week", "Every week"), RecurrenceRules.Weekly);
        Add(Loc.T("recurrence.every-month", "Every month"), RecurrenceRules.Monthly);

        if (row.IsRepeating)
        {
            flyout.Items.Add(new MenuFlyoutSeparator());
            Add(Loc.T("recurrence.no-repeat", "No repeat"), null);
        }

        flyout.ShowAt(target);
    }

    private void OnTaskReminderClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: TaskRow row } target)
        {
            return;
        }

        var now = DateTime.Now;
        var flyout = new MenuFlyout();

        void Add(string label, DateTime? at)
        {
            var item = new MenuFlyoutItem { Text = label };
            item.Click += async (_, _) =>
            {
                await ViewModel.SetReminderAsync(row, at);
                _taskReminders?.Check();
            };
            flyout.Items.Add(item);
        }

        Add($"In 15 minutes ({ReminderTiming.Label(ReminderTiming.Resolve(now, ReminderPreset.InFifteenMinutes))})", ReminderTiming.Resolve(now, ReminderPreset.InFifteenMinutes));
        Add($"In 1 hour ({ReminderTiming.Label(ReminderTiming.Resolve(now, ReminderPreset.InOneHour))})", ReminderTiming.Resolve(now, ReminderPreset.InOneHour));
        Add($"In 3 hours ({ReminderTiming.Label(ReminderTiming.Resolve(now, ReminderPreset.InThreeHours))})", ReminderTiming.Resolve(now, ReminderPreset.InThreeHours));
        Add($"This evening ({ReminderTiming.Label(ReminderTiming.Resolve(now, ReminderPreset.ThisEvening))})", ReminderTiming.Resolve(now, ReminderPreset.ThisEvening));
        Add($"Tomorrow morning ({ReminderTiming.Label(ReminderTiming.Resolve(now, ReminderPreset.TomorrowMorning))})", ReminderTiming.Resolve(now, ReminderPreset.TomorrowMorning));

        if (row.HasReminder)
        {
            flyout.Items.Add(new MenuFlyoutSeparator());
            Add("Clear reminder", null);
        }

        flyout.ShowAt(target);
    }

    private void OnReminderActivated(object? sender, ReminderActivationEventArgs args) =>
        // The activation arrives on the notification thread; the task list lives on the UI thread.
        DispatcherQueue.TryEnqueue(() => _ = HandleReminderAsync(args));

    private async Task HandleReminderAsync(ReminderActivationEventArgs args)
    {
        var reminders = _taskReminders;
        if (reminders is null)
        {
            return;
        }

        switch (args.Action)
        {
            case ReminderAction.Complete:
                await reminders.CompleteAsync(args.TaskId);
                break;

            case ReminderAction.SnoozeShort:
                await reminders.SnoozeAsync(args.TaskId, ReminderTiming.SnoozeMinutes);
                break;

            case ReminderAction.SnoozeLong:
                await reminders.SnoozeAsync(args.TaskId, ReminderTiming.LongSnoozeMinutes);
                break;

            default:
                Expand();
                SelectTab(ShellTab.Workspace);
                break;
        }
    }

    private void OnTimerToggleClick(object sender, RoutedEventArgs e) => ViewModel.Timer.Toggle();

    private void OnTimerResetClick(object sender, RoutedEventArgs e) => ViewModel.Timer.Reset();

    private void OnRefreshAgendaClick(object sender, RoutedEventArgs e) =>
        _ = ViewModel.RefreshAgendaAsync(force: true);

    /// <summary>
    /// Explicit focus opt-in: the window is non-activating, so a text field only takes keyboard
    /// focus when the user actually clicks it.
    /// </summary>
    private void OnTextSurfacePressed(object sender, PointerRoutedEventArgs e)
    {
        _focusGate.BeginInteractive();

        if (sender is TextBox box)
        {
            box.Focus(FocusState.Programmatic);
        }
    }

    private async void OnSetDurationClick(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuFlyoutItem { Tag: string tag })
        {
            return;
        }

        if (tag == "custom")
        {
            var input = new TextBox
            {
                PlaceholderText = Loc.T("mainwindow.custom-duration-prompt", "Minutes (1–180)"),
                Width = 160,
            };
            var error = new TextBlock
            {
                Text = Loc.T("mainwindow.custom-duration-invalid", "Enter a whole number from 1 to 180."),
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Visibility = Visibility.Collapsed,
            };
            var panel = new StackPanel { Spacing = 8 };
            panel.Children.Add(input);
            panel.Children.Add(error);

            var dialog = new ContentDialog
            {
                Title = Loc.T("mainwindow.set-time", "Set time"),
                Content = panel,
                PrimaryButtonText = Loc.T("common.done", "Done"),
                CloseButtonText = Loc.T("common.cancel", "Cancel"),
                DefaultButton = ContentDialogButton.Primary,
                XamlRoot = Content.XamlRoot,
            };

            var custom = 0;
            // Keep the dialog open on a bad value so the person can fix it instead of the
            // box closing with no effect.
            dialog.PrimaryButtonClick += (_, args) =>
            {
                if (FocusDurations.TryParseCustom(input.Text, out var minutes))
                {
                    custom = minutes;
                    return;
                }

                args.Cancel = true;
                error.Visibility = Visibility.Visible;
            };

            if (await dialog.ShowAsync() != ContentDialogResult.Primary || custom == 0)
            {
                return;
            }

            ViewModel.SetDefaultFocusMinutes(custom);
            return;
        }

        if (int.TryParse(tag, out var value))
        {
            ViewModel.SetDefaultFocusMinutes(value);
        }
    }

    /// <summary>
    /// Live feedback for the quick-add line: the words the parser recognises are echoed in green,
    /// and what they mean - "Tomorrow · 17:00" - sits beside them. Nothing is written until Enter,
    /// so a half-typed date never changes the task being made.
    /// </summary>
    private void OnAddTaskTextChanged(object sender, TextChangedEventArgs e)
    {
        var typed = AddTaskBox.Text ?? string.Empty;

        if (typed.Trim().Length == 0)
        {
            QuickAddHint.Visibility = Visibility.Collapsed;
            return;
        }

        var now = DateTime.Now;
        var parsed = QuickAddParser.Parse(typed, now);
        var spans = QuickAddParser.PreviewSpans(typed);

        if (parsed.Deadline is not { } deadline)
        {
            QuickAddHint.Visibility = Visibility.Collapsed;
            return;
        }

        var phrase = spans.Count > 0 && spans[0].Start + spans[0].Length <= typed.Length
            ? typed.Substring(spans[0].Start, spans[0].Length).Trim()
            : string.Empty;

        QuickAddPhrase.Text = phrase;
        QuickAddWhen.Text = (phrase.Length > 0 ? "\u2192 " : string.Empty) + QuickAddParser.Describe(deadline, now);
        QuickAddHint.Visibility = Visibility.Visible;
    }

    private void OnAddTaskKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Enter)
        {
            return;
        }

        e.Handled = true;
        var text = AddTaskBox.Text;
        AddTaskBox.Text = string.Empty;
        _ = ViewModel.AddTaskOnSelectedDayAsync(text);
    }

    /// <summary>
    /// Keeps the seven chart columns evenly spread as the card resizes (DPI change, card width):
    /// the bars and the axis labels then stay aligned with the plot's hairline grid.
    /// </summary>
    private void OnChartPlotSizeChanged(object sender, SizeChangedEventArgs e) =>
        Insights.SetChartWidth(e.NewSize.Width);

    private void OnDeleteTaskClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: TaskRow row })
        {
            _ = ViewModel.DeleteTaskAsync(row);
        }
    }

    private void OnNoteTextChanged(object sender, TextChangedEventArgs e)
    {
        if (_loadingNote)
        {
            return;
        }

        ViewModel.OnNoteChanged(NoteBox.Text ?? string.Empty);
    }

    /// <summary>Ctrl+Enter promotes the caret's line out of the note and into Tasks.</summary>
    private void OnNoteKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Enter)
        {
            return;
        }

        var control = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control);
        if ((control & CoreVirtualKeyStates.Down) != CoreVirtualKeyStates.Down)
        {
            return;
        }

        e.Handled = true;

        var text = NoteBox.Text ?? string.Empty;
        var caret = Math.Clamp(NoteBox.SelectionStart, 0, text.Length);

        var lineStart = caret > 0 ? text.LastIndexOf('\n', caret - 1) + 1 : 0;
        var lineEnd = text.IndexOf('\n', caret);
        if (lineEnd < 0)
        {
            lineEnd = text.Length;
        }

        var line = text.Substring(lineStart, lineEnd - lineStart).Trim();
        if (line.Length == 0)
        {
            return;
        }

        // Swallow the newline that separated the promoted line from the rest of the note.
        var cutLength = lineEnd - lineStart;
        if (lineEnd < text.Length)
        {
            cutLength++;
        }

        var remaining = text.Remove(lineStart, cutLength);

        _loadingNote = true;
        NoteBox.Text = remaining;
        NoteBox.SelectionStart = Math.Min(lineStart, remaining.Length);
        _loadingNote = false;

        ViewModel.OnNoteChanged(remaining);
        _ = ViewModel.AddTaskOnSelectedDayAsync(line);
    }

    private void OnDismissBannerClick(object sender, RoutedEventArgs e) => ViewModel.DismissBanner();

    /// <summary>
    /// Starts Windows Voice Typing into the Add-a-task box. The box is both the focus target and
    /// the field where dictated text lands, so we focus it first then synthesize the Win+H chord.
    /// </summary>
    private async void OnTaskDictationClick(object sender, RoutedEventArgs e)
    {
        AppLogger.Log("OnTaskDictationClick entered");
        _focusGate.BeginInteractive();

        var gotFocus = AddTaskBox.Focus(FocusState.Programmatic);
        AppLogger.Log("OnTaskDictationClick AddTaskBox.Focus returned " + gotFocus);

        if (gotFocus)
        {
            await StartDictationAsync(AddTaskBox);
        }
    }

    /// <summary>
    /// Starts Windows Voice Typing into the note box. Same pattern: focus the editable field,
    /// then toggle Voice Typing so Windows writes the transcript into the caret position.
    /// </summary>
    private async void OnNoteDictationClick(object sender, RoutedEventArgs e)
    {
        AppLogger.Log("OnNoteDictationClick entered");
        _focusGate.BeginInteractive();

        var gotFocus = NoteBox.Focus(FocusState.Programmatic);
        AppLogger.Log("OnNoteDictationClick NoteBox.Focus returned " + gotFocus);

        if (gotFocus)
        {
            await StartDictationAsync(NoteBox);
        }
    }

    /// <summary>
    /// Tries in-app dictation first and falls back to Windows Voice Typing (Win + H) whenever the
    /// recognizer is unavailable, the microphone is denied, or a policy blocks it. A dictation
    /// button must always do something audible to the user; it must never be a dead control.
    /// </summary>
    private async Task StartDictationAsync(TextBox target)
    {
        var plan = DictationFallback.For(await _dictation.ToggleAsync(target));

        if (!plan.UseWindowsVoiceTyping)
        {
            return;
        }

        if (plan.Banner is not null)
        {
            ViewModel.ShowMessage(plan.Banner);
        }

        if (plan.LogMessage is not null)
        {
            AppLogger.Log(plan.LogMessage);
        }

        // The field already has focus, so Windows writes the transcript into the caret position.
        DictationInput.Start();
        target.Focus(FocusState.Programmatic);
    }

    // ======================================================================================
    // Shell tabs and card layout
    // ======================================================================================

    private enum ShellTab
    {
        Workspace,
        Week,
        Clips,
        Insights,
        Wrap,
    }

    private void OnWorkspaceTabClick(object sender, RoutedEventArgs e) => SelectTab(ShellTab.Workspace);

    /// <summary>The dozing-off button: the evening wrap-up, on demand.</summary>
    private async void OnWrapClick(object sender, RoutedEventArgs e) => await OpenWrapAsync();

    private async Task OpenWrapAsync()
    {
        if (_wrapView is null)
        {
            _wrapView = new WrapView(ViewModel);
            _wrapView.DismissRequested += (_, _) =>
            {
                _wrapPromptOpen = false;
                SelectTab(ShellTab.Workspace);
            };
            Grid.SetRow(_wrapView, 1);
            ShellContent.Children.Add(_wrapView);
        }

        await ViewModel.LoadJournalAsync();
        _wrapView.Refresh();
        SelectTab(ShellTab.Wrap);
    }

    private void OnInsightsTabClick(object sender, RoutedEventArgs e) => SelectTab(ShellTab.Insights);

    /// <summary>
    /// Writes the Insights window to the file the person picks. The card is refreshed first so the
    /// file and the chart describe the same seven days. CSV and JSON carry the same daily rows;
    /// JSON adds the summary the card shows above them.
    /// </summary>
    private async void OnExportInsightsClick(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuFlyoutItem { Tag: string tag })
        {
            return;
        }

        var csv = string.Equals(tag, "csv", StringComparison.OrdinalIgnoreCase);

        try
        {
            await ViewModel.RefreshInsightsAsync();
        }
        catch (Exception ex)
        {
            AppLogger.Log("Insights refresh before export failed", ex);
        }

        var report = Insights.CurrentReport;
        var extension = csv ? ".csv" : ".json";

        try
        {
            var picker = new FileSavePicker
            {
                SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
                SuggestedFileName = InsightsExport.SuggestedFileName(report.WindowEnd),
            };
            InitializeWithWindow.Initialize(picker, _hwnd);
            picker.FileTypeChoices.Add(csv ? "CSV" : "JSON", new List<string> { extension });

            var file = await picker.PickSaveFileAsync();
            if (file is null)
            {
                return;
            }

            var text = csv ? InsightsExport.ToCsv(report) : InsightsExport.ToJson(report);
            await FileIO.WriteTextAsync(file, text, UnicodeEncoding.Utf8);
            ViewModel.ShowMessage(Loc.T(
                "insightsview.export-saved",
                "Insights exported to {name}",
                new { name = file.Name }));
        }
        catch (Exception ex)
        {
            AppLogger.Log("Insights export failed", ex);
            ViewModel.ReportProblem(Loc.T(
                "insightsview.export-failed",
                "Insights could not be exported. Check the folder and try again."));
        }
    }

    /// <summary>The empty workspace's door into the card list, which lives in Settings now.</summary>
    private void OnOpenCardSettingsClick(object sender, RoutedEventArgs e)
    {
        OpenSettings();
        _settingsWindow?.ShowSection("workspace");
    }

    /// <summary>Swaps the views and keeps the segmented control in sync.</summary>
    private void SelectTab(ShellTab tab)
    {
        // Choosing a tab is the user taking over from the automatic sheet.
        if (tab != ShellTab.Wrap)
        {
            _wrapPromptOpen = false;
        }

        WorkspaceView.Visibility = tab == ShellTab.Workspace ? Visibility.Visible : Visibility.Collapsed;
        InsightsView.Visibility = tab == ShellTab.Insights ? Visibility.Visible : Visibility.Collapsed;

        if (_weekView is not null)
        {
            _weekView.Visibility = tab == ShellTab.Week ? Visibility.Visible : Visibility.Collapsed;
        }

        if (_clipsView is not null)
        {
            _clipsView.Visibility = tab == ShellTab.Clips ? Visibility.Visible : Visibility.Collapsed;
        }

        if (_wrapView is not null)
        {
            _wrapView.Visibility = tab == ShellTab.Wrap ? Visibility.Visible : Visibility.Collapsed;
        }

        ShellContent.Height = tab switch
        {
            ShellTab.Workspace => WorkspaceContentHeight + _workspaceExtraHeight,
            ShellTab.Week => WeekContentHeight,
            ShellTab.Clips => ClipsContentHeight,
            ShellTab.Insights => InsightsContentHeight,
            ShellTab.Wrap => 440,
            _ => WorkspaceContentHeight,
        };

        if (_state == OverlayState.Expanded)
        {
            WorkspaceSurface.Height = DesiredShellHeight;
            FitShell(ExpandedWidth, DesiredShellHeight, NotchSilhouette.BodyCornerRadius);
            _pointerProbe.SetWindowBounds(_geometry.Bounds);
        }

        StyleTab(WorkspaceTabButton, tab == ShellTab.Workspace);
        StyleTab(WeekTabButton, tab == ShellTab.Week);
        StyleTab(InsightsTabButton, tab == ShellTab.Insights);

        if (tab == ShellTab.Week)
        {
            // Re-read the workspace on every visit: tasks change while another tab is showing.
            _weekView?.Refresh();
        }

        if (tab == ShellTab.Insights)
        {
            // Re-read the window on every open: tasks and focus sessions may have changed while
            // another tab was showing.
            _ = ViewModel.RefreshInsightsAsync();
        }
    }

    private static void StyleTab(Button button, bool isActive)
    {
        // Palette brushes, not literals: a selected tab is a palette surface and its label has to
        // be the palette's shell ink, not whatever white looked right on Paper.
        button.Background = isActive
            ? (Brush)Application.Current.Resources["GungunTabActiveBrush"]
            : new SolidColorBrush(Colors.Transparent);
        button.Foreground = isActive
            ? (Brush)Application.Current.Resources["GungunTabActiveTextBrush"]
            : (Brush)Application.Current.Resources["GungunTabInactiveTextBrush"];
    }

    private void OnCardLayoutChanged(object? sender, EventArgs e) => ApplyCardLayout();

    /// <summary>
    /// Rebuilds the card row from the saved order: hidden cards collapse, and the ones left get a
    /// weighted star column each. Because the columns share one row, the widths always add up to
    /// the lane - no card can push the row past the window, so there is no horizontal scrollbar.
    /// </summary>
    private void ApplyCardLayout()
    {
        foreach (var row in ViewModel.CardRows)
        {
            if (CardOf(row.Id) is { } card)
            {
                card.Visibility = row.IsVisible ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        ApplyCardLaneColumns();
    }

    /// <summary>Re-splits the lane with the weights as they are right now, without touching order.</summary>
    private void ApplyCardLaneColumns()
    {
        CardLane.ColumnDefinitions.Clear();

        var column = 0;
        foreach (var row in ViewModel.CardRows)
        {
            if (!row.IsVisible || CardOf(row.Id) is not { } card)
            {
                continue;
            }

            CardLane.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = new GridLength(LaneWeight(row.Id), GridUnitType.Star),
            });
            Grid.SetColumn(card, column);
            column++;
        }

        Grid.SetColumn(CardsEmptyCard, 0);
        Grid.SetColumnSpan(CardsEmptyCard, Math.Max(1, column));
    }

    private FrameworkElement? CardOf(string id) => id switch
    {
        WorkspaceSettings.TasksCard => TasksCard,
        WorkspaceSettings.TimerCard => TimerCard,
        WorkspaceSettings.NotesCard => NotesCard,
        WorkspaceSettings.EventsCard => EventsCard,
        _ => null,
    };

    /// <summary>The card's share of the lane: what it was dragged to, or an even split by default.</summary>
    private double LaneWeight(string id) =>
        _resizers.TryGetValue(id, out var resizer) && resizer.Weight is { } weight
            ? weight
            : CardSizing.DefaultWidth;

    private void OnFocusMinusClick(object sender, RoutedEventArgs e) => ViewModel.NudgeDefaultFocus(-5);
    private void OnFocusPlusClick(object sender, RoutedEventArgs e) => ViewModel.NudgeDefaultFocus(5);

    private void OnDayEndMinusClick(object sender, RoutedEventArgs e) => ViewModel.NudgeDayEndHour(-1);

    private void OnDayEndPlusClick(object sender, RoutedEventArgs e) => ViewModel.NudgeDayEndHour(1);

    private void OnRolloverMinusClick(object sender, RoutedEventArgs e) => ViewModel.NudgeRolloverHour(-1);

    private void OnRolloverPlusClick(object sender, RoutedEventArgs e) => ViewModel.NudgeRolloverHour(1);

    private void Quit()
    {
        // In Automatic mode a verified installer waiting in %TEMP% is used now, on the clean
        // exit the person actually asked for, rather than sprung on them at some later launch.
        if (UpdateService.Shared.IsReady && UpdateModes.IsAutomatic(ViewModel.Settings.UpdateMode))
        {
            if (RestartForUpdate())
            {
                return;
            }
        }

        try
        {
            ViewModel.FlushNoteOnExit();
        }
        catch (Exception ex)
        {
            AppLogger.Log("Note flush on quit failed", ex);
        }

        Dispose();
        Application.Current.Exit();
    }

    /// <summary>
    /// Leaves after a restore replaced the database under the running window: the loaded workspace
    /// no longer matches the file on disk, so the app closes and the person opens it again.
    /// </summary>
    internal void ExitAfterRestore()
    {
        Dispose();
        Application.Current.Exit();
    }

    /// <summary>
    /// Hands the process over to a verified setup: the note is flushed, the write-ahead log is
    /// checkpointed, the silent installer is started and this window goes away. Returns false
    /// when the installer is no longer on disk, so the caller can fall back to a normal exit.
    /// </summary>
    internal bool RestartForUpdate()
    {
        try
        {
            ViewModel.FlushNoteOnExit();
            ViewModel.CheckpointDatabase();
        }
        catch (Exception ex)
        {
            AppLogger.Log("Preparing for the update failed", ex);
        }

        // Keep a copy of the workspace before the installer swaps the program files. The next
        // launch restores it first, so an update that fails or crashes cannot leave a damaged
        // database or a half-written settings file behind. A failed backup is logged and does
        // not stop the update.
        var backup = Gungun.Services.Backup.PreUpdateBackup.Create(ViewModel.DataFolderPath);
        if (!backup.Success)
        {
            AppLogger.Log($"The update will continue without a pre-update backup: {backup.Error}");
        }

        if (!UpdateService.Shared.LaunchInstaller())
        {
            return false;
        }

        Dispose();
        Application.Current.Exit();
        return true;
    }

    // ======================================================================================
    // Teardown
    // ======================================================================================

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        if (_settingsWindow is not null)
        {
            _settingsWindow.Closed -= OnSettingsWindowClosed;
            _settingsWindow.Close();
            _settingsWindow = null;
        }

        if (_onboardingWindow is not null)
        {
            _onboardingWindow.Closed -= OnOnboardingClosed;
            _onboardingWindow.Close();
            _onboardingWindow = null;
        }

        if (_whatsNewWindow is not null)
        {
            _whatsNewWindow.Closed -= OnWhatsNewClosed;
            _whatsNewWindow.Close();
            _whatsNewWindow = null;
        }

        _wrapPromptTimer.Stop();
        _wrapPromptTimer.Tick -= OnWrapPromptTick;

        _collapseTimer.Stop();
        _hoverHoldTimer?.Stop();
        _agendaTimer.Stop();
        _syncTimer.Stop();
        _syncTimer.Tick -= OnSyncTimerTick;
        _fullscreenWatchdog?.Stop();
        if (_fullscreenWatchdog is not null)
        {
            _fullscreenWatchdog.Tick -= OnFullscreenWatchdog;
        }

        _collapseTimer.Tick -= OnCollapseTick;
        _agendaTimer.Tick -= OnAgendaTick;

        if (_media is not null)
        {
            _media.Changed -= OnMediaChanged;
            _media.Dispose();
            _media = null;
        }

        if (_privacy is not null)
        {
            _privacy.Changed -= OnPrivacyChanged;
            _privacy.Dispose();
            _privacy = null;
        }

        ViewModel.TouchpadSettingsChanged -= OnTouchpadSettingsChanged;
        _levels?.Unsubscribe(this);
        _hitTest?.Dispose();
        _hitTest = null;

        _edgeSlide?.Dispose();
        _edgeSlide = null;

        _hudWindow?.Dispose();
        _hudWindow = null;

        _clipOcr?.Dispose();
        _clipOcr = null;

        _pointerProbe.TriggerZoneEntered -= OnTriggerZoneEntered;
        _pointerProbe.PointerLeftWindow -= OnPointerLeftWindow;
        _pointerProbe.ShelfDragEntered -= OnShelfDragEntered;
        _pointerProbe.ShelfDragLeft -= OnShelfDragLeft;
        _pointerProbe.Dispose();

        _shelfWindow?.Close();

        _displays.DisplayChanged -= OnDisplayChanged;
        _displays.ObscuredChanged -= OnObscuredChanged;
        _displays.Dispose();
        _mcp?.Dispose();
        _mcp = null;
        ViewModel.McpSettingsChanged -= OnMcpSettingsChanged;

        _reminders.Due -= OnReminderDue;
        _reminders.Dispose();
        ViewModel.HoverToOpenChanged -= OnHoverToOpenChanged;
        SystemAppearanceService.Changed -= OnSystemAppearanceChanged;
        ViewModel.ShowPillChanged -= OnShowPillChanged;

        _router.HotKeyPressed -= OnHotKeyPressed;
        _router.ActivationChanged -= OnActivationChanged;
        _router.DpiChanged -= OnDpiChanged;
        _router.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        _router.EscapePressed -= OnEscapePressed;
        _router.TrayMessage -= OnTrayMessage;
        _tray?.Dispose();
        _tray = null;
        _router.Dispose();

        _hotKeys.Dispose();
        _focusGate.InteractiveChanged -= OnInteractiveChanged;
        _geometry.GeometryChanged -= OnGeometryChanged;
        _geometry.Dispose();
        _timer.SessionCompleted -= OnFocusTimerExpired;
        _timer.Dispose();
        _dictation.Dispose();
        _chime.Dispose();
    }
}
