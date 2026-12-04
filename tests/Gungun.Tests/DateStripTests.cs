using Gungun.Services.Calendar;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// The week strip's arithmetic against a fixed date: Friday 30 October 2026 is the day in the
/// reference, so the letters and the chosen circle have one known right answer.
/// </summary>
public sealed class DateStripTests
{
    private static readonly DateTime Friday = new(2026, 10, 30);

    [Fact]
    public void SevenDaysStartAtTheAnchor()
    {
        var cells = DateStripLogic.Build(Friday, Friday);

        Assert.Equal(DateStripLogic.DayCount, cells.Count);
        Assert.Equal(Friday, cells[0].Date);
        Assert.Equal(Friday.AddDays(6), cells[6].Date);
        Assert.Equal(5, cells[6].Date.Day);
    }

    [Fact]
    public void TheLettersRunFromFriday()
    {
        var letters = DateStripLogic.Build(Friday, Friday).Select(cell => cell.Letter);

        Assert.Equal(new[] { "F", "S", "S", "M", "T", "W", "T" }, letters);
    }

    [Fact]
    public void OnlyTheChosenDayIsMarked()
    {
        var cells = DateStripLogic.Build(Friday, Friday.AddDays(3));

        Assert.Single(cells, cell => cell.IsSelected);
        Assert.True(cells[3].IsSelected);
        Assert.Equal(2, cells[3].Date.Day);
    }

    [Fact]
    public void AChosenDayOutsideTheWeekMarksNothing()
    {
        var cells = DateStripLogic.Build(Friday, Friday.AddDays(30));

        Assert.DoesNotContain(cells, cell => cell.IsSelected);
    }

    [Fact]
    public void ActivityBecomesAtMostThreeDots()
    {
        var cells = DateStripLogic.Build(Friday, Friday, date => date.Day == 30 ? 9 : date.Day == 31 ? 2 : 0);

        Assert.Equal(DateStripLogic.MaxActivity, cells[0].Activity);
        Assert.Equal(2, cells[1].Activity);
        Assert.All(cells.Skip(2), cell => Assert.Equal(0, cell.Activity));
    }

    [Fact]
    public void NoActivitySourceMeansNoDots()
    {
        Assert.All(DateStripLogic.Build(Friday, Friday), cell => Assert.Equal(0, cell.Activity));
    }

    [Fact]
    public void TheLabelIsTheAnchorDayAndMonth()
    {
        Assert.Equal("Oct 30", DateStripLogic.MonthLabel(Friday));
        Assert.Equal("Nov 6", DateStripLogic.MonthLabel(Friday.AddDays(7)));
    }

    [Fact]
    public void TheSameDayCheckIgnoresTheTimeOfDay()
    {
        var afternoon = Friday.AddHours(15).AddMinutes(42);

        Assert.True(DateStripLogic.IsSameDay(afternoon, Friday.AddHours(23)));
    }
}
