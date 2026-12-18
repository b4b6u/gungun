using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Input;
using Gungun.Data;
using Gungun.Data.Entities;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Windows.UI;
using Microsoft.UI.Xaml.Media;
using Gungun.Localization;
using Gungun.Services.Insights;

namespace Gungun.ViewModels;

/// <summary>
/// The Insights tab: a seven-day window compared with the seven days before it. Every number here
/// is derived from SQLite on demand (<see cref="RefreshAsync"/>) rather than cached in memory, so
/// the card cannot drift from the rows the workspace writes.
/// </summary>
public sealed class InsightsViewModel : ObservableObject
{
    private const int WindowDays = 7;

    private static readonly SolidColorBrush PillActiveBrush = new(Color.FromArgb(0xE6, 0xFF, 0xFF, 0xFF));
    private static readonly SolidColorBrush PillIdleBrush = new(Colors.Transparent);
    // Opaque ink on the active white pill and high-opacity ink on the lavender track both clear
    // WCAG AA for small text; the previous 0x8A alpha muted label dropped to about 2.6:1.
    private static readonly SolidColorBrush InkBrush = new(Color.FromArgb(0xFF, 0x1B, 0x24, 0x1C));
    private static readonly SolidColorBrush InkMutedBrush = new(Color.FromArgb(0xE6, 0x1B, 0x24, 0x1C));

    private readonly WorkspaceRepository _repository;
    private readonly Action<string>? _reportProblem;

    private bool _tasksMode = true;
    private bool _loaded;
    private int _totalTasksCompleted;
    private int _previousTasksCompleted;
    private int _plannedTotal;
    private string _focusTimeFormatted = "0m";
    private string _activeDays = "0 of 7";
    private string _momentumText = Loc.T("insightsview.momentum-empty", "Nothing logged in the last seven days yet.");
    private string _momentumTitle = Loc.T("insightsview.momentum-title", "Your week starts here");
    private string _weekRangeText = string.Empty;

    internal InsightsViewModel(WorkspaceRepository repository, Action<string>? reportProblem = null)
    {
        _repository = repository;
        _reportProblem = reportProblem;

        ShowTasksCommand = new RelayCommand(_ => SetMode(tasksMode: true));
        ShowFocusCommand = new RelayCommand(_ => SetMode(tasksMode: false));
        ResetWeekRange();
    }

    /// <summary>Seven bottom-aligned columns: planned behind, completed in front.</summary>
    public ObservableCollection<DailyInsight> WeeklyChartData { get; } = new();

    public ICommand ShowTasksCommand { get; }

    public ICommand ShowFocusCommand { get; }

    /// <summary>Tasks finished inside the current seven-day window.</summary>
    public int TotalTasksCompleted
    {
        get => _totalTasksCompleted;
        private set
        {
            if (SetProperty(ref _totalTasksCompleted, value))
            {
                OnPropertyChanged(nameof(TotalTasksText));
            }
        }
    }

    public int PreviousTasksCompleted
    {
        get => _previousTasksCompleted;
        private set => SetProperty(ref _previousTasksCompleted, value);
    }

    /// <summary>Distinct tasks that were live at some point in the window; the "of N planned" line.</summary>
    public int PlannedTotal
    {
        get => _plannedTotal;
        private set
        {
            if (SetProperty(ref _plannedTotal, value))
            {
                OnPropertyChanged(nameof(PlannedText));
            }
        }
    }

    public string PlannedText => $"of {PlannedTotal} planned";

    /// <summary>String projection of the hero number: x:Bind has no int-to-Text coercion.</summary>
    public string TotalTasksText => TotalTasksCompleted.ToString(CultureInfo.InvariantCulture);

    public string FocusTimeFormatted
    {
        get => _focusTimeFormatted;
        private set => SetProperty(ref _focusTimeFormatted, value);
    }

    public string ActiveDays
    {
        get => _activeDays;
        private set => SetProperty(ref _activeDays, value);
    }

    public string MomentumText
    {
        get => _momentumText;
        private set => SetProperty(ref _momentumText, value);
    }

