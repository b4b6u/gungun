using System;
using Gungun.Services.Tasks;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// Recurrence is delegated to Ical.Net, so these tests check the contract the app relies on:
/// what date is next, and what the row's badge says. A wrong answer here would chain wrong dates
/// down a repeating task forever.
/// </summary>
public sealed class RecurrenceRulesTests
{
    private static readonly DateTime Monday = new(2026, 11, 16, 9, 0, 0);

    [Fact]
    public void DailyMovesToTomorrow()
    {
        Assert.Equal(Monday.AddDays(1), RecurrenceRules.NextAfter(RecurrenceRules.Daily, Monday, Monday));
    }

    [Fact]
    public void DailyKeepsTheTimeOfDay()
    {
        var next = RecurrenceRules.NextAfter(RecurrenceRules.Daily, Monday, Monday.AddDays(3));

        Assert.Equal(Monday.AddDays(4), next);
        Assert.Equal(9, next!.Value.Hour);
    }

    [Fact]
    public void WeekdaysSkipsTheWeekend()
    {
        var friday = new DateTime(2026, 11, 20, 9, 0, 0);

        Assert.Equal(new DateTime(2026, 11, 23, 9, 0, 0), RecurrenceRules.NextAfter(RecurrenceRules.Weekdays, friday, friday));
    }

    [Fact]
    public void WeeklyIsSevenDaysOn()
    {
        Assert.Equal(Monday.AddDays(7), RecurrenceRules.NextAfter(RecurrenceRules.Weekly, Monday, Monday));
    }

    [Fact]
    public void MonthlyLandsInTheNextMonth()
    {
        Assert.Equal(new DateTime(2026, 12, 16, 9, 0, 0), RecurrenceRules.NextAfter(RecurrenceRules.Monthly, Monday, Monday));
    }

    [Fact]
    public void AnInstanceCreatedLateStillFindsTheNextDate()
    {
        // Completed five days late: the rule should hand back tomorrow, not the missed days.
        var next = RecurrenceRules.NextAfter(RecurrenceRules.Daily, Monday, Monday.AddDays(5).AddHours(3));

        Assert.Equal(Monday.AddDays(6), next);
    }

    [Fact]
    public void NoRuleMeansNoNextDate()
    {
        Assert.Null(RecurrenceRules.NextAfter(null, Monday, Monday));
        Assert.Null(RecurrenceRules.NextAfter(string.Empty, Monday, Monday));
    }

    [Fact]
    public void AnUnreadableRuleIsNotAnException()
    {
        Assert.Null(RecurrenceRules.NextAfter("FREQ=NONSENSE;BYDAY=XX", Monday, Monday));
    }

    [Fact]
    public void BadgesReadAsPlainEnglish()
    {
        Assert.Equal("Daily", RecurrenceRules.Describe(RecurrenceRules.Daily));
        Assert.Equal("Weekdays", RecurrenceRules.Describe(RecurrenceRules.Weekdays));
        Assert.Equal("Weekly", RecurrenceRules.Describe(RecurrenceRules.Weekly));
        Assert.Equal("Monthly", RecurrenceRules.Describe(RecurrenceRules.Monthly));
        Assert.Equal(string.Empty, RecurrenceRules.Describe(null));
    }

    [Fact]
    public void BadgesMapToLocaleKeys()
    {
        Assert.Equal("recurrence.daily", RecurrenceRules.DescribeKey(RecurrenceRules.Daily));
        Assert.Equal("recurrence.weekdays", RecurrenceRules.DescribeKey(RecurrenceRules.Weekdays));
        Assert.Equal("recurrence.weekly", RecurrenceRules.DescribeKey(RecurrenceRules.Weekly));
        Assert.Equal("recurrence.monthly", RecurrenceRules.DescribeKey(RecurrenceRules.Monthly));
    }

    [Fact]
    public void OneOffAndUnknownRulesHaveNoBadgeKey()
    {
        Assert.Equal(string.Empty, RecurrenceRules.DescribeKey(null));
        Assert.Equal(string.Empty, RecurrenceRules.DescribeKey(string.Empty));
        Assert.Equal(string.Empty, RecurrenceRules.DescribeKey("FREQ=HOURLY"));
    }

    [Fact]
    public void AWeekdayRuleAnchoredOnTheWeekendMovesToMonday()
    {
        var saturday = new DateTime(2026, 11, 21, 9, 0, 0);

        Assert.Equal(new DateTime(2026, 11, 23, 9, 0, 0), RecurrenceRules.NextAfter(RecurrenceRules.Weekdays, saturday, saturday));
    }

    [Fact]
    public void AFutureDeadlineIsItsOwnNextOccurrence()
    {
        // A task dated tomorrow, completed a day early, must not roll to the day after tomorrow.
        var tomorrow = Monday.AddDays(1);

        Assert.Equal(tomorrow, RecurrenceRules.NextAfter(RecurrenceRules.Daily, tomorrow, Monday));
    }
}
