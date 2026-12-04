using System.Globalization;
using Gungun.Localization;

namespace Gungun.Services.Calendar;

/// <summary>
/// Monday-first week arithmetic for the Events card. The card shows one whole calendar week and
/// never re-flows it around the chosen day: picking a date inside the week only moves the highlight,
/// and the window itself only moves when the week is paged or the date rolls over into a new one.
/// </summary>
internal static class CalendarWeek
{
    /// <summary>A week is seven days, Monday through Sunday.</summary>
    internal const int DayCount = 7;

    /// <summary>Monday is 0 and Sunday is 6, so a row always reads M T W T F S S.</summary>
    internal static int OffsetFromMonday(DayOfWeek day) => ((int)day + 6) % 7;

    /// <summary>The Monday that starts the week containing <paramref name="date"/>.</summary>
    internal static DateTime Start(DateTime date)
    {
        var day = date.Date;
        return day.AddDays(-OffsetFromMonday(day.DayOfWeek));
    }

    internal static bool SameWeek(DateTime left, DateTime right) => Start(left) == Start(right);

    internal static bool SameDay(DateTime left, DateTime right) => left.Date == right.Date;

    /// <summary>
    /// Whether an appointment covers <paramref name="day"/>, so an all-day or overnight entry still
    /// appears on every day it touches. A zero-length entry counts as happening where it starts.
    /// </summary>
    internal static bool CoversDay(DateTimeOffset start, DateTimeOffset end, DateTime day)
    {
        var dayStart = day.Date;
        var dayEnd = dayStart.AddDays(1);
        var first = start.LocalDateTime;
        var last = end.LocalDateTime;

        return last > first
            ? first < dayEnd && last > dayStart
            : SameDay(first, dayStart);
    }

    /// <summary>The Monday <paramref name="weeks"/> weeks after this one; negative goes back.</summary>
    internal static DateTime Step(DateTime weekStart, int weeks) =>
        Start(weekStart).AddDays(DayCount * weeks);

    /// <summary>The seven dates of the week, Monday first.</summary>
    internal static IReadOnlyList<DateTime> Days(DateTime weekStart)
    {
        var start = Start(weekStart);
        var days = new List<DateTime>(DayCount);

        for (var offset = 0; offset < DayCount; offset++)
        {
            days.Add(start.AddDays(offset));
        }

        return days;
    }

    /// <summary>
    /// "17–23 Nov", and "27 Oct – 2 Nov" for a week that straddles a month, so the range is readable
    /// without counting the strip's numbers.
    /// </summary>
    internal static string Label(DateTime weekStart)
    {
        var first = Start(weekStart);
        var last = first.AddDays(DayCount - 1);

        return first.Month == last.Month
            ? $"{first.Day}–{last.Day} {Month(first)}"
            : $"{first.Day} {Month(first)} – {last.Day} {Month(last)}";
    }

    private static string Month(DateTime date) => Dates.When(DateShape.Month, date);
}
