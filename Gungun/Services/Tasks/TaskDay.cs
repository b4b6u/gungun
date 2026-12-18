using Gungun.Data.Entities;

namespace Gungun.Services.Tasks;

/// <summary>
/// Which day a task belongs to on the Tasks card. A task's day is the date of its deadline. An
/// undated task has no day while it is open (it lives in the Week inbox); once completed it is
/// filed under the day it was completed. Kept free of UI so it can be tested alone.
/// </summary>
public static class TaskDay
{
    /// <summary>The time a task takes when the tasks card puts it on a day without a clock time.</summary>
    public static readonly TimeSpan DefaultTime = new(17, 0, 0);

    public static DateTime? Of(WorkspaceTask task)
    {
        if (task.Deadline is { } deadline)
        {
            return deadline.Date;
        }

        return task.IsCompleted ? task.CompletedAt?.Date : null;
    }

    public static bool IsOn(WorkspaceTask task, DateTime day) =>
        Of(task) is { } date && date == day.Date;
}