    public string MomentumTitle
    {
        get => _momentumTitle;
        private set => SetProperty(ref _momentumTitle, value);
    }

    public string WeekRangeText
    {
        get => _weekRangeText;
        private set => SetProperty(ref _weekRangeText, value);
    }

    public string ChartCaption => _tasksMode
        ? Loc.T("insightsview.caption-completed", "Completed")
        : Loc.T("insightsview.caption-focus", "Focus minutes");

    /// <summary>Shown over an all-zero chart so an empty week reads as empty, not broken.</summary>
    public Visibility ChartEmptyVisibility =>
        _chartEmpty ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>The height the bars are scaled to, shared with the axis so both use one scale.</summary>
    public double PlotHeight => DailyInsight.PlotHeight;

    /// <summary>
    /// The value the top grid line stands for in the current mode. Tasks and focus each keep
    /// their own scale, so a long focus day never shrinks the task bars (and the other way round).
    /// </summary>
    public int AxisMax => _tasksMode ? _taskAxisMax : _focusAxisMax;

    public string AxisTop => Number(AxisMax);
    public string AxisThreeQuarters => Number(AxisMax * 3 / 4);
    public string AxisHalf => Number(AxisMax / 2);
    public string AxisQuarter => Number(AxisMax / 4);
    public string AxisZero => Number(0);

    private int _taskAxisMax = 4;
    private int _focusAxisMax = 4;

    /// <summary>A count in the user's digits, without a group separator at these sizes.</summary>
    private static string Number(int value) =>
        value.ToString("N0", System.Globalization.CultureInfo.CurrentCulture);

    /// <summary>
    /// The smallest multiple of four at or above the peak, so every quarter of the axis is a whole
    /// number and the labels are the values the lines actually stand for.
    /// </summary>
    private static int AxisCeiling(int peak) => Math.Max(4, (int)(Math.Ceiling(peak / 4d) * 4));

    /// <summary>Whether anything at all happened in the window: a task, a plan or a session.</summary>
    private bool HasActivity => _completedPeak > 0 || _plannedPeak > 0 || _focusMinutes > 0;

    private int _focusMinutes;
    private InsightsReport? _report;

    private bool _chartEmpty = true;
    private double _chartWidth = 48d * WindowDays;

    /// <summary>
    /// The legend only names series the chart actually draws. A "Completed" swatch beside an empty
    /// week is a colour that appears nowhere in the chart, which reads as a rendering fault.
    /// </summary>
    public Visibility CompletedVisibility =>
        !_tasksMode || _completedPeak > 0 ? Visibility.Visible : Visibility.Collapsed;

    public Visibility PlannedVisibility =>
        _tasksMode && _plannedPeak > 0 ? Visibility.Visible : Visibility.Collapsed;

    private int _plannedPeak;
    private int _completedPeak;

    public Visibility FocusLegendVisibility =>
        _tasksMode ? Visibility.Collapsed : Visibility.Visible;

    public Brush TasksPillBackground => _tasksMode ? PillActiveBrush : PillIdleBrush;

    public Brush FocusPillBackground => _tasksMode ? PillIdleBrush : PillActiveBrush;

    public Brush TasksPillForeground => _tasksMode ? InkBrush : InkMutedBrush;

    public Brush FocusPillForeground => _tasksMode ? InkMutedBrush : InkBrush;

    private void SetMode(bool tasksMode)
    {
        if (_tasksMode == tasksMode)
        {
            return;
        }

        _tasksMode = tasksMode;
        foreach (var day in WeeklyChartData)
        {
            day.ShowSeries(_tasksMode);
        }

        OnPropertyChanged(nameof(ChartCaption));
        OnPropertyChanged(nameof(AxisMax));
        OnPropertyChanged(nameof(AxisTop));
        OnPropertyChanged(nameof(AxisThreeQuarters));
        OnPropertyChanged(nameof(AxisHalf));
        OnPropertyChanged(nameof(AxisQuarter));
        OnPropertyChanged(nameof(CompletedVisibility));
        OnPropertyChanged(nameof(PlannedVisibility));
        OnPropertyChanged(nameof(FocusLegendVisibility));
        OnPropertyChanged(nameof(TasksPillBackground));
        OnPropertyChanged(nameof(FocusPillBackground));
        OnPropertyChanged(nameof(TasksPillForeground));
        OnPropertyChanged(nameof(FocusPillForeground));
    }

