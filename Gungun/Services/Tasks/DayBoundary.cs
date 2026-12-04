using System.Globalization;

namespace Gungun.Services.Tasks;

/// <summary>
/// Where one day ends and the next begins. With a 3 AM rollover, a wrap-up done at 1:30 AM belongs
/// to the evening before, which is what someone working late means by "today".
/// </summary>
public static class DayBoundary
{
    public const int DefaultDayEndHour = 21;

    public const int DefaultRolloverHour = 3;

    /// <summary>Earliest hour the wrap-up can be offered at: the prompt belongs to the evening.</summary>
    public const int MinDayEndHour = 12;

    public const int MaxDayEndHour = 23;

    /// <summary>Midnight is a sensible rollover; anything past noon would move the boundary into the day.</summary>
    public const int MinRolloverHour = 0;

    public const int MaxRolloverHour = 12;

    /// <summary>The calendar date a moment belongs to, given the hour the day rolls over.</summary>
    public static DateTime DayOf(DateTime moment, int rolloverHour = DefaultRolloverHour) =>
        moment.Hour < rolloverHour ? moment.Date.AddDays(-1) : moment.Date;

    /// <summary>The stored key for a journal line: yyyy-MM-dd.</summary>
    public static string DayKey(DateTime moment, int rolloverHour = DefaultRolloverHour) =>
        DayOf(moment, rolloverHour).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>
    /// Whether the evening's wrap-up window is open: from the configured end-of-day hour until the
    /// day rolls over. A prompt at 10 PM and one at 1 AM are the same window, so a session that
    /// starts the app after midnight is still offered the evening it belongs to.
    /// </summary>
    public static bool IsWrapWindowOpen(DateTime now, int dayEndHour, int rolloverHour)
    {
        // No evening: the day would end and roll over at the same moment.
        if (rolloverHour == dayEndHour)
        {
            return false;
        }

        return rolloverHour < dayEndHour
            ? now.Hour >= dayEndHour || now.Hour < rolloverHour
            : now.Hour >= dayEndHour && now.Hour < rolloverHour;
    }

    /// <summary>
    /// Whether the automatic wrap-up should open now: the window is open, and the evening it
    /// belongs to has not been offered yet. The key is the one a wrap-up journal line would use, so
    /// a prompt at 11 PM and a second look at 1 AM are the same evening rather than two.
    /// </summary>
    public static bool ShouldPromptWrap(
        DateTime now,
        int dayEndHour,
        int rolloverHour,
        string? lastPromptedDay) =>
        IsWrapWindowOpen(now, dayEndHour, rolloverHour)
        && !string.Equals(lastPromptedDay, DayKey(now, rolloverHour), StringComparison.Ordinal);

    /// <summary>
    /// When the sheet would open by itself next: <paramref name="now"/> when the current window is
    /// open and that evening has not been offered, otherwise the next evening's end-of-day hour.
    /// This is what the General settings page shows, so "it fires at 9 PM" is visible rather than a
    /// claim to take on trust.
    /// </summary>
    public static DateTime NextPrompt(
        DateTime now,
        int dayEndHour,
        int rolloverHour,
        string? lastPromptedDay)
    {
        if (IsWrapWindowOpen(now, dayEndHour, rolloverHour)
            && !string.Equals(lastPromptedDay, DayKey(now, rolloverHour), StringComparison.Ordinal))
        {
            return now;
        }

        var offer = now.Date.AddHours(dayEndHour);
        if (offer <= now)
        {
            offer = offer.AddDays(1);
        }

        // A hand-edited LastWrapPromptDay for tomorrow is what a late wrap-up writes, so skip any
        // evening already recorded rather than promising a prompt that the guard will suppress.
        for (var guard = 0; guard < 3; guard++)
        {
            if (!string.Equals(lastPromptedDay, DayKey(offer, rolloverHour), StringComparison.Ordinal))
            {
                return offer;
            }

            offer = offer.AddDays(1);
        }

        return offer;
    }
}
