using Gungun.Pro.Nlp;
using Gungun.Settings;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// The parser runs against a fixed clock so these tests say the same thing in 2031. Every case here
/// is a line someone could actually type into the task box.
/// </summary>
public sealed class QuickAddTests
{
    // 16 November 2026, a Monday, 08:00 - before the working day starts.
    private static readonly DateTime MondayMorning = new(2026, 11, 16, 8, 0, 0);

    [Fact]
    public void PlainSentenceIsLeftAlone()
    {
        var result = QuickAddParser.Parse("Write the onboarding notes", MondayMorning);

        Assert.Equal("Write the onboarding notes", result.Title);
        Assert.Null(result.Deadline);
        Assert.False(result.Matched);
    }

    [Fact]
    public void DayAndTimeBecomeADeadline()
    {
        var result = QuickAddParser.Parse("Call the dentist tomorrow at 3pm", MondayMorning);

        Assert.Equal("Call the dentist", result.Title);
        Assert.Equal(new DateTime(2026, 11, 17, 15, 0, 0), result.Deadline);
        Assert.True(result.Matched);
    }

    [Fact]
    public void BareTimeTodayStaysToday()
    {
        var result = QuickAddParser.Parse("Standup 9:15", MondayMorning);

        Assert.Equal("Standup", result.Title);
        Assert.Equal(new DateTime(2026, 11, 16, 9, 15, 0), result.Deadline);
    }

    [Theory]
    [InlineData("Ship the release friday", 2026, 11, 20)]
    [InlineData("Review the deck thursday", 2026, 11, 19)]
    [InlineData("Retro monday", 2026, 11, 23)] // today is Monday, so a bare "monday" means next week
    public void WeekdaysRollForward(string input, int year, int month, int day)
    {
        var result = QuickAddParser.Parse(input, MondayMorning);

        Assert.Equal(new DateTime(year, month, day, 17, 0, 0), result.Deadline);
    }

    [Fact]
    public void RelativeDaysCountFromToday()
    {
        var result = QuickAddParser.Parse("Read the paper in 2 days", MondayMorning);

        Assert.Equal("Read the paper", result.Title);
        Assert.Equal(new DateTime(2026, 11, 18, 17, 0, 0), result.Deadline);
    }

    [Fact]
    public void RelativeWeeksCountSevenDaysEach()
    {
        var result = QuickAddParser.Parse("Renew the domain in 2 weeks", MondayMorning);

        Assert.Equal("Renew the domain", result.Title);
        Assert.Equal(new DateTime(2026, 11, 30, 17, 0, 0), result.Deadline);
    }

    [Fact]
    public void ADateOnlyLineKeepsItsWords()
    {
        var result = QuickAddParser.Parse("tomorrow", MondayMorning);

        Assert.Equal("tomorrow", result.Title);
        Assert.Equal(new DateTime(2026, 11, 17, 17, 0, 0), result.Deadline);
    }

    [Fact]
    public void TimeThatHasPassedMovesToTomorrow()
    {
        var evening = new DateTime(2026, 11, 16, 20, 0, 0);

        var result = QuickAddParser.Parse("Walk the dog at 9am", evening);

        Assert.Equal("Walk the dog", result.Title);
        Assert.Equal(new DateTime(2026, 11, 17, 9, 0, 0), result.Deadline);
    }

    [Fact]
    public void TonightMeansSevenInTheEvening()
    {
        var result = QuickAddParser.Parse("Call mum tonight", MondayMorning);

        Assert.Equal("Call mum", result.Title);
        Assert.Equal(new DateTime(2026, 11, 16, 19, 0, 0), result.Deadline);
    }

    [Fact]
    public void IsoDateAndClockCombine()
    {
        var result = QuickAddParser.Parse("Christmas eve on 2026-12-24 at 6:30pm", MondayMorning);

        Assert.Equal("Christmas eve", result.Title);
        Assert.Equal(new DateTime(2026, 12, 24, 18, 30, 0), result.Deadline);
    }

    [Fact]
    public void EmptyInputIsNotATask()
    {
        var result = QuickAddParser.Parse("   ", MondayMorning);

        Assert.Equal(string.Empty, result.Title);
        Assert.False(result.Matched);
    }
}

/// <summary>
/// The palette catalogue: ten looks, three of them free forever, and a saved Pro palette that must
/// resolve rather than repaint a free install into something unreadable.
/// </summary>
public sealed class ThemeCatalogTests
{
    [Fact]
    public void EveryPaletteHasAUniqueId()
    {
        Assert.Equal(10, ThemeIds.All.Length);
        Assert.Equal(ThemeIds.All.Length, ThemeIds.All.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void FreePalettesAreASubsetOfTheCatalogue()
    {
        Assert.All(ThemeIds.Free, id => Assert.Contains(id, ThemeIds.All));
        Assert.DoesNotContain(ThemeIds.Midnight, ThemeIds.Free);
    }

    [Fact]
    public void SevenPalettesArePro()
    {
        Assert.Equal(7, ThemeIds.Pro.Length);
        foreach (var id in ThemeIds.Pro)
        {
            Assert.False(ThemeIds.IsEntitled(id, isPro: false), id);
            Assert.True(ThemeIds.IsEntitled(id, isPro: true), id);
        }
    }

    [Fact]
    public void ProPalettesResolveToPaperOnAFreeInstall()
    {
        foreach (var id in ThemeIds.Pro)
        {
            Assert.Equal(ThemeIds.Default, ThemeIds.Resolve(id, isPro: false));
            Assert.Equal(id, ThemeIds.Resolve(id, isPro: true));
        }
    }

    [Fact]
    public void UnknownIdsFallBackAndFreePalettesAlwaysWork()
    {
        Assert.Equal(ThemeIds.Default, ThemeIds.Resolve("chartreuse", isPro: true));
        foreach (var id in ThemeIds.Free)
        {
            Assert.Equal(id, ThemeIds.Resolve(id, isPro: false));
        }
    }
}
