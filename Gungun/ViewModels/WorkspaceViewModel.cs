using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Text.Json;
using System.Windows.Input;
using Gungun.Data;
using Gungun.Data.Entities;
using Gungun.Services.Tasks;
using Gungun.Services.Backup;
using Gungun.Pro.Categories;
using Gungun.Hooks;
using Gungun.Services;
using Gungun.Services.Entitlement;
using Gungun.Services.Calendar;
using Gungun.Settings;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

using Gungun.Localization;
namespace Gungun.ViewModels;

/// <summary>
/// State for the whole workspace: tasks, note, focus timer and the chosen day's agenda. Every mutation
/// writes through to SQLite and then updates the bound collections, so the UI is always a
/// projection of the database rather than a separate copy of it.
/// </summary>
public sealed class WorkspaceViewModel : ObservableObject
{
    private readonly WorkspaceRepository _repository;
    private readonly LinkedCalendarService _calendar;
    private readonly ReminderScheduler _reminders;
    private readonly DispatcherQueue _dispatcher;
    private readonly DispatcherQueueTimer _noteSaveTimer;

    private readonly DispatcherQueueTimer _joinTimer;

    private string _noteText = string.Empty;
    private bool _noteDirty;
    private string _lastLogged = string.Empty;
    private string _noteStatus = "Saved";
    private string _banner = string.Empty;
    private string _agendaHint = "Nothing scheduled today";

    internal WorkspaceViewModel(
        WorkspaceRepository repository,
        LinkedCalendarService calendar,
        ReminderScheduler reminders,
        FocusTimerService timer,
        DispatcherQueue dispatcher)
    {
        _repository = repository;
        _calendar = calendar;
        _reminders = reminders;
        _dispatcher = dispatcher;
        Timer = timer;

        Insights = new InsightsViewModel(repository, message => Banner = message);
        Timer.SessionCompleted += OnFocusSessionCompleted;

        _noteSaveTimer = dispatcher.CreateTimer();
        _noteSaveTimer.Interval = TimeSpan.FromMilliseconds(700);

        // The join card opens a five-minute window, so the countdown has to move on its own:
        // a cheap tick that only re-raises the banner's properties, never the network.
        _joinTimer = dispatcher.CreateTimer();
        _joinTimer.Interval = TimeSpan.FromSeconds(20);
        _joinTimer.IsRepeating = true;
        _joinTimer.Tick += (_, _) => NotifyJoinChanged();
        _joinTimer.Start();
        _noteSaveTimer.IsRepeating = false;
        _noteSaveTimer.Tick += OnNoteSaveTick;

        LoadSettings();
        CardRows.CollectionChanged += OnCardOrderChanged;
    }

    public ObservableCollection<TaskRow> Tasks { get; } = new();

    /// <summary>
    /// The tasks the card is showing right now: the chosen day's open tasks, or its completed
    /// tasks when the Completed view is open. Rebuilt from <see cref="Tasks"/> after every change.
    /// </summary>
    public ObservableCollection<TaskRow> VisibleTasks { get; } = new();

    /// <summary>Every category the user has made, oldest first. Free stops at two; Pro does not.</summary>
    public ObservableCollection<Category> Categories { get; } = new();

    private TaskSortMode _sortMode = TaskSortMode.DueDate;

    /// <summary>How the tasks card is read right now; kept for the session, not persisted.</summary>
    public TaskSortMode SortMode => _sortMode;

    public string SortLabel => TaskSorting.Label(_sortMode);

    private DateTime _selectedDate = DateTime.Today;
    private DateTime _calendarWeekStart = CalendarWeek.Start(DateTime.Today);

    /// <summary>The week the agenda cache holds, and its events. Never trusted across a week change.</summary>
    private DateTime _weekEventsStart = DateTime.MinValue;
    private IReadOnlyList<CalendarEvent> _weekEvents = Array.Empty<CalendarEvent>();
    private bool _followingCalendarWeek = true;

    /// <summary>The day the two date pickers agree on: what the tasks and the agenda are read for.</summary>
    public DateTime SelectedDate
    {
        get => _selectedDate;
        set
        {
            if (_selectedDate.Date == value.Date)
            {
                return;
            }

            _selectedDate = value.Date;
            OnPropertyChanged(nameof(SelectedDate));
            OnPropertyChanged(nameof(SelectedDateLabel));
            OnPropertyChanged(nameof(TaskCardTitle));
            RefreshTaskSummary();
            SelectedDateChanged?.Invoke(this, EventArgs.Empty);

            // Picking a day inside the visible week must not move the week; stepping out of it
            // (the tasks card's day chevrons, say) has to, or the chosen day would be invisible.
            if (!CalendarWeek.SameWeek(_selectedDate, _calendarWeekStart))
            {
                FollowCalendarWeek(_selectedDate);
            }
            else
            {
                ShowChosenDay();
            }
        }
    }

    public string SelectedDateLabel => DateStripLogic.MonthLabel(_selectedDate);

    /// <summary>Title above the day's tasks: only today calls them today's tasks.</summary>
    public string TaskCardTitle => _selectedDate.Date == DateTime.Today
        ? Loc.T("mainwindow.today-s-tasks", "Today's tasks")
        : Loc.T("mainwindow.tasks", "Tasks");

    /// <summary>The Monday of the week the Events card is showing. Never derived from the chosen day.</summary>
    public DateTime CalendarWeekStart => _calendarWeekStart;

    public string CalendarWeekLabel => CalendarWeek.Label(_calendarWeekStart);

    /// <summary>Raised when the week window moves, so the strip can redraw.</summary>
    public event EventHandler? CalendarWeekChanged;

    public void ShiftSelectedDate(int days) => SelectedDate = _selectedDate.AddDays(days);

    /// <summary>Raised when the chosen day moves, so the strip can redraw.</summary>
    public event EventHandler? SelectedDateChanged;

    /// <summary>
    /// Pages the Events card a week at a time. Landing back on the current week re-arms the
    /// automatic follow, so the card keeps up with Monday as it always would have.
    /// </summary>
    public void NudgeCalendarWeek(int weeks)
    {
        var next = CalendarWeek.Step(_calendarWeekStart, weeks);
        _followingCalendarWeek = CalendarWeek.SameWeek(next, DateTime.Today);
        SetCalendarWeek(next);
    }

    /// <summary>
    /// Called on the half-minute tick: the week window only moves on its own when the date has
    /// rolled over into a new week, which is what makes the card's Monday-through-Sunday range
    /// stable while the user is picking days inside it.
    /// </summary>
    public void RefreshCalendarWeek()
    {
        OnPropertyChanged(nameof(TaskCardTitle));
        if (_followingCalendarWeek && !CalendarWeek.SameWeek(_calendarWeekStart, DateTime.Today))
        {
            SetCalendarWeek(CalendarWeek.Start(DateTime.Today));
        }
    }

    /// <summary>Points the card at the week holding <paramref name="date"/>, and follows today if that is it.</summary>
    private void FollowCalendarWeek(DateTime date)
    {
        _followingCalendarWeek = CalendarWeek.SameWeek(date, DateTime.Today);
        SetCalendarWeek(date);
    }

    private void SetCalendarWeek(DateTime date)
    {
        var start = CalendarWeek.Start(date);
        if (start == _calendarWeekStart)
        {
            return;
        }

        _calendarWeekStart = start;
        OnPropertyChanged(nameof(CalendarWeekStart));
        OnPropertyChanged(nameof(CalendarWeekLabel));
        CalendarWeekChanged?.Invoke(this, EventArgs.Empty);

        // A new week means new days to list; a new day in the same week is already cached.
        _ = RefreshAgendaAsync();
    }

    /// <summary>Card id to height, as last committed. Empty means every card is at its natural size.</summary>
    public Dictionary<string, double> CardHeights { get; } = new(StringComparer.Ordinal);

    /// <summary>Widths the user dragged cards to; absent means "its natural width".</summary>
    /// <summary>Per-card lane weight, as dragged. A weight is a share of the row, not a pixel width.</summary>
    public Dictionary<string, double> CardWeights { get; } = new(StringComparer.Ordinal);

    public ObservableCollection<CalendarEventRow> Agenda { get; } = new();

    /// <summary>Seven-day momentum and chart data for the Insights tab.</summary>
    public InsightsViewModel Insights { get; }

    public FocusTimerService Timer { get; }

    public string NoteText
    {
        get => _noteText;
        set => SetProperty(ref _noteText, value);
    }

    public string NoteStatus
    {
        get => _noteStatus;
        private set => SetProperty(ref _noteStatus, value);
    }

    public string Banner
    {
        get => _banner;
        private set
        {
            if (SetProperty(ref _banner, value))
            {
                OnPropertyChanged(nameof(BannerVisibility));
            }
        }
    }

    public Visibility BannerVisibility =>
        string.IsNullOrWhiteSpace(_banner) ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>Surfaces a one-line message in the existing banner (dictation fallbacks, etc.).</summary>
    public void ShowMessage(string message) => Banner = message;

    /// <summary>Microphone state shown in Settings → Data &amp; Privacy; set by the window when it opens.</summary>
    public string MicrophoneStatusLabel { get; private set; } = "Checking…";

    public void SetMicrophoneStatus(string label)
    {
        MicrophoneStatusLabel = label;
        OnPropertyChanged(nameof(MicrophoneStatusLabel));
    }

    /// <summary>SQLCipher state of the local database, read from disk rather than assumed.</summary>
    public string DatabaseStatusLabel => DatabaseEncryption.Describe(_repository.DatabasePath);

    public string DataFolderPath => Path.GetDirectoryName(_repository.DatabasePath) ?? string.Empty;

    /// <summary>Re-reads the privacy labels (the window calls this when Settings opens).</summary>
    public void RefreshPrivacyLabels() => OnPropertyChanged(nameof(DatabaseStatusLabel));

    /// <summary>Re-reads the end-of-day wording, which counts down against the clock.</summary>
    public void RefreshWrapPrompt() => RaiseWrapPromptChanged();

    /// <summary>True when the tasks card is showing the chosen day's Completed view.</summary>
    private bool _showingCompleted;

    public bool ShowingCompletedTasks => _showingCompleted;

    /// <summary>"To do 4" chip in the tasks card: the chosen day's open tasks.</summary>
    public string TaskOpenChip =>
        Loc.T("workspace.to-do", "To do {count}", new { count = Tasks.Count(t => !t.IsCompleted && TaskDay.IsOn(t.Model, _selectedDate)) });