    /// <summary>
    /// Spreads the seven columns evenly across the plot. Called from the view's SizeChanged so the
    /// bars stay aligned with the grid lines at any card width.
    /// </summary>
    public void SetChartWidth(double width)
    {
        _chartWidth = width;

        var column = Math.Max(24d, width / WindowDays);
        foreach (var day in WeeklyChartData)
        {
            day.ColumnWidth = column;
        }
    }

    /// <summary>Reloads the window from SQLite and recomputes every headline and bar.</summary>
    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        var today = DateTime.Today;
        var windowStart = today.AddDays(-(WindowDays - 1));
        var previousStart = windowStart.AddDays(-WindowDays);

        IReadOnlyList<WorkspaceTask> tasks;
        IReadOnlyList<FocusSession> sessions;

        try
        {
            tasks = await _repository.LoadTaskHistoryAsync(previousStart, cancellationToken)
                .ConfigureAwait(true);
            sessions = await _repository.LoadFocusSessionsAsync(previousStart, cancellationToken)
                .ConfigureAwait(true);
        }
        catch (WorkspaceDataException ex)
        {
            _reportProblem?.Invoke(ex.Message);
            return;
        }

        var days = Enumerable.Range(0, WindowDays)
            .Select(offset => windowStart.AddDays(offset))
            .ToList();

        var planned = days.Select(day => tasks.Count(t => IsLiveOn(t, day))).ToList();
        var completed = days.Select(day => tasks.Count(t => t.CompletedAt?.Date == day)).ToList();
        var focused = days
            .Select(day => sessions.Where(s => s.CompletedAt.Date == day).Sum(s => s.DurationMinutes))
            .ToList();

        // Independent scales per tab: tasks are counted in tasks and focus in minutes, so they
        // must not share an axis. Each tab's bars are fractions of its own ceiling.
        _taskAxisMax = AxisCeiling(Math.Max(planned.Max(), completed.Max()));
        _focusAxisMax = AxisCeiling(focused.Max());

        // The legend is decided by what is actually in the window, not by which tab is up.
        _plannedPeak = planned.Max();
        _completedPeak = completed.Max();

        WeeklyChartData.Clear();
        for (var i = 0; i < days.Count; i++)
        {
            var column = new DailyInsight(days[i]);
            column.SetCounts(
                planned[i],
                completed[i],
                focused[i],
                planned[i] / (double)_taskAxisMax,
                completed[i] / (double)_taskAxisMax,
                focused[i] / (double)_focusAxisMax);
            column.ShowSeries(_tasksMode);
            column.ColumnWidth = Math.Max(24d, _chartWidth / WindowDays);
            WeeklyChartData.Add(column);
        }

        OnPropertyChanged(nameof(AxisMax));
        OnPropertyChanged(nameof(AxisTop));
        OnPropertyChanged(nameof(AxisThreeQuarters));
        OnPropertyChanged(nameof(AxisHalf));
        OnPropertyChanged(nameof(AxisQuarter));

        TotalTasksCompleted = completed.Sum();
        PreviousTasksCompleted = tasks.Count(t =>
            t.CompletedAt is { } done && done.Date >= previousStart && done.Date < windowStart);
        PlannedTotal = tasks.Count(t =>
            t.CreatedAt.Date <= today && (t.CompletedAt is null || t.CompletedAt.Value.Date >= windowStart));

        var focusMinutes = focused.Sum();
        FocusTimeFormatted = FormatMinutes(focusMinutes);
        var activeDays = completed.Where((count, index) => count > 0 || focused[index] > 0).Count();
        ActiveDays = Loc.T("insightsview.active-days", "{active} of {days}", new { active = activeDays, days = WindowDays });

