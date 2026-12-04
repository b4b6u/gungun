namespace Gungun.Services.Privacy;

/// <summary>
/// The pair of stamps Windows keeps for one app against one capability: when it last started
/// capturing, and when it last stopped.
/// </summary>
/// <remarks>
/// Both are FILETIME ticks, and the stop stamp is the interesting one: Windows writes a real time
/// when a session ends and leaves it at zero for as long as the device is still open. That zero is
/// what the privacy indicator in the taskbar is drawn from, so it is what the lamps in the header
/// are drawn from too.
/// </remarks>
internal readonly record struct UsageStamp(long Start, long Stop);

/// <summary>
/// The reading of those stamps, with no registry in sight so it can be reasoned about (and tested)
/// on its own.
/// </summary>
internal static class PrivacyUsage
{
    /// <summary>
    /// Turns whatever the registry handed back into a stamp. A missing value reads as zero, which
    /// is what both "never used" and "not recording" look like.
    /// </summary>
    internal static UsageStamp Stamp(object? start, object? stop) => new(Ticks(start), Ticks(stop));

    /// <summary>
    /// A capability is in use while it has been started and has not been stopped. A stop stamp that
    /// is behind the start (a clock jump, a hand-edited key) counts as finished rather than live:
    /// guessing "in use" from nonsense would leave a lamp stuck on.
    /// </summary>
    internal static bool IsLive(UsageStamp stamp) => stamp.Start > 0 && stamp.Stop == 0;

    /// <summary>Whether any app's stamp for this capability is live.</summary>
    internal static bool AnyLive(IEnumerable<UsageStamp> stamps)
    {
        foreach (var stamp in stamps)
        {
            if (IsLive(stamp))
            {
                return true;
            }
        }

        return false;
    }

    private static long Ticks(object? value) => value switch
    {
        long ticks => ticks,
        int ticks => ticks,
        _ => 0L,
    };
}
