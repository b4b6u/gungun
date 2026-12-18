using System.Linq;
using Gungun.Services;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// The focus-timer preset and custom duration rules: the presets offered, and which typed
/// values are accepted as a custom length.
/// </summary>
public sealed class FocusDurationsTests
{
    [Fact]
    public void ThePresetsAreTheAgreedLengths()
    {
        Assert.Equal(new[] { 15, 25, 45, 50 }, FocusDurations.Presets.ToArray());
        Assert.All(FocusDurations.Presets, minutes => Assert.InRange(minutes, FocusDurations.MinMinutes, FocusDurations.MaxMinutes));
    }

    [Theory]
    [InlineData("1", 1)]
    [InlineData("30", 30)]
    [InlineData(" 45 ", 45)]
    [InlineData("180", 180)]
    public void AWholeNumberBetweenOneAnd180IsAccepted(string text, int expected)
    {
        Assert.True(FocusDurations.TryParseCustom(text, out var minutes));
        Assert.Equal(expected, minutes);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("0")]
    [InlineData("181")]
    [InlineData("-5")]
    [InlineData("+5")]
    [InlineData("12.5")]
    [InlineData("abc")]
    [InlineData("99999999999999999999")]
    public void ValuesOutsideTheRangeOrNotWholeNumbersAreRejected(string text)
    {
        Assert.False(FocusDurations.TryParseCustom(text, out var minutes));
        Assert.Equal(0, minutes);
    }

    [Fact]
    public void ClampKeepsLengthsInsideTheRange()
    {
        Assert.Equal(1, FocusDurations.Clamp(-20));
        Assert.Equal(180, FocusDurations.Clamp(500));
        Assert.Equal(30, FocusDurations.Clamp(30));
    }
}
