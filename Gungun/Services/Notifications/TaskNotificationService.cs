using Microsoft.Windows.AppNotifications;
using Gungun.Services.Tasks;
using Microsoft.Windows.AppNotifications.Builder;

namespace Gungun.Services.Notifications;

/// <summary>Which button on the reminder banner the user pressed.</summary>
public enum ReminderAction
{
    Complete,
    SnoozeShort,
    SnoozeLong,
    Open,
}

public sealed class ReminderActivationEventArgs : EventArgs
{
    public ReminderActivationEventArgs(Guid taskId, ReminderAction action)
    {
        TaskId = taskId;
        Action = action;
    }

    public Guid TaskId { get; }

    public ReminderAction Action { get; }
}

/// <summary>
/// The task reminder banner. Windows App SDK notifications carry the buttons and the task id, so a
/// press reports back as "task X -> snooze 10 minutes" rather than a clicked blob of XML.
///
/// There is no scheduled-notification API in the App SDK notification stack, so the moment is held
/// by <see cref="TaskReminderService"/> while this class owns everything toast-shaped: registration,
/// the payload, and the activation callbacks.
/// </summary>
public sealed class TaskNotificationService
{
    private const string ActionKey = "action";
    private const string TaskKey = "taskId";

    private bool _registered;

    /// <summary>Raised on the notification activation thread; marshal before touching UI.</summary>
    public event EventHandler<ReminderActivationEventArgs>? Activated;

    /// <summary>
    /// One registration per process. The invocation handler has to exist before Register, otherwise
    /// a press on a banner starts a second process instead of reaching this one.
    /// </summary>
    public bool TryRegister()
    {
        if (_registered)
        {
            return true;
        }

        try
        {
            AppNotificationManager.Default.NotificationInvoked += OnInvoked;
            AppNotificationManager.Default.Register();
            _registered = true;
            return true;
        }
        catch (Exception ex)
        {
            // Notifications are a convenience: a build without the runtime pieces keeps working and
            // the in-app card still shows the reminder.
            AppLogger.Log("Task notifications could not be registered", ex);
            return false;
        }
    }

    public bool ShowReminder(Guid taskId, string title, string timeLabel, string relative)
    {
        if (!TryRegister())
        {
            return false;
        }

        try
        {
            var payload = new AppNotificationBuilder()
                .AddText(title)
                .AddText($"Reminder · {timeLabel} · {relative}")
                .AddButton(new AppNotificationButton("Complete")
                    .AddArgument(ActionKey, "complete")
                    .AddArgument(TaskKey, taskId.ToString()))
                .AddButton(new AppNotificationButton($"Snooze {ReminderTiming.SnoozeMinutes}m")
                    .AddArgument(ActionKey, "snooze10")
                    .AddArgument(TaskKey, taskId.ToString()))
                .AddButton(new AppNotificationButton($"Snooze {ReminderTiming.LongSnoozeMinutes}m")
                    .AddArgument(ActionKey, "snooze60")
                    .AddArgument(TaskKey, taskId.ToString()))
                .BuildNotification();

            payload.Tag = TagFor(taskId);

            AppNotificationManager.Default.Show(payload);
            return true;
        }
        catch (Exception ex)
        {
            AppLogger.Log("Task reminder could not be shown", ex);
            return false;
        }
    }

    /// <summary>
    /// Shows a Windows notification when an automatic backup on exit did not run. The in-app
    /// banner is shown on the next launch too; this reaches the user even if they miss it.
    /// </summary>
    public bool ShowBackupFailure(string message)
    {
        if (!TryRegister())
        {
            return false;
        }

        try
        {
            var payload = new AppNotificationBuilder()
                .AddText("Gungun")
                .AddText(message)
                .BuildNotification();
            payload.Tag = "backup-exit";
            AppNotificationManager.Default.Show(payload);
            return true;
        }
        catch (Exception ex)
        {
            AppLogger.Log("Backup failure notification could not be shown", ex);
            return false;
        }
    }

    /// <summary>One banner per task: a second reminder replaces the first instead of stacking.</summary>
    private static string TagFor(Guid taskId) => taskId.ToString("N")[..16];

    private void OnInvoked(AppNotificationManager sender, AppNotificationActivatedEventArgs args)
    {
        var arguments = args.Arguments;

        if (!arguments.TryGetValue(TaskKey, out var raw) || !Guid.TryParse(raw, out var taskId))
        {
            return;
        }

        var action = arguments.TryGetValue(ActionKey, out var verb)
            ? verb switch
            {
                "complete" => ReminderAction.Complete,
                "snooze10" => ReminderAction.SnoozeShort,
                "snooze60" => ReminderAction.SnoozeLong,
                _ => ReminderAction.Open,
            }
            : ReminderAction.Open;

        Activated?.Invoke(this, new ReminderActivationEventArgs(taskId, action));
    }
}
