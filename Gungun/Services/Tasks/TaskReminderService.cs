using Microsoft.UI.Dispatching;
using Gungun.Services;
using Gungun.Services.Notifications;
using Gungun.ViewModels;

namespace Gungun.Services.Tasks;

/// <summary>
/// Holds the clock for task reminders. The App SDK can show a notification with buttons but cannot
/// schedule one, so this polls the task list the same way the calendar reminders do, fires each
/// reminder once, and clears it afterwards - a reminder is a moment, not a recurring alarm.
/// </summary>
public sealed class TaskReminderService : IDisposable
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(15);

    private readonly WorkspaceViewModel _workspace;
    private readonly TaskNotificationService _notifications;
    private readonly DispatcherQueueTimer _timer;

    /// <summary>Guards against firing the same reminder twice while the poll runs again.</summary>
    private readonly HashSet<Guid> _fired = new();

    private bool _disposed;

    public TaskReminderService(
        WorkspaceViewModel workspace,
        TaskNotificationService notifications,
        DispatcherQueue dispatcher)
    {
        _workspace = workspace;
        _notifications = notifications;

        _timer = dispatcher.CreateTimer();
        _timer.Interval = PollInterval;
        _timer.IsRepeating = true;
        _timer.Tick += OnTick;
    }

    /// <summary>Raised on the UI thread when a reminder comes due, so the card can say so too.</summary>
    public event EventHandler<TaskRow>? Raised;

    public void Start()
    {
        _timer.Start();
        Check();
    }

    public void Check()
    {
        var now = DateTime.Now;

        foreach (var row in _workspace.Tasks.ToList())
        {
            if (row.IsCompleted || _fired.Contains(row.Id))
            {
                continue;
            }

            if (!ReminderTiming.IsDue(row.Model.ReminderAt, now))
            {
                continue;
            }

            _fired.Add(row.Id);
            _ = DeliverAsync(row, now);
        }
    }

    public async Task SnoozeAsync(Guid taskId, int minutes)
    {
        var row = _workspace.Tasks.FirstOrDefault(task => task.Id == taskId);
        if (row is null)
        {
            return;
        }

        _fired.Remove(taskId);
        await _workspace.SetReminderAsync(row, ReminderTiming.SnoozeUntil(DateTime.Now, minutes))
            .ConfigureAwait(true);
    }

    public async Task CompleteAsync(Guid taskId)
    {
        var row = _workspace.Tasks.FirstOrDefault(task => task.Id == taskId);
        if (row is null || row.IsCompleted)
        {
            return;
        }

        row.IsCompleted = true;
        _fired.Remove(taskId);
        await _workspace.SetReminderAsync(row, null).ConfigureAwait(true);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _timer.Stop();
        _timer.Tick -= OnTick;
    }

    private void OnTick(DispatcherQueueTimer sender, object args) => Check();

    private async Task DeliverAsync(TaskRow row, DateTime now)
    {
        var at = row.Model.ReminderAt ?? now;
        var shown = _notifications.ShowReminder(
            row.Id,
            row.Title,
            ReminderTiming.Label(at),
            ReminderTiming.Describe(at, now));

        Raised?.Invoke(this, row);

        if (!shown)
        {
            // With notifications switched off in Windows there is nothing to clear: keeping the time
            // on the row means the bell still tells the truth when the user looks at the task.
            // Id, not title: the same rule the calendar reminders follow, so a log handed over for
            // support never says what the person was actually working on.
            AppLogger.Log($"Reminder {row.Id} came due at {ReminderTiming.Label(at)} but Windows would not show a banner.");
            return;
        }

        // A reminder that has been announced is done with: the row stops advertising a time that
        // has already passed, and the next one is a fresh decision by the user.
        await _workspace.SetReminderAsync(row, null).ConfigureAwait(true);
    }
}
