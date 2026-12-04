using System.Globalization;
using Gungun.Localization;

namespace Gungun.Pro.Week;

/// <summary>One task as the board sees it. Deliberately not the entity, so the layout is testable.</summary>
internal sealed record WeekCard(
    Guid Id,
    string Title,
    DateTime? Deadline,
    bool IsCompleted,
    DateTime CreatedAt,
    Guid? CategoryId = null);

/// <summary>A single day column: what it is called, and what sits in it.</summary>
internal sealed record WeekColumn(
    DateTime Date,
    string Label,
    string DateLabel,
    IReadOnlyList<WeekCard> Cards);

/// <summary>
/// The week board's rules, with no WinUI in them: which day a task belongs to, what the columns are
/// called, how they are ordered, and what is still in the inbox. Everything here is decided from the
/// <c>today</c> passed in, so the tests are stable and the window can re-derive the board after every
/// drag without holding state of its own.
/// </summary>
internal static class WeekBoard
{
    /// <summary>
    /// A week is seven days. Only four fit the notch at its 1000 DIP width, so the board runs past
    /// the right edge and the chevron on that edge pages through the rest - a section called "Week"
    /// that quietly stopped on Wednesday was the bug.
    /// </summary>
    internal const int DayCount = 7;

    /// <summary>The default time a task lands on when it is dragged out of the inbox.</summary>
    internal static readonly TimeSpan DefaultTime = new(17, 0, 0);

    /// <summary>Monday-based week containing <paramref name="today"/>, shifted by whole weeks.</summary>
    internal static DateTime WeekStart(DateTime today, int weekOffset)
    {
        var date = today.Date;
        var sinceMonday = ((int)date.DayOfWeek + 6) % 7;
        return date.AddDays(-sinceMonday + (weekOffset * 7));
    }

    /// <summary>
    /// Where the board opens: today, not the Monday of this week. A week view that starts on Monday
    /// hides the afternoon you are standing in.
    /// </summary>
    internal static DateTime RangeStart(DateTime today, int weekOffset) =>
        today.Date.AddDays(weekOffset * 7);

    internal static string RangeLabel(DateTime start, int days = DayCount) =>
        Dates.When(DateShape.DayMonth, start) + " – " + Dates.When(DateShape.DayMonth, start.AddDays(days - 1));

    internal static string LabelFor(DateTime date, DateTime today)
    {
        var delta = (date.Date - today.Date).Days;
        return delta switch
        {
            0 => Strings.Get("common.today", "Today"),
            1 => Strings.Get("common.tomorrow", "Tomorrow"),
            _ => Dates.When(DateShape.WeekdayLong, date),
        };
    }

    /// <summary>Tasks with no day yet, oldest first: the inbox is a queue, not a pile.</summary>
    internal static IReadOnlyList<WeekCard> InboxCards(IEnumerable<WeekCard> cards, Guid? categoryId = null) =>
        cards.Where(card => !card.IsCompleted && card.Deadline is null)
            .Where(card => categoryId is null || card.CategoryId == categoryId)
            .OrderBy(card => card.CreatedAt)
            .ThenBy(card => card.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();

    /// <summary>
    /// Builds the visible columns: only the days in range, only open tasks, ordered by clock then
    /// title so two tasks at 17:00 keep a stable order.
    /// </summary>
    internal static IReadOnlyList<WeekColumn> Build(
        IEnumerable<WeekCard> cards,
        DateTime rangeStart,
        DateTime today,
        Guid? categoryId = null)
    {
        var open = cards
            .Where(card => !card.IsCompleted && card.Deadline is not null)
            .Where(card => categoryId is null || card.CategoryId == categoryId)
            .ToList();
        var columns = new List<WeekColumn>(DayCount);

        for (var offset = 0; offset < DayCount; offset++)
        {
            var date = rangeStart.Date.AddDays(offset);
            var dayCards = open
                .Where(card => card.Deadline!.Value.Date == date)
                .OrderBy(card => card.Deadline!.Value.TimeOfDay)
                .ThenBy(card => card.Title, StringComparer.OrdinalIgnoreCase)
                .ToList();

            columns.Add(new WeekColumn(
                date,
                LabelFor(date, today),
                Dates.When(DateShape.DayMonth, date),
                dayCards));
        }

        return columns;
    }

    /// <summary>
    /// The deadline a task takes when it is dropped on <paramref name="date"/>. A task that already
    /// had a time keeps it; one dragged out of the inbox lands at the end of the working day.
    /// </summary>
    internal static DateTime DeadlineFor(DateTime? existing, DateTime date)
    {
        var time = existing?.TimeOfDay ?? DefaultTime;
        return date.Date + time;
    }

    internal static bool IsToday(DateTime date, DateTime today) => date.Date == today.Date;
}
