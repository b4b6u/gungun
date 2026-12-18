using System.Globalization;
using Ical.Net;
using Ical.Net.CalendarComponents;
using Ical.Net.DataTypes;
using Ical.Net.Evaluation;

namespace Gungun.Services.Tasks;

/// <summary>
/// Recurrence for tasks, expressed as an iCalendar RRULE (RFC 5545) and evaluated with Ical.Net
/// rather than by hand. Keeping the rule as text means "every weekday" is one stored line, and the
/// next date comes from the same library that reads calendars, so a repeat exported to .ics means
/// the same thing here as anywhere else.
/// </summary>
public static class RecurrenceRules
{
    public const string Daily = "FREQ=DAILY";
    public const string Weekdays = "FREQ=WEEKLY;BYDAY=MO,TU,WE,TH,FR";
    public const string Weekly = "FREQ=WEEKLY";
    public const string Monthly = "FREQ=MONTHLY";

    /// <summary>How many occurrences are probed before the rule is treated as exhausted.</summary>
    private const int MaxOccurrencesProbed = 64;

    /// <summary>
    /// The first occurrence strictly after <paramref name="after"/>, counted from
    /// <paramref name="anchor"/>. Null when there is no rule or the rule names no future date.
    /// </summary>
    public static DateTime? NextAfter(string? rrule, DateTime anchor, DateTime after)
    {
        if (string.IsNullOrWhiteSpace(rrule))
        {
            return null;
        }

        try
        {
            var calendar = new Ical.Net.Calendar();
            var recurrence = new CalendarEvent
            {
                Start = new CalDateTime(anchor),
                Duration = Duration.FromMinutes(15),
            };

            recurrence.RecurrenceRule = new RecurrencePattern(rrule);
            calendar.Events.Add(recurrence);

            // The window starts a second before "after" so an occurrence sitting exactly on it is
            // still produced, then filtered: completing today's task must not recreate today.
            var windowStart = (after < anchor ? anchor : after).AddSeconds(-1);

            // v5 enumerates lazily from a start instant, so the search is bounded by count rather
            // than by an end date: the first occurrence after "after" is all this needs anyway.
            foreach (var occurrence in calendar.GetOccurrences(new CalDateTime(windowStart)).Take(MaxOccurrencesProbed))
            {
                if (occurrence.Period.StartTime.Value is { } at && at > after)
                {
                    return at;
                }
            }

            return null;
        }
        catch (Exception)
        {
            // A hand-edited or corrupt rule must not take the whole task list down with it.
            return null;
        }
    }

    /// <summary>
    /// The locale key for a rule's short badge: <c>recurrence.daily</c>, <c>recurrence.weekdays</c>,
    /// <c>recurrence.weekly</c>, <c>recurrence.monthly</c>, or empty for a one-off or unknown rule.
    /// </summary>
    public static string DescribeKey(string? rrule)
    {
        if (string.IsNullOrWhiteSpace(rrule))
        {
            return string.Empty;
        }

        var rule = rrule.ToUpperInvariant();

        if (rule.Contains("BYDAY=MO,TU,WE,TH,FR", StringComparison.Ordinal))
        {
            return "recurrence.weekdays";
        }

        if (rule.Contains("FREQ=DAILY", StringComparison.Ordinal))
        {
            return "recurrence.daily";
        }

        if (rule.Contains("FREQ=WEEKLY", StringComparison.Ordinal))
        {
            return "recurrence.weekly";
        }

        if (rule.Contains("FREQ=MONTHLY", StringComparison.Ordinal))
        {
            return "recurrence.monthly";
        }

        return string.Empty;
    }

    /// <summary>"Daily", "Weekdays", "Weekly" or "Monthly" - short enough for a row badge.</summary>
    public static string Describe(string? rrule)
    {
        if (string.IsNullOrWhiteSpace(rrule))
        {
            return string.Empty;
        }

        switch (DescribeKey(rrule))
        {
            case "recurrence.weekdays":
                return "Weekdays";
            case "recurrence.daily":
                return "Daily";
            case "recurrence.weekly":
                return "Weekly";
            case "recurrence.monthly":
                return "Monthly";
        }

        var rule = rrule.ToUpperInvariant();
        return CultureInfo.InvariantCulture.TextInfo.ToTitleCase(rule.Replace('=', ' ').ToLowerInvariant());
    }
}
