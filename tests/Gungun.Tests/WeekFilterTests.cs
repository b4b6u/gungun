using Gungun.Pro.Week;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// Filtering the week board by category. The board is the place where a label earns its keep: the
/// filter narrows both the columns and the inbox, and "All" must mean exactly the old behaviour.
/// </summary>
public sealed class WeekFilterTests
{
    private static readonly DateTime Monday = new(2026, 11, 16, 9, 0, 0);

    private static readonly Guid Work = Guid.NewGuid();
    private static readonly Guid Home = Guid.NewGuid();

    private static WeekCard Card(string title, DateTime? deadline, Guid? category) =>
        new(Guid.NewGuid(), title, deadline, false, Monday.AddHours(-1), category);

    private static IEnumerable<WeekCard> Cards() => new[]
    {
        Card("Standup", Monday.AddHours(10), Work),
        Card("Invoice", Monday.AddDays(1).AddHours(10), Work),
        Card("Fix fence", Monday.AddDays(1).AddHours(15), Home),
        Card("Someday", null, Home),
        Card("Untagged", null, null),
    };

    [Fact]
    public void NoFilterKeepsEveryCard()
    {
        var inbox = WeekBoard.InboxCards(Cards());
        Assert.Equal(new[] { "Someday", "Untagged" }, inbox.Select(card => card.Title).OrderBy(title => title));

        var columns = WeekBoard.Build(Cards(), Monday, Monday);
        Assert.Equal(3, columns.Sum(column => column.Cards.Count));
    }

    [Fact]
    public void TheFilterNarrowsTheInboxToo()
    {
        var inbox = WeekBoard.InboxCards(Cards(), Home);

        Assert.Equal(new[] { "Someday" }, inbox.Select(card => card.Title));
    }

    [Fact]
    public void TheFilterNarrowsEveryColumn()
    {
        var columns = WeekBoard.Build(Cards(), Monday, Monday, Work);
        var visible = columns.SelectMany(column => column.Cards).Select(card => card.Title);

        Assert.Equal(new[] { "Invoice", "Standup" }, visible.OrderBy(title => title));

        // The columns themselves stay put, so the board does not jump when a filter is applied.
        Assert.Equal(WeekBoard.DayCount, columns.Count);
    }

    [Fact]
    public void AFilterWithNothingInItLeavesEmptyColumnsRatherThanNone()
    {
        var empty = Guid.NewGuid();
        var columns = WeekBoard.Build(Cards(), Monday, Monday, empty);

        Assert.Equal(WeekBoard.DayCount, columns.Count);
        Assert.All(columns, column => Assert.Empty(column.Cards));
        Assert.Empty(WeekBoard.InboxCards(Cards(), empty));
    }
}
