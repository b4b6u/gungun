using Gungun.Services.Hardware;
using Gungun.Settings;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// The edge-slide state machine. Everything here is about the rules that keep the gesture from
/// stealing the touchpad: where a gesture may start, when a second finger kills it, and how much
/// travel it takes to move the level by one percent.
/// </summary>
public sealed class TouchpadSlideTests
{
    private static TouchpadSlideGesture NewGesture(
        double zoneWidth = TouchpadSlideOptions.DefaultZoneWidth,
        SlideSensitivity sensitivity = SlideSensitivity.Medium,
        bool invert = false,
        bool swap = false) =>
        new(new TouchpadSlideOptions
        {
            ZoneWidth = zoneWidth,
            Sensitivity = sensitivity,
            Invert = invert,
            SwapSides = swap,
        });

    [Fact]
    public void LeftEdgeDrivesBrightness()
    {
        var gesture = NewGesture();

        Assert.Null(gesture.Feed(0.05, 0.5, 1));
        Assert.Equal(SlideSide.Left, gesture.Side);

        gesture.Feed(0.05, 0.46, 1);
        var update = gesture.Feed(0.05, 0.40, 1);

        Assert.NotNull(update);
        Assert.Equal(HardwareKind.Brightness, update!.Value.Kind);
        Assert.True(update.Value.PercentDelta > 0, "sliding up raises the level");
    }

    [Fact]
    public void RightEdgeDrivesVolume()
    {
        var gesture = NewGesture();

        gesture.Feed(0.95, 0.5, 1);
        gesture.Feed(0.95, 0.46, 1);

        Assert.Equal(SlideSide.Right, gesture.Side);
        Assert.Equal(HardwareKind.Volume, gesture.Feed(0.95, 0.40, 1)!.Value.Kind);
    }

    [Fact]
    public void AGestureThatStartsInTheMiddleNeverSlides()
    {
        var gesture = NewGesture();

        Assert.Null(gesture.Feed(0.5, 0.8, 1));
        Assert.Equal(SlideSide.None, gesture.Side);

        // Dragged into the right edge and up the pad: a cursor move, and it stays one.
        for (var step = 0; step < 20; step++)
        {
            Assert.Null(gesture.Feed(0.5 + (step * 0.025), 0.8 - (step * 0.03), 1));
        }

        Assert.Equal(SlideSide.None, gesture.Side);
        Assert.False(gesture.Engaged);
    }

    [Fact]
    public void ASecondFingerCancelsTheGestureForGood()
    {
        var gesture = NewGesture();

        gesture.Feed(0.95, 0.5, 1);
        gesture.Feed(0.95, 0.46, 1);
        Assert.True(gesture.Engaged);

        Assert.Null(gesture.Feed(0.95, 0.44, 2));
        Assert.Null(gesture.Feed(0.95, 0.20, 1));
        Assert.Null(gesture.Feed(0.95, 0.10, 1));
    }

    [Fact]
    public void ATapOnTheEdgeMovesNothing()
    {
        var gesture = NewGesture();

        Assert.Null(gesture.Feed(0.95, 0.5, 1));
        Assert.Null(gesture.Feed(0.95, 0.5, 1));
        Assert.Null(gesture.Feed(0.95, 0.5, 0));

        Assert.False(gesture.Engaged);
    }

    [Fact]
    public void TheDeadzoneTravelIsNotCounted()
    {
        var gesture = NewGesture();

        gesture.Feed(0.95, 0.5, 1);
        Assert.Null(gesture.Feed(0.95, 0.49, 1));
        Assert.Null(gesture.Feed(0.95, 0.485, 1));
        Assert.False(gesture.Engaged);

        // Crossing the deadzone engages the gesture but emits nothing: the travel that opened it
        // is deliberately dropped rather than converted into a step.
        Assert.Null(gesture.Feed(0.95, 0.47, 1));
        Assert.True(gesture.Engaged);
    }

    [Fact]
    public void SlowSlidesStillAddUp()
    {
        var gesture = NewGesture();
        gesture.Feed(0.95, 0.5, 1);
        gesture.Feed(0.95, 0.48, 1);

        var total = 0;
        for (var step = 1; step <= 20; step++)
        {
            total += gesture.Feed(0.95, 0.48 - (step * 0.005), 1)?.PercentDelta ?? 0;
        }

        // 10% of the pad at the medium rate is 9%, however finely it was reported.
        Assert.Equal(9, total);
    }

    [Fact]
    public void UpAndBackDownCancelsOut()
    {
        var gesture = NewGesture();
        gesture.Feed(0.95, 0.5, 1);
        gesture.Feed(0.95, 0.48, 1);

        var up = gesture.Feed(0.95, 0.38, 1)?.PercentDelta ?? 0;
        var down = gesture.Feed(0.95, 0.48, 1)?.PercentDelta ?? 0;

        Assert.True(up > 0);
        Assert.Equal(-up, down);
    }