        _focusMinutes = focusMinutes;
        _report = new InsightsReport(
            DateOnly.FromDateTime(windowStart),
            DateOnly.FromDateTime(today),
            TotalTasksCompleted,
            PreviousTasksCompleted,
            PlannedTotal,
            focusMinutes,
            activeDays,
            days.Select((day, index) => new InsightsDay(
                DateOnly.FromDateTime(day),
                planned[index],
                completed[index],
                focused[index])).ToList());

        MomentumTitle = BuildMomentumTitle(TotalTasksCompleted, PreviousTasksCompleted);
        MomentumText = BuildMomentumText(TotalTasksCompleted, PreviousTasksCompleted, FocusTimeFormatted, HasActivity);
        WeekRangeText = Dates.When(DateShape.DayMonth, windowStart) + " – " + Dates.When(DateShape.DayMonth, today);

        _chartEmpty = completed.Sum() == 0 && focusMinutes == 0;
        OnPropertyChanged(nameof(ChartEmptyVisibility));

        _loaded = true;
    }

    /// <summary>True while the task was still open on that day (it was planned for that day).</summary>
    private static bool IsLiveOn(WorkspaceTask task, DateTime day)
    {
        if (task.CreatedAt.Date > day)
        {
            return false;
        }

        return task.CompletedAt is not { } completed || completed.Date >= day;
    }

    private static string BuildMomentumTitle(int current, int previous) => current switch
    {
        0 when previous == 0 => Loc.T("insightsview.momentum-title", "Your week starts here"),
        0 => Loc.T("insightsview.momentum-quiet", "Quiet week so far"),
        _ when current > previous => Loc.T("insightsview.momentum-building", "Momentum is building"),
        _ when current == previous => Loc.T("insightsview.momentum-steady", "Holding steady"),
        _ => Loc.T("insightsview.momentum-easing", "Easing off this week"),
    };

    private static string BuildMomentumText(int current, int previous, string focus, bool activity) => current switch
    {
        // "Nothing logged" is a claim about the whole window, so it may only stand when nothing at
        // all is in it. A focus session or a planned task is something, and saying otherwise
        // contradicts the two numbers printed underneath the same sentence.
        0 when previous == 0 && !activity =>
            Loc.T("insightsview.momentum-empty", "Nothing logged in the last seven days yet."),
        0 when previous == 0 =>
            Loc.T("insightsview.momentum-quiet", "Quiet week so far"),
        0 => Loc.T(
            "insightsview.momentum-after",
            "Nothing done in the last seven days, after {previous} the week before.",
            new { previous }),
        _ when current > previous => Loc.T(
            "insightsview.momentum-up",
            "{current} tasks done, up from {previous} the week before, with {focus} focused.",
            new { current, previous, focus }),
        _ when current == previous => Loc.T(
            "insightsview.momentum-level",
            "{current} tasks done, level with {previous} the week before, with {focus} focused.",
            new { current, previous, focus }),
        _ => Loc.T(
            "insightsview.momentum-down",
            "{current} tasks done, down from {previous} the week before, with {focus} focused.",
            new { current, previous, focus }),
    };

    /// <summary>470 → "7h 50m", 45 → "45m", 0 → "0m".</summary>
    private static string FormatMinutes(int minutes)
    {
        if (minutes <= 0)
        {
            return "0m";
        }

        var hours = minutes / 60;
        var rest = minutes % 60;

        if (hours == 0)
        {
            return $"{rest}m";
        }

        return rest == 0 ? $"{hours}h" : $"{hours}h {rest}m";
    }

    private void ResetWeekRange()
    {
        var today = DateTime.Today;
        WeekRangeText = Dates.When(DateShape.DayMonth, today.AddDays(-(WindowDays - 1))) + " – " + Dates.When(DateShape.DayMonth, today);
    }

    /// <summary>True once a refresh has produced data; used to skip redundant work on first open.</summary>
    public bool IsLoaded => _loaded;

    /// <summary>The snapshot behind the card, for the CSV and JSON export. Empty before the first refresh.</summary>
    internal InsightsReport CurrentReport => _report ?? InsightsReport.Empty(DateOnly.FromDateTime(DateTime.Today));
}
