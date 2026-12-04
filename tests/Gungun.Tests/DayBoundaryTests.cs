using System;
using Gungun.Services.Tasks;
using Xunit;

namespace Gungun.Tests;

public sealed class DayBoundaryTests
{
    [Fact]
    public void LateEveningBelongsToToday()
    {
        Assert.Equal(new DateTime(2026, 11, 17), DayBoundary.DayOf(new DateTime(2026, 11, 17, 22, 30, 0)));
    }

    [Fact]
    public void OneInTheMorningStillCountsAsTheEveningBefore()
    {
        Assert.Equal(new DateTime(2026, 11, 17), DayBoundary.DayOf(new DateTime(2026, 11, 18, 1, 30, 0)));
    }

    [Fact]
    public void AfterTheRolloverItIsANewDay()
    {
        Assert.Equal(new DateTime(2026, 11, 18), DayBoundary.DayOf(new DateTime(2026, 11, 18, 3, 0, 0)));
    }

    [Fact]
    public void TheKeyIsStableForTheSameEvening()
    {
        Assert.Equal("2026-11-17", DayBoundary.DayKey(new DateTime(2026, 11, 18, 2, 59, 0)));
    }

    [Theory]
    [InlineData(20, false)]
    [InlineData(21, true)]
    [InlineData(23, true)]
    [InlineData(1, true)]
    [InlineData(2, true)]
    [InlineData(3, false)]
    [InlineData(12, false)]
    public void ThePromptWaitsForTheConfiguredHour(int hour, bool expected)
    {
        Assert.Equal(expected, DayBoundary.IsWrapWindowOpen(new DateTime(2026, 11, 17, hour, 0, 0), 21, 3));
    }

    [Fact]
    public void TheWindowClosesWhenTheDayRollsOver()
    {
        Assert.False(DayBoundary.IsWrapWindowOpen(new DateTime(2026, 11, 18, 3, 0, 0), 21, 3));
        Assert.False(DayBoundary.IsWrapWindowOpen(new DateTime(2026, 11, 18, 11, 0, 0), 21, 3));
    }

    [Fact]
    public void OpeningTheAppAfterMidnightStillOffersTheEveningBefore()
    {
        // The 17th was never offered; at 00:40 on the 18th the window is still open for it.
        Assert.True(DayBoundary.ShouldPromptWrap(
            new DateTime(2026, 11, 18, 0, 40, 0), 21, 3, "2026-11-16"));
    }

    [Fact]
    public void AConfiguredRolloverMovesWhenTheEveningEnds()
    {
        Assert.True(DayBoundary.IsWrapWindowOpen(new DateTime(2026, 11, 18, 4, 30, 0), 21, 5));
        Assert.False(DayBoundary.IsWrapWindowOpen(new DateTime(2026, 11, 18, 5, 0, 0), 21, 5));
    }

    [Fact]
    public void ThePromptOpensOnceTheEveningArrives()
    {
        Assert.True(DayBoundary.ShouldPromptWrap(
            new DateTime(2026, 11, 17, 21, 5, 0), 21, 3, string.Empty));
    }

    [Fact]
    public void TheSameEveningIsNotOfferedTwice()
    {
        Assert.False(DayBoundary.ShouldPromptWrap(
            new DateTime(2026, 11, 17, 22, 40, 0), 21, 3, "2026-11-17"));
    }

    [Fact]
    public void ALateSessionIsStillTheEveningBefore()
    {
        // 00:40 belongs to the 17th, and that evening was already offered before midnight.
        Assert.False(DayBoundary.ShouldPromptWrap(
            new DateTime(2026, 11, 18, 0, 40, 0), 21, 3, "2026-11-17"));
    }

    [Fact]
    public void ANewDayIsANewOffer()
    {
        Assert.True(DayBoundary.ShouldPromptWrap(
            new DateTime(2026, 11, 18, 21, 1, 0), 21, 3, "2026-11-17"));
    }

    [Fact]
    public void TheConfiguredHourMovesTheOffer()
    {
        Assert.False(DayBoundary.ShouldPromptWrap(
            new DateTime(2026, 11, 17, 18, 30, 0), 19, 3, string.Empty));
        Assert.True(DayBoundary.ShouldPromptWrap(
            new DateTime(2026, 11, 17, 19, 0, 0), 19, 3, string.Empty));
    }

    [Fact]
    public void NextPromptIsNowWhenTheEveningIsDue()
    {
        var now = new DateTime(2026, 11, 17, 22, 15, 0);
        Assert.Equal(now, DayBoundary.NextPrompt(now, 21, 3, string.Empty));
    }

    [Fact]
    public void NextPromptSkipsAnEveningAlreadyOffered()
    {
        var next = DayBoundary.NextPrompt(new DateTime(2026, 11, 17, 22, 15, 0), 21, 3, "2026-11-17");
        Assert.Equal(new DateTime(2026, 11, 18, 21, 0, 0), next);
    }

    [Fact]
    public void NextPromptBeforeTheHourIsLaterToday()
    {
        var next = DayBoundary.NextPrompt(new DateTime(2026, 11, 17, 14, 5, 0), 21, 3, "2026-11-16");
        Assert.Equal(new DateTime(2026, 11, 17, 21, 0, 0), next);
    }

    [Fact]
    public void NextPromptAfterMidnightLooksAtTheEveningBefore()
    {
        // 01:00 on the 18th belongs to the 17th: offered already, so the next one is tonight.
        var next = DayBoundary.NextPrompt(new DateTime(2026, 11, 18, 1, 0, 0), 21, 3, "2026-11-17");
        Assert.Equal(new DateTime(2026, 11, 18, 21, 0, 0), next);
    }
}
