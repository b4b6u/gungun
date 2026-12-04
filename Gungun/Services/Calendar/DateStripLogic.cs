using System.Globalization;
using Gungun.Localization;

namespace Gungun.Services.Calendar;

/// <summary>One day in the strip: its letter, whether it is the chosen day, and how busy it is.</summary>
internal sealed record DateCell(DateTime Date, string Letter, bool IsSelected, int Activity);

/// <summary>
/// The date strip's arithmetic, kept out of the window: seven days from an anchor, one letter each,
/// the chosen day marked, and the busy days counted. The anchor is the Monday of the visible week
/// (<see cref="CalendarWeek"/>), so the strip reads M T W T F S S. Everything comes from
/// <see cref="DateTime"/> and the invariant calendar, so the answer does not depend on the
/// machine's locale.
/// </summary>
internal static class DateStripLogic
{
    internal const int DayCount = 7;

    /// <summary>Three dots is as much activity as a cell can show before it becomes noise.</summary>
    internal const int MaxActivity = 3;

    internal static IReadOnlyList<DateCell> Build(
        DateTime anchor,
        DateTime selected,
        Func<DateTime, int>? activity = null)
    {
        var start = anchor.Date;
        var cells = new List<DateCell>(DayCount);

        for (var offset = 0; offset < DayCount; offset++)
        {
            var date = start.AddDays(offset);
            var busy = activity?.Invoke(date) ?? 0;

            cells.Add(new DateCell(
                date,
                LetterFor(date),
                IsSameDay(date, selected),
                Math.Clamp(busy, 0, MaxActivity)));
        }

        return cells;
    }

    /// <summary>The first letter of the weekday name: F, S, S, M, T, W, T.</summary>
    internal static string LetterFor(DateTime date) =>
        Dates.When(DateShape.Weekday, date)[..1];

    /// <summary>"30 Oct", as the compact header in the reference shows it.</summary>
    internal static string MonthLabel(DateTime anchor) =>
        Dates.When(DateShape.DayMonth, anchor);

    internal static bool IsSameDay(DateTime left, DateTime right) => left.Date == right.Date;

}
