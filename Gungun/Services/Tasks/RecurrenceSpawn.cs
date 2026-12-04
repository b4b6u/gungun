namespace Gungun.Services.Tasks;

/// <summary>
/// Whether completing a repeating task should write a new instance. The rule is one pending future
/// instance per task at most, so un-ticking and re-ticking a repeating task is not a way to breed
/// copies of tomorrow.
/// </summary>
public static class RecurrenceSpawn
{
    /// <param name="rrule">The row's rule, null or empty for a one-off.</param>
    /// <param name="spawnedStillPending">
    /// Whether the instance this row already produced still exists and is open. False also covers
    /// "none yet", "it was deleted" and "it was done", which all want a fresh instance.
    /// </param>
    public static bool ShouldSpawn(string? rrule, bool spawnedStillPending) =>
        !string.IsNullOrWhiteSpace(rrule) && !spawnedStillPending;
}
