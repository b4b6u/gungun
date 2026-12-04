using System.Collections.ObjectModel;
using System.Collections.Specialized;
using Gungun.ViewModels;

namespace Gungun.Pro.Week;

/// <summary>One column in the board, rebuilt from the task list on every change.</summary>
internal sealed class WeekDayRow
{
    internal WeekDayRow(DateTime date, string label, string dateLabel, IReadOnlyList<TaskRow> tasks, bool isToday)
    {
        Date = date;
        Label = label;
        DateLabel = dateLabel;
        Tasks = tasks;
        IsToday = isToday;
    }

    internal DateTime Date { get; }

    internal string Label { get; }

    internal string DateLabel { get; }

    internal IReadOnlyList<TaskRow> Tasks { get; }

    internal bool IsToday { get; }

    internal string CountText => Tasks.Count.ToString();
}

/// <summary>
/// Drives the week window. It owns no task state of its own: every column is derived from the shared
/// <see cref="WorkspaceViewModel"/> task list, so checking something off in the overlay and dragging
/// something in the week board are the same task, and neither window can show a stale copy.
/// </summary>
internal sealed class WeekViewModel : ObservableObject
{
    private readonly WorkspaceViewModel _workspace;
    private int _weekOffset;
    private DateTime _today;

    /// <summary>Null means "every category"; anything else narrows the board to it.</summary>
    private Guid? _categoryFilter;

    internal WeekViewModel(WorkspaceViewModel workspace)
    {
        _workspace = workspace;
        _today = DateTime.Today;

        _workspace.Tasks.CollectionChanged += OnTasksChanged;

        foreach (var row in _workspace.Tasks)
        {
            row.CompletionChanged += OnRowCompletionChanged;
        }

        Refresh();
    }

    internal ObservableCollection<WeekDayRow> Days { get; } = new();

    internal ObservableCollection<TaskRow> Inbox { get; } = new();

    internal string RangeText => WeekBoard.RangeLabel(WeekBoard.RangeStart(_today, _weekOffset));

    internal string InboxCountText => Inbox.Count.ToString();

    internal bool IsCurrentWeek => _weekOffset == 0;

    /// <summary>
    /// Rebuilds every column from the task list. Cheap - the board holds a handful of rows - and it
    /// means a drag, a completion or a new task from the overlay needs no incremental bookkeeping.
    /// </summary>
    internal void Refresh()
    {
        _today = DateTime.Today;
        var cards = _workspace.Tasks
            .Select(row => new WeekCard(
                row.Id,
                row.Title,
                row.Model.Deadline,
                row.Model.IsCompleted,
                row.Model.CreatedAt,
                row.Model.CategoryId))
            .ToList();

        var byId = _workspace.Tasks.ToDictionary(row => row.Id);

        var inbox = WeekBoard.InboxCards(cards, _categoryFilter)
            .Select(card => byId[card.Id])
            .ToList();

        Inbox.Clear();
        foreach (var row in inbox)
        {
            Inbox.Add(row);
        }

        var start = WeekBoard.RangeStart(_today, _weekOffset);
        Days.Clear();
        foreach (var column in WeekBoard.Build(cards, start, _today, _categoryFilter))
        {
            Days.Add(new WeekDayRow(
                column.Date,
                column.Label,
                column.DateLabel,
                column.Cards.Select(card => byId[card.Id]).ToList(),
                WeekBoard.IsToday(column.Date, _today)));
        }

        OnPropertyChanged(nameof(RangeText));
        OnPropertyChanged(nameof(InboxCountText));
        OnPropertyChanged(nameof(IsCurrentWeek));
        OnPropertyChanged(nameof(Categories));
        OnPropertyChanged(nameof(SelectedCategoryId));
    }

    /// <summary>The categories are the workspace's; the board only chooses which one to show.</summary>
    internal IReadOnlyList<Gungun.Data.Entities.Category> Categories => _workspace.Categories;

    internal Guid? SelectedCategoryId => _categoryFilter;

    internal void SelectCategory(Guid? categoryId)
    {
        if (_categoryFilter == categoryId)
        {
            return;
        }

        _categoryFilter = categoryId;
        Refresh();
    }

    internal void GoPrevious()
    {
        _weekOffset--;
        Refresh();
    }

    internal void GoNext()
    {
        _weekOffset++;
        Refresh();
    }


    /// <summary>Drops a task on a day: it keeps its clock time, or takes the working day's end.</summary>
    internal async Task MoveAsync(TaskRow row, DateTime date)
    {
        var deadline = WeekBoard.DeadlineFor(row.Model.Deadline, date);
        await _workspace.SetDeadlineAsync(row, deadline);
        Refresh();
    }

    internal async Task AddAsync(string title, DateTime date)
    {
        await _workspace.AddTaskAsync(title, WeekBoard.DeadlineFor(null, date));
        Refresh();
    }

    /// <summary>Dragged back to the inbox: the day is cleared, the task is not deleted.</summary>
    internal async Task MoveToInboxAsync(TaskRow row)
    {
        await _workspace.SetDeadlineAsync(row, null);
        Refresh();
    }

    internal async Task AddToInboxAsync(string title)
    {
        await _workspace.AddTaskAsync(title);
        Refresh();
    }

    private void OnTasksChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        foreach (var row in _workspace.Tasks)
        {
            row.CompletionChanged -= OnRowCompletionChanged;
            row.CompletionChanged += OnRowCompletionChanged;
        }

        Refresh();
    }

    private void OnRowCompletionChanged(object? sender, EventArgs e) => Refresh();
}
