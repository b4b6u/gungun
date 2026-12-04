using Gungun.Services.Displays;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// Picking the display under the cursor, and spotting a window that has taken the whole screen.
/// </summary>
public sealed class DisplayHandoffTests
{
    private static readonly IReadOnlyList<DisplayRect> Screens = new[]
    {
        new DisplayRect(0, 0, 1920, 1080, 1),
        new DisplayRect(1920, 0, 2560, 1440, 2),
        new DisplayRect(0, -1080, 1920, 1080, 3),
    };

    [Theory]
    [InlineData(100, 100, 1ul)]
    [InlineData(1919, 1079, 1ul)]
    [InlineData(1920, 0, 2ul)]
    [InlineData(4479, 1439, 2ul)]
    [InlineData(10, -20, 3ul)]
    public void ThePointDecidesTheDisplay(int x, int y, ulong expected)
    {
        Assert.Equal(expected, DisplayHandoff.DisplayAt(Screens, x, y)!.Value.Id);
    }

    [Fact]
    public void APointOffEveryScreenBelongsToNone()
    {
        // A gap between monitors must not steal the overlay from the screen it is on.
        Assert.Null(DisplayHandoff.DisplayAt(Screens, 6000, 6000));
        Assert.Null(DisplayHandoff.DisplayAt(Screens, 1920, -500));
    }

    [Fact]
    public void AWindowCoveringTheDisplayIsFullScreen()
    {
        var screen = Screens[0];

        Assert.True(DisplayHandoff.CoversWholeDisplay(new DisplayRect(0, 0, 1920, 1080, 0), screen));
        Assert.True(DisplayHandoff.CoversWholeDisplay(new DisplayRect(-1, -1, 1922, 1082, 0), screen));
    }

    [Fact]
    public void AWindowSmallerThanTheDisplayIsNotFullScreen()
    {
        var screen = Screens[0];

        Assert.False(DisplayHandoff.CoversWholeDisplay(new DisplayRect(0, 0, 1920, 1040, 0), screen));
        Assert.False(DisplayHandoff.CoversWholeDisplay(new DisplayRect(100, 100, 800, 600, 0), screen));
    }

    [Fact]
    public void AWindowOnAnotherDisplayIsNotCoveringThisOne()
    {
        Assert.False(DisplayHandoff.CoversWholeDisplay(new DisplayRect(1920, 0, 2560, 1440, 0), Screens[0]));
    }

    // ---- mixed DPI: the window is sized for the screen it is going to, not the one it left ----

    private static readonly WorkRect Primary100 = new(0, 0, 1920, 1080);

    private static readonly WorkRect Secondary150 = new(-2880, 0, 2880, 1620);

    [Fact]
    public void AtOneHundredPercentTheWindowIsItsDipSize()
    {
        var rect = DisplayHandoff.Anchor(Primary100, 1000, 420, 1.0);

        Assert.Equal(1000, rect.Width);
        Assert.Equal(420, rect.Height);
        Assert.Equal(460, rect.X);
        Assert.Equal(0, rect.Y);
    }

    [Fact]
    public void ArrivingOnA150PercentScreenGrowsTheWindowBeforeItMoves()
    {
        var rect = DisplayHandoff.Anchor(Secondary150, 1000, 420, 1.5);

        Assert.Equal(1500, rect.Width);
        Assert.Equal(630, rect.Height);
        Assert.Equal(-2880 + (2880 - 1500) / 2, rect.X);
        Assert.Equal(0, rect.Y);
    }

    [Fact]
    public void TheScreenBeingLeftBehindWouldLandAWindowOfTheWrongSizeAndPlace()
    {
        // What the bug did: centre and size with the scale of the display the window was still on.
        var stale = DisplayHandoff.Anchor(Secondary150, 1000, 420, 1.0);
        var correct = DisplayHandoff.Anchor(Secondary150, 1000, 420, 1.5);

        Assert.Equal(500, correct.Width - stale.Width);
        Assert.NotEqual(correct.X, stale.X);
    }

    [Theory]
    [InlineData(1000, 1.25, 1250)]
    [InlineData(1000, 1.5, 1500)]
    [InlineData(1000, 2.0, 2000)]
    [InlineData(1, 0.0, 1)]
    public void DipsBecomePhysicalPixelsAtTheGivenScale(double dips, double scale, int expected)
    {
        Assert.Equal(expected, DisplayHandoff.Physical(dips, scale));
    }

    [Fact]
    public void AWindowWiderThanTheScreenIsClampedToIt()
    {
        var rect = DisplayHandoff.Anchor(Primary100, 4000, 420, 1.0);

        Assert.Equal(1920, rect.Width);
        Assert.Equal(0, rect.X);
    }
}
