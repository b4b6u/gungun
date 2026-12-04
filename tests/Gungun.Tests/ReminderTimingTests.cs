using System;
using Gungun.Services.Tasks;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// The reminder arithmetic, checked against a fixed clock. Everything here decides what the bell
/// shows and when a banner appears, so it is the part worth pinning down.
/// </summary>
public sealed class ReminderTimingTests
{
    private static readonly DateTime Afternoon = new(2026, 11, 16, 14, 5, 30);

    [Fact]
    public void FifteenMinutesLandsOnTheQuarterHour()
    {
        Assert.Equal(new DateTime(2026, 11, 16, 14, 20, 0), ReminderTiming.Resolve(Afternoon, ReminderPreset.InFifteenMinutes));
    }

    [Fact]
    public void PresetsDropTheSecondsSoTheReadoutIsExact()
    {
        Assert.Equal(0, ReminderTiming.Resolve(Afternoon, ReminderPreset.InOneHour).Second);
        Assert.Equal(0, ReminderTiming.Resolve(Afternoon, ReminderPreset.InThreeHours).Second);
    }

    [Fact]
    public void EveningMeansSixPmToday()
    {
        Assert.Equal(new DateTime(2026, 11, 16, 18, 0, 0), ReminderTiming.Resolve(Afternoon, ReminderPreset.ThisEvening));
    }

    [Fact]
    public void EveningRollsToTomorrowOnceSixHasPassed()
    {
        var lateEvening = new DateTime(2026, 11, 16, 19, 30, 0);

        Assert.Equal(new DateTime(2026, 11, 17, 18, 0, 0), ReminderTiming.Resolve(lateEvening, ReminderPreset.ThisEvening));
    }

    [Fact]
    public void MorningIsNineTomorrow()
    {
        Assert.Equal(new DateTime(2026, 11, 17, 9, 0, 0), ReminderTiming.Resolve(Afternoon, ReminderPreset.TomorrowMorning));
    }

    [Fact]
    public void LabelReadsAsATimeNotADate()
    {
        Assert.Equal("5:00 PM", ReminderTiming.Label(new DateTime(2026, 11, 16, 17, 0, 0)));
        Assert.Equal("6:30 PM", ReminderTiming.Label(new DateTime(2026, 11, 16, 18, 30, 42)));
        Assert.Equal("9:05 AM", ReminderTiming.Label(new DateTime(2026, 11, 16, 9, 5, 0)));
    }

    [Fact]
    public void SnoozeCountsFromNowNotFromTheMissedMoment()
    {
        var overdue = new DateTime(2026, 11, 16, 13, 0, 0);

        Assert.True(ReminderTiming.IsDue(overdue, Afternoon));
        Assert.Equal(new DateTime(2026, 11, 16, 14, 15, 0), ReminderTiming.SnoozeUntil(Afternoon, 10));
    }

    [Fact]
    public void NoReminderIsNeverDue()
    {
        Assert.False(ReminderTiming.IsDue(null, Afternoon));
    }

    [Fact]
    public void AFutureReminderIsNotDueYet()
    {
        Assert.False(ReminderTiming.IsDue(new DateTime(2026, 11, 16, 15, 0, 0), Afternoon));
    }

    [Fact]
    public void DescribeSpellsOutHowLongIsLeft()
    {
        Assert.Equal("Due now", ReminderTiming.Describe(new DateTime(2026, 11, 16, 14, 0, 0), Afternoon));
        Assert.Equal("In 25 min", ReminderTiming.Describe(new DateTime(2026, 11, 16, 14, 30, 0), Afternoon));
        Assert.Equal("In 3 h", ReminderTiming.Describe(new DateTime(2026, 11, 16, 17, 5, 0), Afternoon));
        Assert.Equal("Wed, Nov 18", ReminderTiming.Describe(new DateTime(2026, 11, 18, 9, 0, 0), Afternoon));
    }

    [Fact]
    public void TrimSecondsKeepsTheMinuteAndTheKind()
    {
        var trimmed = ReminderTiming.TrimSeconds(Afternoon);

        Assert.Equal(new DateTime(2026, 11, 16, 14, 5, 0), trimmed);
        Assert.Equal(Afternoon.Kind, trimmed.Kind);
    }
}
