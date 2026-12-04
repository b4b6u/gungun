using Gungun.Services.Tasks;
using Xunit;

namespace Gungun.Tests;

public sealed class FocusBlocksTests
{
    [Theory]
    [InlineData(25, 1)]
    [InlineData(50, 2)]
    [InlineData(75, 3)]
    public void WholeBlocksAreExact(int minutes, int expected)
    {
        Assert.Equal(expected, FocusBlocks.Target(minutes));
    }

    [Theory]
    [InlineData(10, 1)]
    [InlineData(24, 1)]
    [InlineData(26, 2)]
    [InlineData(61, 3)]
    public void AnEstimateUnderOrOverABlockStillTakesWholeBlocks(int minutes, int expected)
    {
        Assert.Equal(expected, FocusBlocks.Target(minutes));
    }

    [Fact]
    public void NoEstimateMeansNoBlocks()
    {
        Assert.Equal(0, FocusBlocks.Target(null));
        Assert.Equal(0, FocusBlocks.Target(0));
        Assert.Equal(0, FocusBlocks.Target(-30));
    }

    [Theory]
    [InlineData(0, 2, 0)]
    [InlineData(20, 2, 0)]
    [InlineData(25, 2, 1)]
    [InlineData(50, 2, 2)]
    public void ProgressCountsFinishedBlocks(int doneMinutes, int target, int expected)
    {
        Assert.Equal(expected, FocusBlocks.Done(doneMinutes, target));
    }

    [Fact]
    public void ProgressStopsAtTheTarget()
    {
        Assert.Equal(2, FocusBlocks.Done(200, 2));
        Assert.Equal(1, FocusBlocks.Done(90, 1));
    }

    [Fact]
    public void ProgressWithoutATargetIsNothing()
    {
        Assert.Equal(0, FocusBlocks.Done(120, 0));
    }

    [Fact]
    public void TheFractionOnlyAppearsOnceWorkIsLogged()
    {
        Assert.False(FocusBlocks.HasProgress(0));
        Assert.True(FocusBlocks.HasProgress(1));
    }
}
