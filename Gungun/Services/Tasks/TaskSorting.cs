using Gungun.Data.Entities;

using Gungun.Localization;
namespace Gungun.Services.Tasks;

/// <summary>The orders the tasks card can be read in.</summary>
public enum TaskSortMode
{
    DueDate,
    Priority,
    Category,
    Added,
}

/// <summary>Everything a sort needs to know about a task, so the ordering can be tested alone.</summary>
internal sealed record SortKey(
    bool IsCompleted,
    TaskPriority Priority,
    DateTime? Deadline,
    string? CategoryName,
    DateTime CreatedAt);

/// <summary>
/// The tasks card's four orders. Finished work always sits at the bottom whatever the mode: a list
/// sorted by priority that puts completed urgent tasks on top is a list nobody trusts.
/// </summary>
internal static class TaskSorting
{
    internal static string Label(TaskSortMode mode) => mode switch
    {
        TaskSortMode.Priority => Strings.Get("tasks.sort-priority", "Priority"),
        TaskSortMode.Category => Strings.Get("tasks.sort-category", "Category"),
        TaskSortMode.Added => Strings.Get("tasks.sort-added", "Added"),
        _ => Strings.Get("tasks.sort-due-date", "Due date"),
    };

    internal static IReadOnlyList<TaskSortMode> All { get; } = new[]
    {
        TaskSortMode.DueDate,
        TaskSortMode.Priority,
        TaskSortMode.Category,
        TaskSortMode.Added,
    };

    internal static IReadOnlyList<T> Apply<T>(
        IEnumerable<T> items,
        TaskSortMode mode,
        Func<T, SortKey> keyOf)
    {
        var ordered = items.ToList();
        ordered.Sort((left, right) => Compare(keyOf(left), keyOf(right), mode));
        return ordered;
    }

    internal static int Compare(SortKey left, SortKey right, TaskSortMode mode)
    {
        // Done last, always.
        var completed = left.IsCompleted.CompareTo(right.IsCompleted);
        if (completed != 0)
        {
            return completed;
        }

        var primary = mode switch
        {
            TaskSortMode.Priority => left.Priority.CompareTo(right.Priority),
            TaskSortMode.Category => string.Compare(
                left.CategoryName ?? "\uffff",
                right.CategoryName ?? "\uffff",
                StringComparison.OrdinalIgnoreCase),
            TaskSortMode.Added => left.CreatedAt.CompareTo(right.CreatedAt),
            _ => CompareDeadlines(left.Deadline, right.Deadline),
        };

        if (primary != 0)
        {
            return primary;
        }

        var secondary = mode switch
        {
            TaskSortMode.Priority => CompareDeadlines(left.Deadline, right.Deadline),
            TaskSortMode.Category => left.Priority.CompareTo(right.Priority),
            _ => left.CreatedAt.CompareTo(right.CreatedAt),
        };

        return secondary;
    }

    /// <summary>A task with no deadline sorts after one that has, in every order.</summary>
    private static int CompareDeadlines(DateTime? left, DateTime? right) => (left, right) switch
    {
        (null, null) => 0,
        (null, _) => 1,
        (_, null) => -1,
        _ => left.Value.CompareTo(right.Value),
    };
}