    /// <summary>"Completed 1" chip in the tasks card: the chosen day's finished tasks.</summary>
    public string TaskDoneChip =>
        Loc.T("workspace.completed-chip", "Completed {count}", new { count = Tasks.Count(t => t.IsCompleted && TaskDay.IsOn(t.Model, _selectedDate)) });

    private static readonly global::Windows.UI.Color ActiveChipFallback = global::Windows.UI.Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF);
    private static readonly global::Windows.UI.Color IdleChipFallback = global::Windows.UI.Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF);
    private static readonly global::Windows.UI.Color IdleChipTextFallback = global::Windows.UI.Color.FromArgb(0xFF, 0xF3, 0xF6, 0xF4);

    public Brush OpenChipBackground => ThemeBrushes.Of(
        _showingCompleted ? "GungunChipBrush" : "GungunChipActiveBrush",
        _showingCompleted ? IdleChipFallback : ActiveChipFallback);

    public Brush OpenChipForeground => ThemeBrushes.Of(
        _showingCompleted ? "GungunInkMutedBrush" : "GungunChipStrongTextBrush",
        IdleChipTextFallback);

    public Brush DoneChipBackground => ThemeBrushes.Of(
        _showingCompleted ? "GungunChipActiveBrush" : "GungunChipBrush",
        _showingCompleted ? ActiveChipFallback : IdleChipFallback);

    public Brush DoneChipForeground => ThemeBrushes.Of(
        _showingCompleted ? "GungunChipStrongTextBrush" : "GungunInkMutedBrush",
        IdleChipTextFallback);

    /// <summary>Opens the chosen day's To do list.</summary>
    public void ShowOpenTasks() => SetTaskPane(completed: false);

    /// <summary>Opens the chosen day's Completed list.</summary>
    public void ShowCompletedTasks() => SetTaskPane(completed: true);

    private void SetTaskPane(bool completed)
    {
        if (_showingCompleted == completed)
        {
            return;
        }

        _showingCompleted = completed;
        OnPropertyChanged(nameof(ShowingCompletedTasks));
        OnPropertyChanged(nameof(OpenChipBackground));
        OnPropertyChanged(nameof(OpenChipForeground));
        OnPropertyChanged(nameof(DoneChipBackground));
        OnPropertyChanged(nameof(DoneChipForeground));
        RefreshTaskSummary();
    }

    /// <summary>Headline of the timer card: whatever the user is working on right now.</summary>
    // ===== End-of-day wrap-up =====

    private string _wrapJournalText = string.Empty;

    public string WrapDayLabel =>
        Dates.When(DateShape.WeekdayDate, DayBoundary.DayOf(DateTime.Now, _settings.RolloverHour));

    /// <summary>Tomorrow, as the wrap-up's timeline plans it: the day after the one being wrapped up.</summary>
    public DateTime WrapTomorrow => DayBoundary.DayOf(DateTime.Now, _settings.RolloverHour).AddDays(1);

    public IReadOnlyList<TaskRow> WrapDone => Tasks
        .Where(row => row.IsCompleted && row.Model.CompletedAt is { } at && at >= DayBoundary.DayOf(DateTime.Now, _settings.RolloverHour))
        .ToList();

    public IReadOnlyList<TaskRow> WrapOpen => Tasks.Where(row => !row.IsCompleted).ToList();

    public string WrapJournalText
    {
        get => _wrapJournalText;
        set => _wrapJournalText = value ?? string.Empty;
    }

    public async Task LoadJournalAsync()
    {
        try
        {
            _wrapJournalText = await _repository
                .LoadJournalAsync(DayBoundary.DayKey(DateTime.Now, _settings.RolloverHour))
                .ConfigureAwait(true) ?? string.Empty;
        }
        catch (WorkspaceDataException ex)
        {
            ReportFailure(ex);
        }
    }

    public async Task SaveJournalAsync(string text)
    {
        _wrapJournalText = text ?? string.Empty;

        try
        {
            await _repository.SaveJournalAsync(DayBoundary.DayKey(DateTime.Now, _settings.RolloverHour), _wrapJournalText.Trim())
                .ConfigureAwait(true);
        }
        catch (WorkspaceDataException ex)
        {
            ReportFailure(ex);
        }
    }

    /// <summary>
    /// The wrap-up's plan for one task: tomorrow's start and how long it needs. One save covers
    /// both, so a failure cannot leave a deadline written and the length not.
    /// </summary>
    public async Task PlanAsync(TaskRow row, DateTime start, int minutes)
    {
        var previousDeadline = row.Model.Deadline;
        var previousMinutes = row.Model.FocusMinutes;

        try
        {
            row.Model.Deadline = start;
            row.ApplyFocusMinutes(minutes);
            await _repository.UpdateTaskAsync(row.Model);
            row.RefreshDeadline();
            RefreshTaskSummary();
        }
        catch (WorkspaceDataException ex)
        {
            row.Model.Deadline = previousDeadline;
            row.ApplyFocusMinutes(previousMinutes);
            row.RefreshDeadline();
            ReportFailure(ex);
        }
    }

    // ===== Local MCP server: status and the last few calls it served =====

    private string _mcpStatus = "Off — this server only exists while it is turned on.";

    private string _mcpToken = string.Empty;

    public string McpStatus => _mcpStatus;

    public ObservableCollection<string> McpLog { get; } = new();

    public void ReportMcpStatus(string status)
    {
        _mcpStatus = status;
        OnPropertyChanged(nameof(McpStatus));
    }

    /// <summary>
    /// Whether the loopback MCP listener exists at all. Off by default: a task-list endpoint is
    /// something a person turns on deliberately, not a socket every install carries around.
    /// </summary>
    public bool McpEnabled
    {
        get => _settings.McpEnabled;
        set
        {
            if (_settings.McpEnabled == value)
            {
                return;
            }

            _settings.McpEnabled = value;
            SaveSettings();
            OnPropertyChanged();
            McpSettingsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Raised so the host can start or retire the listener.</summary>
    public event EventHandler? McpSettingsChanged;

    /// <summary>
    /// Whether updates download in the background and install on the next clean exit. Two states on
    /// purpose: the pane shows Automatic and Manual as one choice, not a switch plus a dropdown, and
    /// this is the property both radio buttons bind to.
    /// </summary>
    public bool UpdateAutomatic
    {
        get => UpdateModes.IsAutomatic(_settings.UpdateMode);
        set
        {
            var mode = value ? UpdateModes.Automatic : UpdateModes.Manual;
            if (string.Equals(_settings.UpdateMode, mode, StringComparison.Ordinal))
            {
                return;
            }

            _settings.UpdateMode = mode;
            SaveSettings();
            OnPropertyChanged();
        }
    }
    /// <summary>The shared secret a client must send; shown in the AI &amp; MCP settings page.</summary>
    public string McpToken => _mcpToken;

    /// <summary>
    /// Mints a new token and seals it, then restarts the listener so the old one stops working. Every
    /// configured client has to be updated afterwards, which is the point of rotating.
    /// </summary>
    public void RotateMcpToken()
    {
        _mcpToken = Gungun.Pro.Mcp.McpTokenStore.Rotate();
        OnPropertyChanged(nameof(McpToken));
        McpSettingsChanged?.Invoke(this, EventArgs.Empty);
    }

    public void ReportMcpLog(string line)
    {
        McpLog.Insert(0, $"{DateTime.Now:h:mm:ss}  {line}");
        while (McpLog.Count > 5)
        {
            McpLog.RemoveAt(McpLog.Count - 1);
        }
    }

    /// <summary>
    /// The event worth joining right now: it names a meeting URL and starts within five minutes.
    /// The card is drawn from this one property so its title, countdown and button always agree.
    /// </summary>
    public CalendarEventRow? JoinableEvent => Agenda.FirstOrDefault(row => row.ShouldOfferJoin);

    public Visibility JoinBannerVisibility =>
        JoinableEvent is null ? Visibility.Collapsed : Visibility.Visible;

    public string JoinTitle => JoinableEvent?.Subject ?? string.Empty;

    public string JoinCountdown => JoinableEvent?.StartsInText ?? string.Empty;

    public string JoinLabel => JoinableEvent?.JoinLabel ?? "Join meeting";

    private void NotifyJoinChanged()
    {
        OnPropertyChanged(nameof(JoinBannerVisibility));
        OnPropertyChanged(nameof(JoinTitle));
        OnPropertyChanged(nameof(JoinCountdown));
        OnPropertyChanged(nameof(JoinLabel));
    }

    /// <summary>Which task the running session belongs to; null falls back to the first open one.</summary>
    private Guid? _focusTaskId;

    public string FocusTaskTitle =>
        FocusTask()?.Title ?? Loc.T("workspace.focus-session", "Focus session");

    private TaskRow? FocusTask() =>
        (_focusTaskId is { } id ? Tasks.FirstOrDefault(task => task.Id == id) : null)
        ?? Tasks.FirstOrDefault(task => !task.IsCompleted);

    private async Task PersistFocusMinutesAsync(TaskRow row)
    {
        try
        {
            await _repository.UpdateTaskAsync(row.Model);
        }
        catch (WorkspaceDataException ex)
        {
            ReportFailure(ex);
        }

        RefreshCapacity();
    }

    /// <summary>What the open tasks are asking of a day, for the capacity chip.</summary>
    public string CapacityLabel
    {
        get
        {
            var open = Tasks.Where(task => !task.IsCompleted && TaskDay.IsOn(task.Model, _selectedDate) && task.Model.FocusMinutes is > 0).ToList();
            if (open.Count == 0)
            {
                // Short enough to sit in the chip beside "To do 2" without an ellipsis.
                return Loc.T("workspace.no-estimates", "No estimates");
            }

            var planned = open.Sum(task => task.Model.FocusMinutes ?? 0);
            var done = open.Sum(task => task.Model.FocusMinutesDone);
            return $"{done / 60d:0.#}h / {planned / 60d:0.#}h";
        }
    }

    private void RefreshCapacity() => OnPropertyChanged(nameof(CapacityLabel));

    /// <summary>
    /// The play button on a row. The session takes the task's own length when it has one, so
    /// "Prep slides" can be a 45 minute session while the default stays 25.
    /// </summary>
    public void StartFocusForTask(TaskRow row)
    {
        _focusTaskId = row.Id;
        Timer.SetLength(TimeSpan.FromMinutes(row.Model.FocusMinutes ?? _settings.DefaultFocusMinutes));
        Timer.Start();
        OnPropertyChanged(nameof(FocusTaskTitle));
    }

    public async Task SetFocusMinutesAsync(TaskRow row, int? minutes)
    {
        var previous = row.Model.FocusMinutes;

        try
        {
            row.Model.FocusMinutes = minutes;
            await _repository.UpdateTaskAsync(row.Model);
            row.ApplyFocusMinutes(minutes);
            RefreshCapacity();
        }
        catch (WorkspaceDataException)
        {
            row.Model.FocusMinutes = previous;
            row.ApplyFocusMinutes(previous);
        }
    }

    public string TodayLabel => Dates.When(DateShape.FullDate, DateTime.Now);

    // ---- Insights -------------------------------------------------------------------

    public string CalendarState => _calendar.IsLinked
        ? Loc.T("calendar.on", "Calendar: On")
        : Loc.T("calendar.off", "Calendar: Off");

    /// <summary>Re-reads the seven-day window from SQLite and rebuilds the Insights card.</summary>
    public Task RefreshInsightsAsync() => Insights.RefreshAsync();

    /// <summary>Writes a task's logged focus time, used when importing or seeding history.</summary>
    public async Task SetFocusDoneAsync(TaskRow row, int minutes)
    {
        if (row.SetFocusDone(minutes))
        {
            await PersistFocusMinutesAsync(row).ConfigureAwait(true);
        }
    }

    /// <summary>A finished countdown becomes a row in FocusSessions, then the week is recounted.</summary>
    private void OnFocusSessionCompleted(int minutes)
    {
        // A session bound to a task credits that task's estimate, which is what the row's
        // "1/2" fraction and the capacity chip are counting.
        if (FocusTask() is { } focused && focused.AddFocusMinutes(minutes))
        {
            _ = PersistFocusMinutesAsync(focused);
        }

        _ = LogFocusSessionAsync(minutes);
    }

    private async Task LogFocusSessionAsync(int minutes)
    {
        try
        {
            await _repository.LogFocusSessionAsync(minutes, DateTime.Now);
            await Insights.RefreshAsync();
        }
        catch (WorkspaceDataException ex)
        {
            ReportFailure(ex);
        }
    }

    public string EmptyTasksText =>
        Tasks.Any(t => !t.IsCompleted && TaskDay.IsOn(t.Model, _selectedDate))
            ? Loc.T("workspace.empty-clear", "All clear. The hummingbird is perched.")
            : Loc.T("workspace.empty-resting", "The hummingbird is resting. Add the next thing that matters.");

    /// <summary>
    /// Shown only when the open list has no rows. The Completed view stays quiet when empty: its
    /// chip already reads "Completed 0".
    /// </summary>
    public Visibility EmptyTasksVisibility =>
        VisibleTasks.Count == 0 && !_showingCompleted ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>Whether the agenda is showing the machine's own day, which changes how the hint reads.</summary>
    private bool AgendaIsToday => CalendarWeek.SameDay(_selectedDate, DateTime.Today);

    public string AgendaFooter => _calendar.IsLinked
        ? $"{_calendar.ProviderName} {Loc.T("calendar.connected", "· Connected")}"
        : Loc.T("calendar.not-linked", "No calendar linked");

    public string NoteWordCount
    {
        get
        {
            var count = NoteText
                .Split(new[] { ' ', '\n', '\r', '\t' }, StringSplitOptions.RemoveEmptyEntries)
                .Length;
            return count == 1
                ? Loc.T("notes.word", "{count} word", new { count })
                : Loc.T("notes.words", "{count} words", new { count });
        }
    }

    public string AgendaHint
    {
        get => _agendaHint;
        private set => SetProperty(ref _agendaHint, value);
    }

    public Visibility AgendaEmptyVisibility =>
        Agenda.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

    public Visibility AgendaListVisibility =>
        Agenda.Count == 0 ? Visibility.Collapsed : Visibility.Visible;

    public async Task InitializeAsync()
    {
        var ready = await _repository.InitializeAsync();
        await ApplySyncedPreferencesAsync();
        if (!ready)
        {
            Banner = _repository.InitializationError
                ?? Loc.T("workspace.database-unavailable", "The local database could not be opened.");
        }

        try
        {
            var tasks = await _repository.LoadTasksAsync();
            Tasks.Clear();
            foreach (var task in tasks)
            {
                Tasks.Add(Attach(new TaskRow(task)));
            }

            // Do not clobber text the user typed while a background sync was running: keep
            // and re-save it instead of replacing it with the database copy.
            if (BackupAutomation.ShouldOverwriteNoteOnInitialize(_noteDirty))
            {
                NoteText = await _repository.LoadNoteAsync();
            }
            else
            {
                await SaveNoteNowAsync();
            }

            Categories.Clear();
            foreach (var category in await _repository.LoadCategoriesAsync())
            {
                Categories.Add(category);
            }

            CardHeights.Clear();
            foreach (var pair in await _repository.LoadCardHeightsAsync())
            {
                CardHeights[pair.Key] = pair.Value;
            }

            CardWeights.Clear();
            foreach (var pair in await _repository.LoadCardWeightsAsync())
            {
                CardWeights[pair.Key] = pair.Value;
            }

            ApplyCategoriesToRows();
            RaiseCategoryState();
        }
        catch (WorkspaceDataException ex)
        {
            ReportFailure(ex);
        }

        RefreshTaskSummary();
        await Insights.RefreshAsync();
        await RefreshAgendaAsync();
    }

    /// <summary>
    /// Reads the visible week, then lists the chosen day. The week is fetched once and kept, so
    /// picking another day is instant and offline; <paramref name="force"/> is for the refresh
    /// button, the agenda tick, and anything that changes which calendar is linked.
    /// </summary>
    public async Task RefreshAgendaAsync(bool force = false)
    {
        if (force || _weekEventsStart != _calendarWeekStart)
        {
            _weekEvents = await _calendar.GetRangeAsync(
                _calendarWeekStart,
                _calendarWeekStart.AddDays(CalendarWeek.DayCount));

            _weekEventsStart = _calendarWeekStart;
        }

        ShowChosenDay();
    }

    /// <summary>Filters the cached week down to the one day the strip is pointing at.</summary>
    private void ShowChosenDay()
    {
        Agenda.Clear();
        foreach (var item in _weekEvents)
        {
            if (CalendarWeek.CoversDay(item.Start, item.End, _selectedDate))
            {
                Agenda.Add(new CalendarEventRow(item, _reminders.Find(item.Id)?.LeadMinutes));
            }
        }

        AgendaHint = _calendar.IsLinked
            ? _calendar.LastError
                ?? (AgendaIsToday
                    ? Loc.T("calendar.none-today", "Nothing scheduled today")
                    : Loc.T("calendar.none-that-day", "Nothing scheduled that day"))
            : Loc.T("calendar.not-linked-hint", "No calendar linked. Link Google or Microsoft Calendar in Settings.");

        OnPropertyChanged(nameof(AgendaFooter));
        OnPropertyChanged(nameof(AgendaEmptyVisibility));
        OnPropertyChanged(nameof(AgendaListVisibility));
        OnPropertyChanged(nameof(JoinBannerVisibility));
        OnPropertyChanged(nameof(JoinTitle));
        OnPropertyChanged(nameof(JoinCountdown));
        OnPropertyChanged(nameof(JoinLabel));
        OnPropertyChanged(nameof(AgendaLinkVisibility));
        RaiseCalendarLinkState();
    }

    /// <summary>Adds a task with no day of its own: it lives in the Week inbox until it is given one.</summary>
    public Task<TaskRow?> AddTaskAsync(string title) => AddTaskCoreAsync(title, null, useChosenDay: false);

    /// <summary>Adds a task straight onto a day, which is what the week board's "+ Add task" does.</summary>
    public Task<TaskRow?> AddTaskAsync(string title, DateTime? deadline) =>
        AddTaskCoreAsync(title, deadline, useChosenDay: false);

    /// <summary>
    /// Adds a task from the tasks card: it belongs to the date the card is showing unless the line
    /// itself names a day ("call tomorrow at 3").
    /// </summary>
    public Task<TaskRow?> AddTaskOnSelectedDayAsync(string title) =>
        AddTaskCoreAsync(title, null, useChosenDay: true);

    private async Task<TaskRow?> AddTaskCoreAsync(string title, DateTime? deadline, bool useChosenDay)
    {
        var trimmed = (title ?? string.Empty).Trim();
        if (trimmed.Length == 0)
        {
            return null;
        }

        var model = new WorkspaceTask
        {
            Title = trimmed.Length > 500 ? trimmed[..500] : trimmed,
            CreatedAt = DateTime.Now,
        };

#if GUNGUN_PRO
        // Pro reads the line before it saves it: "Call the dentist tomorrow at 3pm" becomes a task
        // with a deadline, and the words that described the deadline leave the title alone.
        if (Entitlements.Current.IsPro)
        {
            var parsed = Pro.Nlp.QuickAddParser.Parse(trimmed, DateTime.Now);
            if (parsed.Matched && parsed.Title.Length > 0)
            {
                model.Title = parsed.Title.Length > 500 ? parsed.Title[..500] : parsed.Title;
                model.Deadline = parsed.Deadline;
            }
        }
#endif

        if (deadline is { } fixedDeadline)
        {
            model.Deadline = fixedDeadline;
        }
        else if (model.Deadline is null && useChosenDay)
        {
            model.Deadline = _selectedDate.Date + TaskDay.DefaultTime;
        }

        try
        {
            await _repository.AddTaskAsync(model);
            var row = Attach(new TaskRow(model));
            Tasks.Insert(0, row);
            RefreshTaskSummary();
            return row;
        }
        catch (WorkspaceDataException ex)
        {
            ReportFailure(ex);
            return null;
        }
    }

    /// <summary>
    /// Moves a task to a day, or back to the inbox when <paramref name="deadline"/> is null. The
    /// entity is updated first and the row only repainted once the write succeeded, so a failed drop
    /// cannot leave the board showing something the database never recorded.
    /// </summary>
    /// <summary>
    /// Sets or clears the banner time. Written the same way the deadline is: optimism on the row,
    /// rollback if SQLite refuses, because a bell that lies about a saved reminder is worse than none.
    /// </summary>
    public async Task SetReminderAsync(TaskRow row, DateTime? reminderAt)
    {
        var previous = row.Model.ReminderAt;

        try
        {
            row.Model.ReminderAt = reminderAt is { } at ? ReminderTiming.TrimSeconds(at) : null;
            await _repository.UpdateTaskAsync(row.Model);
            row.ApplyReminder(row.Model.ReminderAt);
        }
        catch (WorkspaceDataException)
        {
            row.Model.ReminderAt = previous;
            row.ApplyReminder(previous);
        }
    }

    public TaskRow? FindTask(Guid id) => Tasks.FirstOrDefault(row => row.Id == id);

    public async Task SetDeadlineAsync(TaskRow row, DateTime? deadline)
    {
        var previous = row.Model.Deadline;
        try
        {
            row.Model.Deadline = deadline;
            await _repository.UpdateTaskAsync(row.Model);
            row.RefreshDeadline();
            RefreshTaskSummary();
        }
        catch (WorkspaceDataException ex)
        {
            row.Model.Deadline = previous;
            row.RefreshDeadline();
            ReportFailure(ex);
        }
    }

    public async Task DeleteTaskAsync(TaskRow row)
    {
        try
        {
            await _repository.DeleteTaskAsync(row.Id);
            row.CompletionChanged -= OnCompletionChanged;
            Tasks.Remove(row);
            RefreshTaskSummary();
        }
        catch (WorkspaceDataException ex)
        {
            ReportFailure(ex);
        }
    }

    /// <summary>
    /// Completes the task the timer was running for — the open task at the top of the list, which
    /// is the same one <see cref="FocusTaskTitle"/> shows. Returns false when nothing was open.
    /// </summary>
    public bool CompleteFocusTask()
    {
        var row = FocusTask();
        if (row is null)
        {
            return false;
        }


        // The row setter persists both IsCompleted and CompletedAt via CompletionChanged.
        row.IsCompleted = true;
        return true;
    }

    public void OnNoteChanged(string text)
    {
        NoteText = text;
        _noteDirty = true;
        NoteStatus = "Saving…";
        OnPropertyChanged(nameof(NoteWordCount));
        _noteSaveTimer.Stop();
        _noteSaveTimer.Start();
    }

    public async Task SaveNoteNowAsync()
    {
        _noteSaveTimer.Stop();
        try
        {
            await _repository.SaveNoteAsync(NoteText);
            _noteDirty = false;
            NoteStatus = Loc.T("notes.saved", "Saved");
        }
        catch (WorkspaceDataException ex)
        {
            NoteStatus = Loc.T("notes.not-saved", "Not saved");
            ReportFailure(ex);
        }
    }

    /// <summary>
    /// The last write before the process ends. Synchronous on purpose: awaiting here would need the
    /// dispatcher that is already shutting down, which is what made quitting wait out a timeout.
    /// </summary>
    public void FlushNoteOnExit()
    {
        _noteSaveTimer.Stop();
        _repository.SaveNoteBlocking(NoteText);
        _noteDirty = false;
    }


    /// <summary>
    /// The database half of the same last moment: the updater is about to replace the program
    /// folder, and a write-ahead log left mid-merge is the one piece of user data that could be
    /// caught out by the swap. A failure is logged and does not stop the update.
    /// </summary>
    public void CheckpointDatabase()
    {
        try
        {
            _repository.CheckpointBlocking();
        }
        catch (Exception ex)
        {
            AppLogger.Log("The database could not be checkpointed before the update", ex);
        }
    }

    public void DismissBanner() => Banner = string.Empty;

    /// <summary>
    /// Appends a non-fatal startup problem to the banner without losing earlier ones, and writes the
    /// same text to the log: a problem the window mentions must not be invisible in the file a user
    /// hands over for support. The same message twice in a row is one log line - a startup that
    /// retries and fails the same way should not bury everything after it - while the banner still
    /// shows each arrival, because that is the user's live view of what is wrong.
    /// </summary>
    public void ReportProblem(string message)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return;
        }

        if (IsNew(message))
        {
            AppLogger.Log(message);
        }

        Banner = string.IsNullOrWhiteSpace(Banner) ? message : $"{Banner}  ·  {message}";
    }

    /// <summary>
    /// Answers whether this text is new since the last line, recording it when it is. The banner still
    /// shows every arrival; the log does not, because a startup that retries or an autosave that keeps
    /// hitting the same fault would otherwise bury everything after it.
    /// </summary>
    private bool IsNew(string text)
    {
        if (string.Equals(text, _lastLogged, StringComparison.Ordinal))
        {
            return false;
        }

        _lastLogged = text;
        return true;
    }

    /// <summary>
    /// A data-layer failure the window shows. The banner takes the same text the row used to put
    /// there - replace, not append - and the exception itself reaches the log, so a task that would
    /// not save or a journal line that would not load is not missing from the file a user hands over.
    /// </summary>
    /// <remarks>
    /// The line opens with a label, not the message: the logger already writes "label: type: message",
    /// so handing it <c>ex.Message</c> as the label printed the same sentence twice. The dedupe key is
    /// still the message, because that is what identifies the failure - a note save that keeps failing
    /// on a locked database fires every few seconds, and one line per attempt would roll a 1 MB log
    /// over in minutes.
    /// </remarks>
    private void ReportFailure(Exception ex)
    {
        Banner = ex.Message;

        if (IsNew(ex.Message))
        {
            AppLogger.Log("Workspace data failure", ex);
        }
    }

    private void OnNoteSaveTick(DispatcherQueueTimer sender, object args)
    {
        _ = SaveNoteNowAsync();
    }

    /// <summary>Called once a width drag ends; a drag itself never touches the database.</summary>
    public async Task SaveCardWeightAsync(string key, double weight)
    {
        CardWeights[key] = weight;

        try
        {
            await _repository.SaveCardWeightAsync(key, weight);
        }
        catch (WorkspaceDataException ex)
        {
            ReportFailure(ex);
        }
    }

    /// <summary>Called once a resize drag ends; a drag itself never touches the database.</summary>
    public async Task SaveCardHeightAsync(string key, double height)
    {
        CardHeights[key] = height;

        try
        {
            await _repository.SaveCardHeightAsync(key, height);
        }
        catch (WorkspaceDataException ex)
        {
            ReportFailure(ex);
        }
    }

    /// <summary>
    /// How many things land on a day: the tasks due then, plus today's calendar events, which is what
    /// the strip's dots are counting.
    /// </summary>
    public int ActivityOn(DateTime date)
    {
        var day = date.Date;
        var busy = Tasks.Count(row => row.Model.Deadline?.Date == day);

        if (day == DateTime.Today)
        {
            busy += Agenda.Count;
        }

        return busy;
    }

    private void ApplyCategoriesToRows()
    {
        var byId = Categories.ToDictionary(category => category.Id);
        foreach (var row in Tasks)
        {
            if (row.Model.CategoryId is { } id && byId.TryGetValue(id, out var category))
            {
                row.ApplyCategory(id, category.Name, category.Colour, CategoryGlyphOf(category));
            }
            else
            {
                row.ApplyCategory(null, null, -1, '\0');
            }
        }
    }

    /// <summary>Two free, unlimited with a licence. The number lives in one place on purpose.</summary>
    public int CategoryLimit => CategoryRules.LimitFor(Entitlements.Current.IsPro);

    public bool CanAddCategory => CategoryRules.CanAdd(Categories.Count, Entitlements.Current.IsPro);

    public string CategorySummary => CategoryRules.LimitMessage(Categories.Count, Entitlements.Current.IsPro);

    /// <summary>
    /// Adds a category unless the tier's ceiling is reached or the name is already used. Returns null
    /// when it refused, so callers can tell "nothing happened" from "saved".
    /// </summary>
    public async Task<Category?> AddCategoryAsync(string name)
    {
        var trimmed = CategoryRules.NormalizeName(name);
        if (trimmed.Length == 0 || !CanAddCategory)
        {
            return null;
        }

        if (Categories.Any(category => string.Equals(category.Name, trimmed, StringComparison.OrdinalIgnoreCase)))
        {
            return null;
        }

        var created = new Category
        {
            Name = trimmed,
            Colour = CategoryRules.NextColour(Categories.Select(category => category.Colour)),
            Glyph = CategoryGlyphs.For(trimmed).ToString(),
        };

        try
        {
            await _repository.AddCategoryAsync(created);
            Categories.Add(created);
            RaiseCategoryState();
            return created;
        }
        catch (WorkspaceDataException ex)
        {
            ReportFailure(ex);
            return null;
        }
    }

    public async Task RenameCategoryAsync(Category category, string name)
    {
        var trimmed = CategoryRules.NormalizeName(name);
        if (trimmed.Length == 0 || string.Equals(trimmed, category.Name, StringComparison.Ordinal))
        {
            return;
        }

        var previous = category.Name;
        category.Name = trimmed;

        try
        {
            await _repository.UpdateCategoryAsync(category);
            ApplyCategoriesToRows();
            RaiseCategoryState();
        }
        catch (WorkspaceDataException ex)
        {
            category.Name = previous;
            ReportFailure(ex);
        }
    }

    /// <summary>Removes the label; the tasks filed under it are unfiled, never deleted.</summary>
    public async Task DeleteCategoryAsync(Category category)
    {
        try
        {
            await _repository.DeleteCategoryAsync(category.Id);
            Categories.Remove(category);
            ApplyCategoriesToRows();
            RaiseCategoryState();
        }
        catch (WorkspaceDataException ex)
        {
            ReportFailure(ex);
        }
    }

    private static char CategoryGlyphOf(Category category) =>
        string.IsNullOrEmpty(category.Glyph) ? CategoryGlyphs.Fallback : category.Glyph[0];

    /// <summary>Changes how the list is read, without touching a single stored task.</summary>
    public void SetSortMode(TaskSortMode mode)
    {
        if (_sortMode == mode)
        {
            return;
        }

        _sortMode = mode;
        ApplySort();
        OnPropertyChanged(nameof(SortMode));
        OnPropertyChanged(nameof(SortLabel));
    }

    /// <summary>
    /// The one order the list is ever in. Completion, priority and category changes all come back
    /// here, so the card can never end up in a half-sorted state.
    /// </summary>
    private void ApplySort()
    {
        var ordered = TaskSorting.Apply(Tasks, _sortMode, KeyOf);

        for (var target = 0; target < ordered.Count; target++)
        {
            var current = Tasks.IndexOf(ordered[target]);
            if (current >= 0 && current != target)
            {
                Tasks.Move(current, target);
            }
        }

        RefreshTaskSummary();
    }

    private static SortKey KeyOf(TaskRow row) => new(
        row.Model.IsCompleted,
        row.Model.Priority,
        row.Model.Deadline,
        row.CategoryName,
        row.Model.CreatedAt);

    public async Task SetPriorityAsync(TaskRow row, TaskPriority priority)
    {
        try
        {
            await _repository.SetTaskPriorityAsync(row.Id, priority);
            row.ApplyPriority(priority);
            ApplySort();
        }
        catch (WorkspaceDataException ex)
        {
            ReportFailure(ex);
        }
    }

    public async Task AssignCategoryAsync(TaskRow row, Category? category)
    {
        try
        {
            await _repository.SetTaskCategoryAsync(row.Id, category?.Id);
            row.ApplyCategory(
                category?.Id,
                category?.Name,
                category?.Colour ?? -1,
                category is null ? '\0' : CategoryGlyphOf(category));
        }
        catch (WorkspaceDataException ex)
        {
            ReportFailure(ex);
        }
    }

    private void RaiseCategoryState()
    {
        OnPropertyChanged(nameof(Categories));
        OnPropertyChanged(nameof(CanAddCategory));
        OnPropertyChanged(nameof(CategorySummary));
        OnPropertyChanged(nameof(CategoryLimit));
    }

    /// <summary>
    /// Rows whose next instance is being written right now. Two quick completions of the same
    /// repeating task would otherwise both read the same empty SpawnedTaskId before either saved it.
    /// </summary>
    private readonly HashSet<Guid> _spawning = new();

    private TaskRow Attach(TaskRow row)
    {
        row.CompletionChanged += OnCompletionChanged;
        return row;
    }

    private void OnCompletionChanged(object? sender, EventArgs e)
    {
        if (sender is not TaskRow row)
        {
            return;
        }

        _ = PersistCompletionAsync(row);
        Gungun.Services.UiThread.Post(_dispatcher, () => Reorder(row), "WorkspaceViewModel: reorder after completion");
    }

    private async Task PersistCompletionAsync(TaskRow row)
    {
        try
        {
            // Completion owns its own timestamp: write both fields in one repository call so the
            // chart's day grouping can never disagree with the checkbox.
            await _repository.SetTaskCompletionAsync(row.Id, row.IsCompleted);

            if (row.IsCompleted)
            {
                await SpawnNextOccurrenceAsync(row);
            }

            if (Insights.IsLoaded)
            {
                await Insights.RefreshAsync();
            }
        }
        catch (WorkspaceDataException ex)
        {
            ReportFailure(ex);
        }
    }

    /// <summary>
    /// Checking off a repeating task writes the next instance. The finished row stays as the log
    /// entry it now is; the clone carries the same rule, category and priority forward, and takes
    /// the next date the RRULE names after today.
    /// </summary>
    private async Task SpawnNextOccurrenceAsync(TaskRow row)
    {
        if (row.Model.RRule is not { Length: > 0 } rrule || !_spawning.Add(row.Id))
        {
            return;
        }

        try
        {
            // One pending instance per rule: re-ticking the parent, or completing it from a reminder
            // banner, must not add a second copy of tomorrow. A clone that was deleted is simply
            // gone from the list, which is why "not found" reads as "spawn again".
            var spawned = row.Model.SpawnedTaskId is { } existingId
                ? Tasks.FirstOrDefault(task => task.Id == existingId)
                : null;

            if (!RecurrenceSpawn.ShouldSpawn(rrule, spawned is { IsCompleted: false }))
            {
                return;
            }

            var anchor = row.Model.Deadline ?? DateTime.Now;
            if (RecurrenceRules.NextAfter(rrule, anchor, DateTime.Now) is not { } next)
            {
                return;
            }

            var clone = new WorkspaceTask
            {
                Title = row.Title,
                CategoryId = row.Model.CategoryId,
                Priority = row.Model.Priority,
                RRule = rrule,
                Deadline = next,
            };

            // The pointer is saved before the clone: if either write fails, this row points at a
            // task that does not exist, which counts as deleted and is replaced next time, rather
            // than leaving a copy of tomorrow that nothing remembers making.
            row.Model.SpawnedTaskId = clone.Id;
            await _repository.UpdateTaskAsync(row.Model);
            await _repository.AddTaskAsync(clone);

            Tasks.Add(Attach(new TaskRow(clone)));
            ApplySort();
            RefreshTaskSummary();
        }
        catch (WorkspaceDataException ex)
        {
            ReportFailure(ex);
        }
        finally
        {
            _spawning.Remove(row.Id);
        }
    }

    /// <summary>Sets or clears the repeat rule; the next instance is only born on completion.</summary>
    public async Task SetRepeatAsync(TaskRow row, string? rrule)
    {
        var previous = row.Model.RRule;

        try
        {
            row.Model.RRule = rrule;
            await _repository.UpdateTaskAsync(row.Model);
            row.ApplyRepeat(rrule);
        }
        catch (WorkspaceDataException)
        {
            row.Model.RRule = previous;
            row.ApplyRepeat(previous);
        }
    }

    /// <summary>Keeps completed items sunk to the bottom of the list.</summary>
    private void Reorder(TaskRow row) => ApplySort();

    /// <summary>
    /// Rebuilds the card's visible list for the chosen day and the open or completed view, in the
    /// same order as <see cref="Tasks"/>.
    /// </summary>
    private void RefreshVisibleTasks()
    {
        var day = _selectedDate.Date;
        var completed = _showingCompleted;
        var wanted = Tasks
            .Where(row => row.IsCompleted == completed && TaskDay.IsOn(row.Model, day))
            .ToList();

        if (VisibleTasks.SequenceEqual(wanted))
        {
            return;
        }

        VisibleTasks.Clear();
        foreach (var row in wanted)
        {
            VisibleTasks.Add(row);
        }
    }

    private void RefreshTaskSummary()
    {
        RefreshVisibleTasks();
        RefreshCapacity();
        OnPropertyChanged(nameof(TaskOpenChip));
        OnPropertyChanged(nameof(TaskDoneChip));
        OnPropertyChanged(nameof(FocusTaskTitle));
        OnPropertyChanged(nameof(EmptyTasksText));
        OnPropertyChanged(nameof(EmptyTasksVisibility));
    }
    // ===== Preferences: which cards are shown, their order, and focus defaults =====

    private readonly SettingsStore _settingsStore = new();
    private WorkspaceSettings _settings = new();

    /// <summary>Settings → Workspace &amp; Cards list, in card display order. The ListView reorders it.</summary>
    public ObservableCollection<CardSettingRow> CardRows { get; } = new();

    /// <summary>Raised whenever visibility or order changes, so the view can re-lay the cards.</summary>
    public event EventHandler? CardLayoutChanged;

    public int VisibleCardCount => CardRows.Count(c => c.IsVisible);

    public Visibility CardsEmptyVisibility =>
        VisibleCardCount == 0 ? Visibility.Visible : Visibility.Collapsed;

    public Visibility TasksCardVisibility => CardVisibility(WorkspaceSettings.TasksCard);

    public Visibility TimerCardVisibility => CardVisibility(WorkspaceSettings.TimerCard);

    public Visibility NotesCardVisibility => CardVisibility(WorkspaceSettings.NotesCard);

    public Visibility EventsCardVisibility => CardVisibility(WorkspaceSettings.EventsCard);

    public string FocusDefaultLabel => "Countdown";

    public string FocusMinutesLabel => $"{_settings.DefaultFocusMinutes} min";

    public bool CompletionSound
    {
        get => _settings.CompletionSound;
        set
        {
            if (_settings.CompletionSound == value)
            {
                return;
            }

            _settings.CompletionSound = value;
            SaveSettings();
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// The calendar reminder ring, switched separately from the focus completion chime: a quiet
    /// timer should not cost the user their meeting alert, and muting meetings should not
    /// silence the end of a session.
    /// </summary>
    public bool ReminderSound
    {
        get => _settings.ReminderSound;
        set
        {
            if (_settings.ReminderSound == value)
            {
                return;
            }

            _settings.ReminderSound = value;
            SaveSettings();
            OnPropertyChanged();
        }
    }

    /// <summary>Chime loudness in percent for both sounds; 0 silences the bird call entirely.</summary>
    public int ChimeVolume => _settings.ChimeVolume;

    public string ChimeVolumeLabel => $"{_settings.ChimeVolume}%";

    public void NudgeChimeVolume(int delta)
    {
        var next = Math.Clamp(_settings.ChimeVolume + delta, 0, 100);
        if (next == _settings.ChimeVolume)
        {
            return;
        }

        _settings.ChimeVolume = next;
        SaveSettings();
        OnPropertyChanged(nameof(ChimeVolume));
        OnPropertyChanged(nameof(ChimeVolumeLabel));
    }

    /// <summary>Whether 00:00 may drop the compact tray. The sound is controlled by <see cref="CompletionSound"/>.</summary>
    public bool ExpiryTray
    {
        get => _settings.ExpiryTray;
        set
        {
            if (_settings.ExpiryTray == value)
            {
                return;
            }

            _settings.ExpiryTray = value;
            SaveSettings();
            OnPropertyChanged();
        }
    }

    /// <summary>The extend amount currently selected on the tray, remembered across sessions.</summary>
    public int ExtendMinutes => _settings.ExtendMinutes;

    public Brush Extend5Background => ExtendChipBackground(5);

    public Brush Extend10Background => ExtendChipBackground(10);

    public Brush Extend15Background => ExtendChipBackground(15);

    public Brush Extend5Foreground => ExtendChipForeground(5);

    public Brush Extend10Foreground => ExtendChipForeground(10);

    public Brush Extend15Foreground => ExtendChipForeground(15);

    private static readonly SolidColorBrush ExtendSelectedBackground =
        new(global::Windows.UI.Color.FromArgb(0xE6, 0xFF, 0xFF, 0xFF));

    private static readonly SolidColorBrush ExtendIdleBackground =
        new(global::Microsoft.UI.Colors.Transparent);

    private static readonly SolidColorBrush ExtendSelectedForeground =
        new(global::Windows.UI.Color.FromArgb(0xFF, 0x1A, 0x1A, 0x1A));

    private static readonly SolidColorBrush ExtendIdleForeground =
        new(global::Windows.UI.Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF));

    /// <summary>Selects a 5/10/15 chip and adds that many minutes to the countdown.</summary>
    public void ExtendFocus(int minutes)
    {
        var amount = Math.Clamp(minutes, 1, 180);
        _settings.ExtendMinutes = amount;
        SaveSettings();
        RaiseExtendChips();
        Timer.Extend(TimeSpan.FromMinutes(amount));
    }

    private Brush ExtendChipBackground(int minutes) =>
        minutes == _settings.ExtendMinutes ? ExtendSelectedBackground : ExtendIdleBackground;

    private Brush ExtendChipForeground(int minutes) =>
        minutes == _settings.ExtendMinutes ? ExtendSelectedForeground : ExtendIdleForeground;

    private void RaiseExtendChips()
    {
        OnPropertyChanged(nameof(ExtendMinutes));
        OnPropertyChanged(nameof(Extend5Background));
        OnPropertyChanged(nameof(Extend10Background));
        OnPropertyChanged(nameof(Extend15Background));
        OnPropertyChanged(nameof(Extend5Foreground));
        OnPropertyChanged(nameof(Extend10Foreground));
        OnPropertyChanged(nameof(Extend15Foreground));
    }

    // ===== General: open gesture, hover and the linked calendar =====

    private bool _capturingShortcut;

    public string ShortcutLabel => _capturingShortcut
        ? Loc.T("workspace.press-keys", "Press keys…")
        : GlobalHotKeyService.Describe((uint)_settings.HotKeyModifiers, (uint)_settings.HotKeyKey);

    public string ShortcutUpperLabel => ShortcutLabel.ToUpperInvariant();

    /// <summary>Swaps the General card button into "press a chord" mode.</summary>
    public void BeginShortcutCapture()
    {
        if (_capturingShortcut)
        {
            return;
        }

        _capturingShortcut = true;
        OnPropertyChanged(nameof(ShortcutLabel));
        OnPropertyChanged(nameof(ShortcutUpperLabel));
    }

    public void EndShortcutCapture()
    {
        if (!_capturingShortcut)
        {
            return;
        }

        _capturingShortcut = false;
        OnPropertyChanged(nameof(ShortcutLabel));
        OnPropertyChanged(nameof(ShortcutUpperLabel));
    }

    public int HotKeyModifiers => _settings.HotKeyModifiers;

    public int HotKeyKey => _settings.HotKeyKey;

    /// <summary>Whether entering the top-edge band opens the workspace.</summary>
    public bool HoverToOpen
    {
        get => _settings.HoverToOpen;
        set
        {
            if (_settings.HoverToOpen == value)
            {
                return;
            }

            _settings.HoverToOpen = value;
            SaveSettings();
            OnPropertyChanged();
            HoverToOpenChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Raised so the host can arm or retire the top-edge pointer zone.</summary>
    public event EventHandler? HoverToOpenChanged;

    /// <summary>Whether the collapsed notch pill is shown. Off leaves Gungun hidden between uses.</summary>
    public bool ShowPill
    {
        get => _settings.ShowPill;
        set
        {
            if (_settings.ShowPill == value)
            {
                return;
            }

            _settings.ShowPill = value;
            SaveSettings();
            OnPropertyChanged();
            ShowPillChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Raised so the host can show or park the pill immediately.</summary>
    public event EventHandler? ShowPillChanged;

    /// <summary>
    /// Now the pill behaves, in the words the settings page offers: always on screen, only once
    /// something has woken it, or never. Kept as one property so the two flags underneath cannot end
    /// up disagreeing - "always" with the pill switched off is not a state the page can produce.
    /// </summary>
    public string PillMode
    {
        get => !_settings.ShowPill
            ? AppearanceIds.PillNever
            : _settings.PillAlways ? AppearanceIds.PillAlways : AppearanceIds.PillOnHover;
        set
        {
            var next = AppearanceIds.NormalizePillMode(value);
            if (string.Equals(PillMode, next, StringComparison.Ordinal))
            {
                return;
            }

            _settings.ShowPill = !string.Equals(next, AppearanceIds.PillNever, StringComparison.Ordinal);
            _settings.PillAlways = string.Equals(next, AppearanceIds.PillAlways, StringComparison.Ordinal);
            SaveSettings();

            OnPropertyChanged();
            ShowPillChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    // ======================================================================================
    // Touchpad edge slide
    // ======================================================================================

    /// <summary>Whether the touchpad's edges drive brightness and volume.</summary>
    public bool TouchpadEdge
    {
        get => _settings.TouchpadEdge;
        set
        {
            if (_settings.TouchpadEdge == value)
            {
                return;
            }

            _settings.TouchpadEdge = value;
            SaveSettings();
            OnPropertyChanged();
            TouchpadSettingsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Whether sliding down raises the level. Off means up raises it.</summary>
    public bool TouchpadInvert
    {
        get => _settings.TouchpadInvert;
        set
        {
            if (_settings.TouchpadInvert == value)
            {
                return;
            }

            _settings.TouchpadInvert = value;
            SaveSettings();
            OnPropertyChanged();
            TouchpadSettingsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Whether the left edge drives volume and the right edge brightness.</summary>
    public bool TouchpadSwapSides
    {
        get => _settings.TouchpadSwapSides;
        set
        {
            if (_settings.TouchpadSwapSides == value)
            {
                return;
            }

            _settings.TouchpadSwapSides = value;
            SaveSettings();
            OnPropertyChanged();
            TouchpadSettingsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Whether a slide draws the level pill in the notch.</summary>
    public bool TouchpadHud
    {
        get => _settings.TouchpadHud;
        set
        {
            if (_settings.TouchpadHud == value)
            {
                return;
            }

            _settings.TouchpadHud = value;
            SaveSettings();
            OnPropertyChanged();
        }
    }

    /// <summary>Edge band width as a percentage of the pad, 5 to 20.</summary>
    public double TouchpadZoneWidth
    {
        get => _settings.TouchpadZoneWidth;
        set
        {
            var next = (int)Math.Round(Math.Clamp(value, 5, 20));
            if (_settings.TouchpadZoneWidth == next)
            {
                return;
            }

            _settings.TouchpadZoneWidth = next;
            SaveSettings();
            OnPropertyChanged();
            OnPropertyChanged(nameof(TouchpadZoneWidthLabel));
            TouchpadSettingsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public string TouchpadZoneWidthLabel => $"{_settings.TouchpadZoneWidth}% of the pad";

    /// <summary>1 low, 2 medium, 3 high: how far a full traverse moves the level.</summary>
    public double TouchpadSensitivity
    {
        get => _settings.TouchpadSensitivity;
        set
        {
            var next = (int)Math.Round(Math.Clamp(value, 1, 3));
            if (_settings.TouchpadSensitivity == next)
            {
                return;
            }

            _settings.TouchpadSensitivity = next;
            SaveSettings();
            OnPropertyChanged();
            OnPropertyChanged(nameof(TouchpadSensitivityLabel));
            TouchpadSettingsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public string TouchpadSensitivityLabel => _settings.TouchpadSensitivity switch
    {
        1 => "Low",
        3 => "High",
        _ => "Medium",
    };

    /// <summary>
    /// Whether this machine has a precision touchpad. Set by the shell from a probe, because the
    /// settings page has to know before the listener is allowed to start.
    /// </summary>
    public bool TouchpadAvailable { get; private set; }

    /// <summary>The muted footer note under the touchpad card, shown only when there is no pad.</summary>
    public Visibility TouchpadNoticeVisibility =>
        TouchpadAvailable ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>Raised when anything the listener reads at touch-down has changed.</summary>
    public event EventHandler? TouchpadSettingsChanged;

    /// <summary>Records the probe result and repaints the notice.</summary>
    public void SetTouchpadAvailability(bool available)
    {
        if (TouchpadAvailable == available)
        {
            return;
        }

        TouchpadAvailable = available;
        OnPropertyChanged(nameof(TouchpadAvailable));
        OnPropertyChanged(nameof(TouchpadNoticeVisibility));
    }


    /// <summary>Stores a chord that the host already registered successfully.</summary>
    public void ApplyShortcut(uint modifiers, uint key)
    {
        _settings.HotKeyModifiers = (int)modifiers;
        _settings.HotKeyKey = (int)key;
        SaveSettings();
        OnPropertyChanged(nameof(ShortcutLabel));
        OnPropertyChanged(nameof(ShortcutUpperLabel));
    }

    /// <summary>Current chord as the saved (non-capturing) label, for logging and rollback.</summary>
    public string SavedShortcutLabel =>
        GlobalHotKeyService.Describe((uint)_settings.HotKeyModifiers, (uint)_settings.HotKeyKey);

    private CalendarProviderKind _pendingProvider = CalendarProviderKind.Google;

    private bool _calendarPanelOpen;

    private string _calendarStatus = string.Empty;

    public string CalendarStatus
    {
        get => _calendarStatus;
        private set => SetProperty(ref _calendarStatus, value);
    }

    public Visibility CalendarPanelVisibility =>
        _calendarPanelOpen ? Visibility.Visible : Visibility.Collapsed;

    public Visibility CalendarLinkVisibility =>
        _calendar.IsLinked ? Visibility.Collapsed : Visibility.Visible;

    public Visibility CalendarDisconnectVisibility =>
        _calendar.IsLinked ? Visibility.Visible : Visibility.Collapsed;

    public Visibility AgendaLinkVisibility => CalendarLinkVisibility;

    public string CalendarLinkLabel => _calendar.IsLinked
        ? _calendar.ProviderName
        : Loc.T("calendar.not-linked", "No calendar linked");

    public string CalendarClientId
    {
        get => _settings.CalendarClientId;
        set
        {
            var trimmed = (value ?? string.Empty).Trim();
            if (string.Equals(_settings.CalendarClientId, trimmed, StringComparison.Ordinal))
            {
                return;
            }

            _settings.CalendarClientId = trimmed;
            SaveSettings();
            OnPropertyChanged();
        }
    }

    public string CalendarTenant
    {
        get => _settings.CalendarTenant;
        set
        {
            var trimmed = (value ?? string.Empty).Trim();
            if (string.Equals(_settings.CalendarTenant, trimmed, StringComparison.Ordinal))
            {
                return;
            }

            _settings.CalendarTenant = trimmed;
            SaveSettings();
            OnPropertyChanged();
        }
    }

    public Visibility CalendarTenantVisibility =>
        _pendingProvider == CalendarProviderKind.Microsoft ? Visibility.Visible : Visibility.Collapsed;

    public Brush GoogleChipBackground => ProviderChipBackground(CalendarProviderKind.Google);

    public Brush GoogleChipForeground => ProviderChipForeground(CalendarProviderKind.Google);

    public Brush MicrosoftChipBackground => ProviderChipBackground(CalendarProviderKind.Microsoft);

    public Brush MicrosoftChipForeground => ProviderChipForeground(CalendarProviderKind.Microsoft);

    private static readonly SolidColorBrush ProviderSelectedBackground =
        new(global::Windows.UI.Color.FromArgb(0xFF, 0x23, 0x2A, 0x38));

    private static readonly SolidColorBrush ProviderSelectedForeground =
        new(global::Windows.UI.Color.FromArgb(0xFF, 0xFF, 0xF4, 0xE6));

    private static readonly SolidColorBrush ProviderIdleBackground =
        new(global::Microsoft.UI.Colors.Transparent);

    private static readonly SolidColorBrush ProviderIdleForeground =
        new(global::Windows.UI.Color.FromArgb(0xFF, 0x1B, 0x24, 0x1C));

    public void SelectCalendarProvider(CalendarProviderKind provider)
    {
        if (provider is not (CalendarProviderKind.Google or CalendarProviderKind.Microsoft) ||
            _pendingProvider == provider)
        {
            return;
        }

        _pendingProvider = provider;
        OnPropertyChanged(nameof(GoogleChipBackground));
        OnPropertyChanged(nameof(GoogleChipForeground));
        OnPropertyChanged(nameof(MicrosoftChipBackground));
        OnPropertyChanged(nameof(MicrosoftChipForeground));
        OnPropertyChanged(nameof(CalendarTenantVisibility));
    }

    private Brush ProviderChipBackground(CalendarProviderKind provider) =>
        _pendingProvider == provider ? ProviderSelectedBackground : ProviderIdleBackground;

    private Brush ProviderChipForeground(CalendarProviderKind provider) =>
        _pendingProvider == provider ? ProviderSelectedForeground : ProviderIdleForeground;

    /// <summary>Reveals the provider + client-id panel in the General card.</summary>
    public void OpenCalendarLinkPanel()
    {
        if (_calendar.IsLinked)
        {
            return;
        }

        _calendarPanelOpen = true;
        CalendarStatus = string.Empty;
        OnPropertyChanged(nameof(CalendarPanelVisibility));
    }

    /// <summary>Runs the browser sign-in and reloads the agenda when it succeeds.</summary>
    public async Task ConnectCalendarAsync()
    {
        CalendarStatus = Loc.T("calendar.waiting", "Waiting for the browser…");

        var result = await _calendar.ConnectAsync(_pendingProvider, CalendarClientId, CalendarTenant);
        CalendarStatus = result.Message;

        if (!result.Ok)
        {
            return;
        }

        _calendarPanelOpen = false;
        OnPropertyChanged(nameof(CalendarPanelVisibility));
        await RefreshAgendaAsync(force: true);
        RaiseCalendarLinkState();
    }

    public void DisconnectCalendar()
    {
        _calendar.Disconnect();
        CalendarStatus = string.Empty;
        RaiseCalendarLinkState();
        _ = RefreshAgendaAsync(force: true);
    }

    private void RaiseCalendarLinkState()
    {
        OnPropertyChanged(nameof(CalendarLinkLabel));
        OnPropertyChanged(nameof(CalendarLinkVisibility));
        OnPropertyChanged(nameof(CalendarDisconnectVisibility));
        OnPropertyChanged(nameof(AgendaLinkVisibility));
        OnPropertyChanged(nameof(CalendarState));
        OnPropertyChanged(nameof(AgendaFooter));
    }

    // ===== Event reminders =====

    /// <summary>Arms (or replaces) the reminder for one event row.</summary>
    public void SetReminder(CalendarEventRow row, int leadMinutes)
    {
        _reminders.Set(row.Id, row.Subject, row.Start, leadMinutes);
        row.LeadMinutes = Math.Max(0, leadMinutes);
    }

    public void ClearReminder(CalendarEventRow row)
    {
        _reminders.Clear(row.Id);
        row.LeadMinutes = null;
    }

    /// <summary>
    /// Applies a focus length chosen from the timer's Set time menu - a preset or a custom
    /// number of minutes - and remembers it as the default for the next session and launch.
    /// </summary>
    public void SetDefaultFocusMinutes(int minutes)
    {
        var next = FocusDurations.Clamp(minutes);
        _settings.DefaultFocusMinutes = next;
        SaveSettings();
        Timer.SetLength(TimeSpan.FromMinutes(next));
        OnPropertyChanged(nameof(FocusMinutesLabel));
    }

    /// <summary>Space and Enter both step the default session length in Focus &amp; Timer.</summary>
    public void NudgeDefaultFocus(int delta)
    {
        // Three hours is the ceiling: a long session is the point of the timer, and there is no
        // shorter one to withhold any more.
        var ceiling = 180;
        var next = Math.Clamp(_settings.DefaultFocusMinutes + delta, 5, ceiling);
        if (next == _settings.DefaultFocusMinutes)
        {
            return;
        }

        _settings.DefaultFocusMinutes = next;
        SaveSettings();

        if (!Timer.IsRunning)
        {
            Timer.SetLength(TimeSpan.FromMinutes(next));
        }

        OnPropertyChanged(nameof(FocusMinutesLabel));
    }

    // ======================================================================================
    // End of day: when the wrap-up offers itself
    // ======================================================================================

    /// <summary>The hour the wrap-up sheet opens on its own, in the evening.</summary>
    public int DayEndHour => _settings.DayEndHour;

    public string DayEndLabel => HourLabel(_settings.DayEndHour);

    /// <summary>Hour the day rolls over; 03:00 by default.</summary>
    public int RolloverHour => _settings.RolloverHour;

    public string RolloverLabel => HourLabel(_settings.RolloverHour);

    /// <summary>
    /// What the automatic prompt will do next, in words: due now, tonight at the configured hour,
    /// or tomorrow. Shown in General beside the two controls so the trigger is observable.
    /// </summary>
    public string WrapPromptHint
    {
        get
        {
            var now = DateTime.Now;
            var next = DayBoundary.NextPrompt(
                now,
                _settings.DayEndHour,
                _settings.RolloverHour,
                _settings.LastWrapPromptDay);

            if (next <= now)
            {
                return Loc.T("wrap.due-now", "The wrap-up is due now; it opens itself within half a minute.");
            }

            var day = next.Date == now.Date
                ? Loc.T("wrap.tonight", "tonight")
                : next.Date == now.Date.AddDays(1)
                    ? Loc.T("wrap.tomorrow", "tomorrow")
                    : Dates.When(DateShape.WeekdayDate, next);

            return Loc.T(
                "wrap.opens",
                "Opens by itself {day} at {time}, and again for the next evening once it has been offered.",
                new { day, time = DayEndLabel });
        }
    }

    /// <summary>Whether the wrap-up should open by itself at <paramref name="now"/>.</summary>
    public bool ShouldPromptWrap(DateTime now) =>
        DayBoundary.ShouldPromptWrap(now, _settings.DayEndHour, _settings.RolloverHour, _settings.LastWrapPromptDay);

    /// <summary>Records that the sheet was offered, so the same evening is never offered twice.</summary>
    public void MarkWrapPrompted(DateTime now)
    {
        _settings.LastWrapPromptDay = DayBoundary.DayKey(now, _settings.RolloverHour);
        SaveSettings();
        RaiseWrapPromptChanged();
    }

    /// <summary>Moves the wrap-up hour by whole hours, staying inside the evening.</summary>
    public void NudgeDayEndHour(int hours)
    {
        var next = Math.Clamp(
            _settings.DayEndHour + hours,
            DayBoundary.MinDayEndHour,
            DayBoundary.MaxDayEndHour);

        if (next != _settings.DayEndHour)
        {
            _settings.DayEndHour = next;
            SaveWrapHours();
        }
    }

    /// <summary>Moves the rollover hour by whole hours, so a late session counts as the evening before.</summary>
    public void NudgeRolloverHour(int hours)
    {
        var next = Math.Clamp(
            _settings.RolloverHour + hours,
            DayBoundary.MinRolloverHour,
            DayBoundary.MaxRolloverHour);

        if (next != _settings.RolloverHour)
        {
            _settings.RolloverHour = next;
            SaveWrapHours();
        }
    }

    private void SaveWrapHours()
    {
        SaveSettings();
        RaiseWrapPromptChanged();
    }

    private void RaiseWrapPromptChanged()
    {
        OnPropertyChanged(nameof(DayEndHour));
        OnPropertyChanged(nameof(DayEndLabel));
        OnPropertyChanged(nameof(RolloverHour));
        OnPropertyChanged(nameof(RolloverLabel));
        OnPropertyChanged(nameof(WrapPromptHint));
    }

    private static string HourLabel(int hour) =>
        Dates.When(DateShape.Time, new DateTime(2000, 1, 1, hour, 0, 0));

    // ======================================================================================
    // Settings window: look
    // ======================================================================================

    /// <summary>The look the app wears; changing it repaints every open window immediately.</summary>
    public string Theme
    {
        get => _settings.Theme;
        set
        {
            var next = AppTheme.Normalize(value);
            if (!ThemeIds.IsEntitled(next, Entitlements.Current.IsPro))
            {
                // A free install cannot select a Pro palette, whatever the radio button sent.
                return;
            }

            if (string.Equals(_settings.Theme, next, StringComparison.Ordinal))
            {
                return;
            }

            _settings.Theme = next;
            SaveSettings();

            // One call, not the two surfaces this used to paint by hand: everything the look
            // consists of is applied in AppearanceService.Apply, so no setting can repaint half of
            // it and leave the rest on the old palette.
            AppearanceService.Apply(_settings);
            OnPropertyChanged(nameof(Theme));
            OnPropertyChanged(nameof(ThemeName));
        }
    }

    public string ThemeName => AppTheme.NameOf(_settings.Theme);

    /// <summary>The name on the settings profile row; the Windows account name until one is set.</summary>
    public string DisplayName =>
        string.IsNullOrWhiteSpace(_settings.DisplayName) ? Environment.UserName : _settings.DisplayName;

    public string ProfileInitial =>
        DisplayName.Length == 0 ? "?" : DisplayName[..1].ToUpperInvariant();

    /// <summary>Full path of the avatar picture, or an empty string for the initial.</summary>
    public string PhotoPath => _settings.PhotoPath;

    /// <summary>Stores the profile; a null name keeps the Windows account name.</summary>
    public void SetProfile(string? name, string? photoPath)
    {
        _settings.DisplayName = (name ?? string.Empty).Trim();
        if (photoPath is not null)
        {
            _settings.PhotoPath = photoPath;
        }

        SaveSettings();
        OnPropertyChanged(nameof(DisplayName));
        OnPropertyChanged(nameof(ProfileInitial));
        OnPropertyChanged(nameof(PhotoPath));
    }

    /// <summary>The stored preferences, shared with the Appearance window rather than copied.</summary>
    internal WorkspaceSettings Settings => _settings;

    /// <summary>
    /// The interface language: "auto" to follow Windows, or a bundled tag. Setting it saves the choice
    /// and switches the running interface in place; nothing here rebuilds a window.
    /// </summary>
    public string Language
    {
        get => _settings.Language;
        set
        {
            var next = string.IsNullOrWhiteSpace(value) ? Gungun.Localization.LocaleRegistry.AutoCode : value.Trim();

            if (string.Equals(_settings.Language, next, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            _settings.Language = next;
            SaveSettings();
            Gungun.Localization.LocalizationService.Instance.SetLanguage(next);
            OnPropertyChanged();
        }
    }

    /// <summary>Applies the saved language before the first window paints.</summary>
    internal void ApplySavedLanguage() =>
        Gungun.Localization.LocalizationService.Instance.Initialize(_settings.Language);

    /// <summary>Whether the notch animates as it opens and folds.</summary>
    public bool HeroAnimations => _settings.HeroAnimations;

    /// <summary>Writes the shared settings object back to settings.json and the synced preference row.</summary>
    internal void SaveSettings() => SaveSettings(bumpPreferencesUpdatedAt: true);

    /// <summary>
    /// Writes the shared settings object back to settings.json and the synced preference row. When
    /// <paramref name="bumpPreferencesUpdatedAt"/> is false, the preference timestamp is left alone
    /// so a sync-status-only save cannot make a newer synced preference row look stale.
    /// </summary>
    internal void SaveSettings(bool bumpPreferencesUpdatedAt)
    {
        if (bumpPreferencesUpdatedAt)
        {
            _settings.PreferencesUpdatedAt = DateTime.UtcNow.Ticks;
        }
        _settingsStore.TrySave(_settings);
        _repository.SavePreferencesBlocking(_settings);
    }

    /// <summary>Persists sync status (last sync time and error) without changing the preference timestamp.</summary>
    internal void SaveSyncStatus() => SaveSettings(bumpPreferencesUpdatedAt: false);

    /// <summary>
    /// Applies a newer preference row that shared-folder sync merged into the database. The
    /// timestamp is the one written with the row, so a synced copy is applied once and then
    /// treated as this profile's own.
    /// </summary>
    internal async Task ApplySyncedPreferencesAsync()
    {
        var stored = await _repository.LoadPreferencesAsync();
        if (stored is null)
        {
            return;
        }

        var (json, updatedAt) = stored.Value;
        if (updatedAt <= _settings.PreferencesUpdatedAt)
        {
            return;
        }

        try
        {
            var preferences = JsonSerializer.Deserialize<SyncedPreferences>(json);
            if (preferences is null)
            {
                return;
            }

            _settings.ApplySyncedPreferences(preferences);
            _settings.PreferencesUpdatedAt = updatedAt;
            _settingsStore.TrySave(_settings);
            LoadSettings();
            ApplySavedTheme();
            ApplySavedLanguage();
            OnPropertyChanged(string.Empty);
        }
        catch (Exception ex)
        {
            AppLogger.Log("Synced preferences could not be applied", ex);
        }
    }

    /// <summary>Records that the first-run tour was finished or skipped, so it never reopens.</summary>
    internal void MarkOnboardingDone()
    {
        if (_settings.OnboardingDone == true)
        {
            return;
        }

        _settings.OnboardingDone = true;
        SaveSettings();
    }

    /// <summary>Applies the saved look at startup, before the first window paints.</summary>
    public void ApplySavedTheme()
    {
        var next = ThemeIds.Resolve(_settings.Theme, Entitlements.Current.IsPro);
        if (!string.Equals(next, _settings.Theme, StringComparison.Ordinal))
        {
            // Saved while Pro, now expired or downgraded: settle on Paper and record it, so the
            // settings window and the notch agree on what is actually painted.
            _settings.Theme = next;
            SaveSettings();
            OnPropertyChanged(nameof(Theme));
            OnPropertyChanged(nameof(ThemeName));
        }

        AppearanceService.Apply(_settings);
    }

    public void MoveCard(int from, int to)
    {
        if (from < 0 || from >= CardRows.Count || to < 0 || to >= CardRows.Count || from == to)
        {
            return;
        }

        CardRows.Move(from, to);
        PersistCards();
    }

    public void ResetCustomization()
    {
        _settings.Reset();
        SaveSettings();

        CardRows.CollectionChanged -= OnCardOrderChanged;
        CardRows.Clear();
        foreach (var pref in _settings.Cards)
        {
            CardRows.Add(CreateRow(pref));
        }

        if (!Timer.IsRunning)
        {
            Timer.SetLength(TimeSpan.FromMinutes(_settings.DefaultFocusMinutes));
        }

        CardRows.CollectionChanged += OnCardOrderChanged;

        OnPropertyChanged(nameof(CompletionSound));
        OnPropertyChanged(nameof(ReminderSound));
        OnPropertyChanged(nameof(FocusMinutesLabel));
        OnPropertyChanged(nameof(ChimeVolume));
        OnPropertyChanged(nameof(ChimeVolumeLabel));
        OnPropertyChanged(nameof(ExpiryTray));
        OnPropertyChanged(nameof(DayEndHour));
        OnPropertyChanged(nameof(DayEndLabel));
        OnPropertyChanged(nameof(RolloverHour));
        OnPropertyChanged(nameof(RolloverLabel));
        OnPropertyChanged(nameof(WrapPromptHint));
        OnPropertyChanged(nameof(Theme));
        OnPropertyChanged(nameof(ThemeName));
        AppearanceService.Apply(_settings);
        RaiseExtendChips();
        PersistCards();
    }

    private void OnCardOrderChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
        PersistCards();

    private void LoadSettings()
    {
        CardRows.CollectionChanged -= OnCardOrderChanged;
        _settings = _settingsStore.Load();

        // The token is a secret, so it lives sealed beside the settings rather than inside them. A
        // plaintext one written by an older build is adopted here and then blanked out of the file.
        var (token, adopted) = Gungun.Pro.Mcp.McpTokenStore.Load(_settings.McpToken);
        _mcpToken = token;
        if (adopted || _settings.McpToken.Length > 0)
        {
            _settings.McpToken = string.Empty;
            SaveSettings();
        }

        // A linked calendar remembers its client id in the encrypted record; reuse it when the
        // settings file predates the panel or was reset.
        if (string.IsNullOrWhiteSpace(_settings.CalendarClientId) && !string.IsNullOrWhiteSpace(_calendar.SavedClientId))
        {
            _settings.CalendarClientId = _calendar.SavedClientId;
            _settings.CalendarTenant = _calendar.SavedTenant;
        }

        if (_calendar.Provider != CalendarProviderKind.None)
        {
            _pendingProvider = _calendar.Provider;
        }

        Timer.SetLength(TimeSpan.FromMinutes(_settings.DefaultFocusMinutes));

        CardRows.Clear();
        foreach (var pref in _settings.Cards)
        {
            CardRows.Add(CreateRow(pref));
        }

        CardRows.CollectionChanged += OnCardOrderChanged;
    }

    private CardSettingRow CreateRow(CardPreference pref)
    {
        var (title, glyph) = pref.Id switch
        {
            WorkspaceSettings.TasksCard => (Loc.T("workspace.tasks-card", "Tasks"), ""),
            WorkspaceSettings.TimerCard => (Loc.T("workspace.timer-card", "Focus timer"), ""),
            WorkspaceSettings.NotesCard => (Loc.T("workspace.notes-card", "Notepad"), ""),
            _ => (Loc.T("workspace.calendar-card", "Calendar events"), ""),
        };

        var row = new CardSettingRow(pref.Id, title, glyph, pref.Visible);
        row.VisibilityChanged += OnCardVisibilityChanged;
        return row;
    }

    private void OnCardVisibilityChanged(object? sender, EventArgs e)
    {
        if (sender is not CardSettingRow row)
        {
            return;
        }

        var pref = _settings.Cards.FirstOrDefault(c => c.Id == row.Id);
        if (pref is not null)
        {
            pref.Visible = row.IsVisible;
        }

        PersistCards();
    }

    private void PersistCards()
    {
        _settings.Cards = CardRows
            .Select(r => new CardPreference { Id = r.Id, Visible = r.IsVisible })
            .ToList();

        SaveSettings();

        OnPropertyChanged(nameof(VisibleCardCount));
        OnPropertyChanged(nameof(CardsEmptyVisibility));
        OnPropertyChanged(nameof(TasksCardVisibility));
        OnPropertyChanged(nameof(TimerCardVisibility));
        OnPropertyChanged(nameof(NotesCardVisibility));
        OnPropertyChanged(nameof(EventsCardVisibility));

        CardLayoutChanged?.Invoke(this, EventArgs.Empty);
    }

    private Visibility CardVisibility(string id) =>
        IsCardVisible(id) ? Visibility.Visible : Visibility.Collapsed;

    private bool IsCardVisible(string id) =>
        CardRows.FirstOrDefault(r => r.Id == id)?.IsVisible ?? true;
}

