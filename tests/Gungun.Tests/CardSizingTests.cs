using Gungun.Services.Layout;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// The snap and the limits. Every height a card can end a drag at has to be a multiple of 16, so two
/// cards dragged by the same distance stay level - that is the property worth pinning down.
/// </summary>
public sealed class CardSizingTests
{
    [Theory]
    [InlineData(295, 288)]
    [InlineData(288, 288)]
    [InlineData(300, 304)]
    [InlineData(311, 304)]
    public void HeightsLandOnTheSixteenStepGrid(double raw, double expected)
    {
        Assert.Equal(expected, CardSizing.Snap(raw));
        Assert.Equal(0, CardSizing.ClampHeight(raw) % CardSizing.Step);
    }

    [Fact]
    public void TheLimitsHoldAtTheExtremes()
    {
        Assert.Equal(CardSizing.MinHeight, CardSizing.ClampHeight(-400));
        Assert.Equal(CardSizing.MaxHeight, CardSizing.ClampHeight(4000));
    }

    [Fact]
    public void ADragAddsItsDeltaToWhereTheCardStarted()
    {
        Assert.Equal(400, CardSizing.During(300, 100));
        Assert.Equal(304, CardSizing.During(300, 3));
        Assert.Equal(CardSizing.MinHeight, CardSizing.During(300, -600));
    }

    [Fact]
    public void TheShellOnlyGrowsForCardsTallerThanTheLane()
    {
        // Shorter than the lane: the lane already fits it.
        Assert.Equal(0, CardSizing.Extra(200, 300));

        // Taller: the shell needs the difference, on the grid.
        Assert.Equal(96, CardSizing.Extra(400, 304));
    }

    [Fact]
    public void TheTallestCardDecidesHowMuchTheShellGrows()
    {
        Assert.Equal(96, CardSizing.ExtraFor(new[] { 200d, 400d, 320d }, 304));
        Assert.Equal(0, CardSizing.ExtraFor(Array.Empty<double>(), 304));
    }

    [Fact]
    public void StoredSizesAreTreatedAsUntrusted()
    {
        Assert.Null(CardSizing.Restore(0));
        Assert.Null(CardSizing.Restore(-64));
        Assert.Null(CardSizing.Restore(double.NaN));
        Assert.Equal(CardSizing.MaxHeight, CardSizing.Restore(9999));
        Assert.Equal(320, CardSizing.Restore(320));
    }

    [Theory]
    [InlineData(240, 16, 256)]
    [InlineData(240, -16, 224)]
    [InlineData(240, 4, 240)]
    public void AWidthDragSnapsToTheSameGrid(double start, double delta, double expected)
    {
        Assert.Equal(expected, CardSizing.DuringWidth(start, delta));
    }

    [Theory]
    [InlineData(40, CardSizing.MinWidth)]
    [InlineData(900, CardSizing.MaxWidth)]
    public void AWidthDragStopsAtItsLimits(double requested, double expected)
    {
        Assert.Equal(expected, CardSizing.ClampWidth(requested));
    }

    [Fact]
    public void AStoredWidthIsRestoredWithinTheSameLimits()
    {
        Assert.Equal(272, CardSizing.RestoreWidth(270));
        Assert.Equal(CardSizing.DefaultWidth, CardSizing.RestoreWidth(double.NaN));
        Assert.Equal(CardSizing.MaxWidth, CardSizing.RestoreWidth(5000));
    }

    [Fact]
    public void TheLaneAlwaysAddsUpToItsOwnWidth()
    {
        var weights = new double[] { 232, 232, 232, 232 };

        Assert.Equal(CardSizing.LaneWidth, CardSizing.FitTo(weights, CardSizing.LaneWidth).Sum(), 6);
    }

    [Fact]
    public void FittingKeepsTheProportions()
    {
        var fitted = CardSizing.FitTo(new double[] { 192, 288 }, 960);

        Assert.Equal(384, fitted[0], 6);
        Assert.Equal(576, fitted[1], 6);
    }

    [Fact]
    public void FittingOneCardLeavesTheRestTheRemainder()
    {
        // The dragged card keeps what the pointer gave it; the other three share the rest, so the
        // grip travels exactly as far as the pointer.
        const double dragged = 320;
        var rest = CardSizing.FitTo(new double[] { 232, 232, 232 }, CardSizing.LaneWidth - dragged);

        Assert.Equal(CardSizing.LaneWidth, dragged + rest.Sum(), 6);
        Assert.All(rest, weight => Assert.True(weight > 0));
        Assert.All(rest, weight => Assert.True(Math.Abs(weight - rest[0]) < 1e-9));
    }

    [Fact]
    public void ThereIsNothingToFitWhenEveryWeightIsZero()
    {
        var weights = new double[] { 0, 0 };

        Assert.Equal(weights, CardSizing.FitTo(weights, CardSizing.LaneWidth));
    }

    [Fact]
    public void ResizingOneCardShrinksTheNeighbours()
    {
        var before = new double[] { 239, 239, 239, 239 };
        var after = CardSizing.FitTo(before[1..], CardSizing.LaneWidth - 303);

        Assert.True(after[0] < before[0]);
        Assert.Equal(CardSizing.LaneWidth, 303 + after.Sum(), 6);
    }
}
