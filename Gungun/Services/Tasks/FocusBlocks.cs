namespace Gungun.Services.Tasks;

/// <summary>
/// How a focus estimate turns into capacity blocks: 25 minutes each, rounded up because a partial
/// block still takes a block of your attention. Kept free of any UI type so the arithmetic can be
/// tested in a plain library.
/// </summary>
public static class FocusBlocks
{
    /// <summary>One capacity block: a full default-length focus session.</summary>
    public const int MinutesPerBlock = 25;

    /// <summary>Blocks an estimate asks for; 0 when the task has no estimate at all.</summary>
    public static int Target(int? estimatedMinutes) =>
        estimatedMinutes is { } minutes && minutes > 0
            ? Math.Max(1, (int)Math.Ceiling(minutes / (double)MinutesPerBlock))
            : 0;

    /// <summary>
    /// Blocks finished so far, never past the target: a task does not grow new blocks by being
    /// focused on. Negative time is impossible but is treated as none rather than trusted.
    /// </summary>
    public static int Done(int minutesDone, int target) =>
        target <= 0 ? 0 : Math.Clamp(minutesDone / MinutesPerBlock, 0, target);

    /// <summary>The "1/2" suffix is only worth showing once something has been logged.</summary>
    public static bool HasProgress(int doneBlocks) => doneBlocks > 0;
}
