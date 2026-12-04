using System.Globalization;
using Gungun.Localization;

namespace Gungun.Services.Tasks;

/// <summary>The handful of moments worth offering without a picker.</summary>
public enum ReminderPreset
{
    InFifteenMinutes,
    InOneHour,
    InThreeHours,
    ThisEvening,
    TomorrowMorning,
}

/// <summary>
/// The arithmetic behind a task reminder, kept away from the UI so it can be checked without a
/// clock. Every member is a pure function of "now", which is what makes the presets testable.
/// </summary>
public static class ReminderTiming
{
    /// <summary>The short snooze on the notification.</summary>
    public const int SnoozeMinutes = 10;

    /// <summary>The long snooze on the notification.</summary>
    public const int LongSnoozeMinutes = 60;

    private static readonly string[] ClockFormat = { "h:mm tt" };

    /// <summary>"5:00 PM" - the readout on the row and in the notification.</summary>
    public static string Label(DateTime reminder) =>
        TrimSeconds(reminder).ToString(ClockFormat[0], CultureInfo.InvariantCulture);

    /// <summary>
    /// Turns a preset into a concrete moment. Presets that name a time of day roll forward rather
    /// than into the past, so "this evening" never means "an hour ago".
    /// </summary>
    public static DateTime Resolve(DateTime now, ReminderPreset preset)
    {
        var clean = TrimSeconds(now);

        return preset switch
        {
            ReminderPreset.InFifteenMinutes => clean.AddMinutes(15),
            ReminderPreset.InOneHour => clean.AddHours(1),
            ReminderPreset.InThreeHours => clean.AddHours(3),
            ReminderPreset.ThisEvening => EveningOn(clean),
            _ => clean.Date.AddDays(1).AddHours(9),
        };
    }

    /// <summary>Snooze re-arms from now, not from the moment that was missed.</summary>
    public static DateTime SnoozeUntil(DateTime now, int minutes) => TrimSeconds(now).AddMinutes(minutes);

    /// <summary>A reminder with no seconds is a reminder the user can read back.</summary>
    public static DateTime TrimSeconds(DateTime value) =>
        new(value.Year, value.Month, value.Day, value.Hour, value.Minute, 0, value.Kind);

    public static bool IsDue(DateTime? reminder, DateTime now) => reminder is { } at && at <= now;

    /// <summary>How long until a reminder, phrased for the notification body.</summary>
    public static string Describe(DateTime reminder, DateTime now)
    {
        var delta = TrimSeconds(reminder) - TrimSeconds(now);

        if (delta <= TimeSpan.Zero)
        {
            return "Due now";
        }

        if (delta.TotalMinutes < 60)
        {
            return Strings.Get(
                "reminder.in-minutes",
                "In {minutes} min",
                ("minutes", ((int)Math.Round(delta.TotalMinutes)).ToString(CultureInfo.InvariantCulture)));
        }

        if (delta.TotalHours < 24)
        {
            return Strings.Get(
                "reminder.in-hours",
                "In {hours} h",
                ("hours", ((int)Math.Round(delta.TotalHours)).ToString(CultureInfo.InvariantCulture)));
        }

        return Dates.When(DateShape.WeekdayDate, reminder);
    }

    private static DateTime EveningOn(DateTime now)
    {
        var evening = now.Date.AddHours(18);
        return evening > now ? evening : evening.AddDays(1);
    }
}
