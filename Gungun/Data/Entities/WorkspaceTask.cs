namespace Gungun.Data.Entities;

/// <summary>A single actionable item in the Tasks tab.</summary>
public sealed class WorkspaceTask
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string Title { get; set; } = string.Empty;

    public bool IsCompleted { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.Now;

    /// <summary>Set when the task is checked off, cleared when it is reopened.</summary>
    public DateTime? CompletedAt { get; set; }

    public DateTime? Deadline { get; set; }

    /// <summary>
    /// How long a focus session for this task should run, in minutes. Null means "use the default
    /// session length", which is what a task added in a hurry wants.
    /// </summary>
    public int? FocusMinutes { get; set; }

    /// <summary>Focus minutes actually spent on this task, credited one finished session at a time.</summary>
    public int FocusMinutesDone { get; set; }

    /// <summary>When the user wants a banner about this task. Null means no reminder.</summary>
    public DateTime? ReminderAt { get; set; }

    /// <summary>
    /// The iCalendar RRULE behind a repeating task ("FREQ=DAILY"), or null for a one-off. Kept as
    /// text so the rule survives round-trips and means the same thing to any calendar reader.
    /// </summary>
    public string? RRule { get; set; }

    /// <summary>The next instance this row already produced, so completing it twice cannot double up.</summary>
    public Guid? SpawnedTaskId { get; set; }

    /// <summary>Which category the task is filed under. Null means unfiled, which is not an error.</summary>
    public Guid? CategoryId { get; set; }

    /// <summary>Stored as an integer; the numbering is the enum's, most urgent at zero.</summary>
    public TaskPriority Priority { get; set; } = TaskPriority.Medium;
}
