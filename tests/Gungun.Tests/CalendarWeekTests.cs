using System.Globalization;
using Gungun.Services.Calendar;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// The Events card's window: a Monday-first week that never re-flows around the chosen day.
/// Thursday 19 November 2026 is the day in the reference shots, so its week starts on Monday the
/// 16th and ends on Sunday the 22nd.
/// </summary>
public sealed class CalendarWeekTests
{
    private static readonly DateTime Thursday = new(2026, 11, 19);
    private static readonly DateTime Monday = new(2026, 11, 16);

    [Fact]
    public void AWeekIsSevenDays() => Assert.Equal(7, CalendarWeek.DayCount);

    [Fact]
    public void MondayIsWhereTheWeekStarts() => Assert.Equal(Monday, CalendarWeek.Start(Thursday));

    [Fact]
    public void EveryDayOfTheWeekStartsThere()
    {
        for (var offset = 0; offset < CalendarWeek.DayCount; offset++)
        {
            var day = Monday.AddDays(offset);

            Assert.Equal(Monday, CalendarWeek.Start(day));
            Assert.Equal(offset, CalendarWeek.OffsetFromMonday(day.DayOfWeek));
        }
    }

    [Fact]
    public void StartDropsTheTimeOfDay()
    {
        var lateEvening = Monday.AddHours(23).AddMinutes(59);

        Assert.Equal(Monday, CalendarWeek.Start(lateEvening));
    }

    [Fact]
    public void SameWeekHoldsSundayThroughSunday()
    {
        Assert.True(CalendarWeek.SameWeek(Monday, Monday.AddDays(6)));
        Assert.False(CalendarWeek.SameWeek(Monday.AddDays(-1), Monday));
        Assert.False(CalendarWeek.SameWeek(Monday.AddDays(7), Monday.AddDays(6)));
    }

    [Fact]
    public void StepMovesWholeWeeks()
    {
        Assert.Equal(Monday.AddDays(-7), CalendarWeek.Step(Monday, -1));
        Assert.Equal(Monday.AddDays(14), CalendarWeek.Step(Monday, 2));
        Assert.Equal(Monday, CalendarWeek.Step(Monday, 0));
    }

    [Fact]
    public void StepFromMidWeekStillLandsOnAMonday() => Assert.Equal(Monday.AddDays(7), CalendarWeek.Step(Thursday, 1));

    [Fact]
    public void DaysRunMondayToSunday()
    {
        var days = CalendarWeek.Days(Monday);

        Assert.Equal(CalendarWeek.DayCount, days.Count);
        Assert.Equal(Monday, days[0]);
        Assert.Equal(Monday.AddDays(6), days[6]);
        Assert.Equal(DayOfWeek.Sunday, days[6].DayOfWeek);
        Assert.Equal(
            new[] { "M", "T", "W", "T", "F", "S", "S" },
            days.Select(DateStripLogic.LetterFor));
    }

    [Fact]
    public void LabelStaysInsideOneMonth() => Assert.Equal("16–22 Nov", CalendarWeek.Label(Monday));

    [Fact]
    public void LabelNamesBothMonthsWhenTheWeekStraddlesOne()
    {
        var monday = new DateTime(2026, 10, 26);

        Assert.Equal("26 Oct – 1 Nov", CalendarWeek.Label(monday));
    }

    [Fact]
    public void LabelNamesBothYearsWhenTheWeekStraddlesOne()
    {
        var monday = new DateTime(2026, 12, 28);

        Assert.Equal("28 Dec – 3 Jan", CalendarWeek.Label(monday));
    }

    [Fact]
    public void TheLabelIgnoresTheMachineLocale()
    {
        var culture = CultureInfo.CurrentCulture;

        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");

            Assert.Equal("16–22 Nov", CalendarWeek.Label(Monday));
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    [Fact]
    public void SameDayIgnoresTheTimeOfDay()
    {
        Assert.True(CalendarWeek.SameDay(Thursday, Thursday.AddHours(22)));
        Assert.False(CalendarWeek.SameDay(Thursday, Thursday.AddDays(1)));
    }

    [Fact]
    public void AnAppointmentCoversTheDayItSitsIn()
    {
        var start = new DateTimeOffset(new DateTime(2026, 11, 19, 9, 30, 0));
        var end = start.AddHours(1);

        Assert.True(CalendarWeek.CoversDay(start, end, Thursday));
        Assert.False(CalendarWeek.CoversDay(start, end, Thursday.AddDays(1)));
        Assert.False(CalendarWeek.CoversDay(start, end, Thursday.AddDays(-1)));
    }

    [Fact]
    public void AnAllDayAppointmentCoversOnlyItsOwnDay()
    {
        var start = new DateTimeOffset(new DateTime(2026, 11, 19, 0, 0, 0));
        var end = start.AddDays(1);

        Assert.True(CalendarWeek.CoversDay(start, end, Thursday));
        Assert.False(CalendarWeek.CoversDay(start, end, Thursday.AddDays(1)));
    }

    [Fact]
    public void AnOvernightAppointmentCoversBothDays()
    {
        var start = new DateTimeOffset(new DateTime(2026, 11, 19, 22, 0, 0));
        var end = start.AddHours(4);

        Assert.True(CalendarWeek.CoversDay(start, end, Thursday));
        Assert.True(CalendarWeek.CoversDay(start, end, Thursday.AddDays(1)));
        Assert.False(CalendarWeek.CoversDay(start, end, Thursday.AddDays(2)));
    }

    [Fact]
    public void AZeroLengthAppointmentStillShowsOnItsDay()
    {
        var start = new DateTimeOffset(new DateTime(2026, 11, 19, 12, 0, 0));

        Assert.True(CalendarWeek.CoversDay(start, start, Thursday));
        Assert.False(CalendarWeek.CoversDay(start, start, Thursday.AddDays(1)));
    }
}
