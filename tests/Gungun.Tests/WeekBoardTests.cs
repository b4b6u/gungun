using Gungun.Pro.Week;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// The board's rules with a fixed clock: 16 November 2026 is a Monday, so the weekday labels have a
/// known answer and the tests do not drift with the calendar.
/// </summary>
public sealed class WeekBoardTests
{
    private static readonly DateTime Monday = new(2026, 11, 16, 9, 0, 0);

    private static WeekCard Card(string title, DateTime? deadline, bool done = false, int createdDay = 1) =>
        new(Guid.NewGuid(), title, deadline, done, Monday.AddDays(createdDay - 1).AddHours(8));

    [Fact]
    public void TheBoardStartsTodayNotMonday()
    {
        // A Wednesday, with the week having begun on the Monday before it.
        var wednesday = Monday.AddDays(2);

        Assert.Equal(wednesday.Date, WeekBoard.RangeStart(wednesday, 0));
        Assert.Equal(Monday.Date, WeekBoard.RangeStart(Monday, 0));
    }

    [Fact]
    public void WeekOffsetMovesBySevenDays()
    {
        Assert.Equal(Monday.AddDays(7).Date, WeekBoard.RangeStart(Monday, 1));
        Assert.Equal(Monday.AddDays(-7).Date, WeekBoard.RangeStart(Monday, -1));
    }

    [Fact]
    public void TheFirstTwoColumnsAreNamedAndTheRestAreWeekdays()
    {
        Assert.Equal("Today", WeekBoard.LabelFor(Monday, Monday));
        Assert.Equal("Tomorrow", WeekBoard.LabelFor(Monday.AddDays(1), Monday));
        Assert.Equal("Wednesday", WeekBoard.LabelFor(Monday.AddDays(2), Monday));
    }

    [Fact]
    public void RangeLabelSpansTheWholeWeek()
    {
        Assert.Equal("Nov 16 – Nov 22", WeekBoard.RangeLabel(Monday));
        Assert.Equal(7, WeekBoard.DayCount);
    }

    [Fact]
    public void OnlyOpenDatedTasksReachTheColumns()
    {
        var cards = new[]
        {
            Card("dated", Monday.Date.AddHours(9)),
            Card("done", Monday.Date.AddHours(10), done: true),
            Card("undated", null),
        };

        var columns = WeekBoard.Build(cards, Monday, Monday);

        Assert.Equal(7, columns.Count);
        Assert.Single(columns[0].Cards);
        Assert.Equal("dated", columns[0].Cards[0].Title);
        Assert.All(columns.Skip(1), column => Assert.Empty(column.Cards));
    }

    [Fact]
    public void TasksOnTheSameDayAreOrderedByClockThenTitle()
    {
        var cards = new[]
        {
            Card("Zebra", Monday.Date.AddHours(17)),
            Card("Alpha", Monday.Date.AddHours(17)),
            Card("Brunch", Monday.Date.AddHours(11)),
        };

        var today = WeekBoard.Build(cards, Monday, Monday)[0];

        Assert.Equal(new[] { "Brunch", "Alpha", "Zebra" }, today.Cards.Select(card => card.Title));
    }

    [Fact]
    public void TheInboxIsUndatedOpenTasksOldestFirst()
    {
        var cards = new[]
        {
            Card("newer", null, createdDay: 3),
            Card("oldest", null, createdDay: 1),
            Card("middle", null, createdDay: 2),
            Card("done", null, done: true),
            Card("dated", Monday.Date.AddHours(9)),
        };

        var inbox = WeekBoard.InboxCards(cards);

        Assert.Equal(new[] { "oldest", "middle", "newer" }, inbox.Select(card => card.Title));
    }

    [Fact]
    public void ADropOntoADayKeepsTheClockItAlreadyHad()
    {
        var deadline = WeekBoard.DeadlineFor(Monday.Date.AddHours(9.5), Monday.Date.AddDays(2));

        Assert.Equal(Monday.Date.AddDays(2).AddHours(9.5), deadline);
    }

    [Fact]
    public void ADropFromTheInboxLandsAtTheEndOfTheWorkingDay()
    {
        var deadline = WeekBoard.DeadlineFor(null, Monday.Date.AddDays(1));

        Assert.Equal(Monday.Date.AddDays(1).AddHours(17), deadline);
    }

    [Fact]
    public void WeekStartIsMondayBased()
    {
        var sunday = new DateTime(2026, 11, 22, 12, 0, 0);

        Assert.Equal(Monday.Date, WeekBoard.WeekStart(sunday, 0));
        Assert.Equal(Monday.Date, WeekBoard.WeekStart(Monday, 0));
    }
}