    [Fact]
    public void InvertMakesSlidingDownIncrease()
    {
        var gesture = NewGesture(invert: true);
        gesture.Feed(0.95, 0.5, 1);
        gesture.Feed(0.95, 0.52, 1);

        Assert.True(gesture.Feed(0.95, 0.60, 1)!.Value.PercentDelta > 0);
    }

    [Fact]
    public void SwappingSidesPutsVolumeOnTheLeft()
    {
        var gesture = NewGesture(swap: true);
        gesture.Feed(0.03, 0.5, 1);
        gesture.Feed(0.03, 0.45, 1);

        Assert.Equal(HardwareKind.Volume, gesture.Feed(0.03, 0.35, 1)!.Value.Kind);
    }

    [Fact]
    public void HighSensitivityMovesFurtherThanLow()
    {
        static int Travel(SlideSensitivity sensitivity)
        {
            var gesture = NewGesture(sensitivity: sensitivity);
            gesture.Feed(0.95, 0.9, 1);
            gesture.Feed(0.95, 0.88, 1);
            return gesture.Feed(0.95, 0.78, 1)?.PercentDelta ?? 0;
        }

        var low = Travel(SlideSensitivity.Low);
        var medium = Travel(SlideSensitivity.Medium);
        var high = Travel(SlideSensitivity.High);

        Assert.True(low < medium, $"{low} < {medium}");
        Assert.True(medium < high, $"{medium} < {high}");
    }

    [Fact]
    public void OneReportCannotSlamTheLevel()
    {
        var gesture = NewGesture();
        gesture.Feed(0.95, 1.0, 1);
        gesture.Feed(0.95, 0.97, 1);
        Assert.True(gesture.Engaged);

        var update = gesture.Feed(0.95, 0.0, 1);

        Assert.NotNull(update);
        Assert.Equal(TouchpadSlideGesture.MaxStepPerReport, Math.Abs(update!.Value.PercentDelta));
    }

    [Fact]
    public void LiftingAndTouchingElsewhereRearms()
    {
        var gesture = NewGesture();

        gesture.Feed(0.95, 0.5, 1);
        Assert.Equal(SlideSide.Right, gesture.Side);

        gesture.Feed(0.95, 0.5, 0);
        Assert.Equal(SlideSide.None, gesture.Side);

        gesture.Feed(0.02, 0.5, 1);
        Assert.Equal(SlideSide.Left, gesture.Side);
    }

    [Theory]
    [InlineData(0.05, 0.03, true)]
    [InlineData(0.05, 0.08, false)]
    [InlineData(0.20, 0.15, true)]
    [InlineData(0.10, 0.80, false)]
    public void TheZoneWidthDecidesWhatCounts(double zone, double x, bool expected)
    {
        var gesture = NewGesture(zoneWidth: zone);
        gesture.Feed(x, 0.5, 1);

        Assert.Equal(expected, gesture.Side != SlideSide.None);
    }

    [Fact]
    public void ZoneWidthIsClampedToTheUsefulRange()
    {
        Assert.Equal(TouchpadSlideOptions.MinZoneWidth, TouchpadSlideOptions.ClampZone(0.001));
        Assert.Equal(TouchpadSlideOptions.MaxZoneWidth, TouchpadSlideOptions.ClampZone(0.9));
        Assert.Equal(TouchpadSlideOptions.DefaultZoneWidth, TouchpadSlideOptions.ClampZone(double.NaN));
        Assert.Equal(0.12, TouchpadSlideOptions.ClampZone(0.12));
    }

    [Fact]
    public void SensitivityRatingsAreOrdered()
    {
        Assert.True(TouchpadSlideGesture.PercentPerPadHeight(SlideSensitivity.Low) <
                    TouchpadSlideGesture.PercentPerPadHeight(SlideSensitivity.Medium));
        Assert.True(TouchpadSlideGesture.PercentPerPadHeight(SlideSensitivity.Medium) <
                    TouchpadSlideGesture.PercentPerPadHeight(SlideSensitivity.High));
    }

    [Fact]
    public void OptionsComeFromTheSavedSettings()
    {
        var settings = new WorkspaceSettings
        {
            TouchpadZoneWidth = 40,
            TouchpadSensitivity = 9,
            TouchpadInvert = true,
            TouchpadSwapSides = true,
        };

        settings.Normalize();
        var options = TouchpadSlideOptions.FromSettings(settings);

        Assert.Equal(TouchpadSlideOptions.MaxZoneWidth, options.ZoneWidth);
        Assert.Equal(SlideSensitivity.Medium, options.Sensitivity);
        Assert.True(options.Invert);
        Assert.True(options.SwapSides);
    }
}
