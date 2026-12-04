using Gungun.Settings;

namespace Gungun.Services.Hardware;

/// <summary>Which system level an edge slide is moving.</summary>
internal enum HardwareKind
{
    Volume,
    Brightness,
}

/// <summary>
/// The one message the shell listens for while a slide is in flight. Values are 0..1, the same
/// scale the volume endpoint and the brightness interface use, so nothing downstream has to know
/// whether it came from audio or a display.
/// </summary>
internal sealed record HardwareLevelChangedMessage(HardwareKind Kind, double Value);

/// <summary>
/// Which edge a gesture belongs to, resolved once at touch-down.
/// </summary>
internal enum SlideSide
{
    /// <summary>Not an edge contact; the gesture is ignored for its whole life.</summary>
    None,

    Left,
    Right,
}

/// <summary>How far a full traverse of the pad moves the level.</summary>
internal enum SlideSensitivity
{
    Low,
    Medium,
    High,
}

/// <summary>What a gesture is allowed to do, resolved from the settings once per touch-down.</summary>
internal sealed class TouchpadSlideOptions
{
    /// <summary>Zone width bounds, as a fraction of the pad's width.</summary>
    internal const double MinZoneWidth = 0.05;

    internal const double MaxZoneWidth = 0.20;

    internal const double DefaultZoneWidth = 0.10;

    internal double ZoneWidth { get; init; } = DefaultZoneWidth;

    internal SlideSensitivity Sensitivity { get; init; } = SlideSensitivity.Medium;

    /// <summary>In the shipping direction a slide up raises the level.</summary>
    internal bool Invert { get; init; }

    /// <summary>Left edge becomes volume and the right edge brightness.</summary>
    internal bool SwapSides { get; init; }

    /// <summary>Reads the saved preferences, keeping anything hand-edited inside the safe range.</summary>
    internal static TouchpadSlideOptions FromSettings(WorkspaceSettings settings) => new()
    {
        ZoneWidth = ClampZone(settings.TouchpadZoneWidth),
        Sensitivity = settings.TouchpadSensitivity switch
        {
            1 => SlideSensitivity.Low,
            3 => SlideSensitivity.High,
            _ => SlideSensitivity.Medium,
        },
        Invert = settings.TouchpadInvert,
        SwapSides = settings.TouchpadSwapSides,
    };

    internal static double ClampZone(double width) =>
        double.IsFinite(width) ? Math.Clamp(width, MinZoneWidth, MaxZoneWidth) : DefaultZoneWidth;
}

/// <summary>One adjustment worth applying: which level, and by how many whole percent.</summary>
internal readonly record struct SlideUpdate(HardwareKind Kind, int PercentDelta);

/// <summary>
/// The edge-slide state machine, with no Windows in it: a report of finger positions goes in, an
/// adjustment or nothing comes out.
/// </summary>
/// <remarks>
/// The rules that keep this from fighting the rest of the touchpad all live here:
/// <list type="bullet">
/// <item>A gesture is classified once, at touch-down. Starting in the middle and drifting onto the
/// edge is a cursor move, not a slide, so <see cref="Feed"/> latches <see cref="SlideSide.None"/>
/// and never re-reads the position.</item>
/// <item>A second contact at any point kills the gesture for good, so two-finger scrolling and
/// pinching are never half-captured.</item>
/// <item>Nothing moves until the finger has travelled past the deadzone, and that travel is not
/// counted, so a tap on the edge cannot nudge the level.</item>
/// <item>Fractional percentages are carried, so slow slides still add up instead of rounding to
/// nothing.</item>
/// </list>
/// </remarks>
internal sealed class TouchpadSlideGesture
{
    /// <summary>Vertical travel, as a fraction of the pad, that must happen before anything moves.</summary>
    internal const double Deadzone = 0.02;

    /// <summary>Ceiling on one report's step, so a glitched report cannot slam the volume.</summary>
    internal const int MaxStepPerReport = 12;

    private readonly TouchpadSlideOptions _options;

    private bool _started;
    private bool _engaged;
    private bool _cancelled;
    private SlideSide _side = SlideSide.None;
    private HardwareKind _kind;
    private double _startY;
    private double _lastY;
    private double _carry;

    internal TouchpadSlideGesture(TouchpadSlideOptions options) => _options = options;

    /// <summary>The edge this gesture was classified into, or <see cref="SlideSide.None"/>.</summary>
    internal SlideSide Side => _side;

    /// <summary>True once the deadzone has been crossed and the gesture is moving the level.</summary>
    internal bool Engaged => _engaged;

    /// <summary>True once a second contact retired the gesture, which only a new touch can undo.</summary>
    internal bool Cancelled => _cancelled;

    /// <summary>How far a full traverse of the pad moves the level, in percent.</summary>
    internal static double PercentPerPadHeight(SlideSensitivity sensitivity) => sensitivity switch
    {
        SlideSensitivity.Low => 45,
        SlideSensitivity.High => 180,
        _ => 90,
    };

    /// <summary>
    /// Feeds one report: the primary contact's normalized position and how many contacts the pad
    /// reports. Returns an adjustment only when a whole percent has accumulated.
    /// </summary>
    internal SlideUpdate? Feed(double x, double y, int contacts)
    {
        if (contacts <= 0)
        {
            Reset();
            return null;
        }

        // A second finger means this is a scroll, a pinch or a system gesture: retire for good.
        if (contacts > 1)
        {
            _cancelled = true;
            return null;
        }

        if (_cancelled)
        {
            return null;
        }

        if (!_started)
        {
            _started = true;
            _startY = y;
            _lastY = y;
            _side = ResolveSide(x);
            _kind = KindOf(_side);
            return null;
        }

        if (_side == SlideSide.None)
        {
            return null;
        }

        if (!_engaged)
        {
            if (Math.Abs(y - _startY) < Deadzone)
            {
                return null;
            }

            // Engaged from here: the travel that opened the deadzone is deliberately dropped.
            _engaged = true;
            _lastY = y;
            return null;
        }

        var dy = y - _lastY;
        _lastY = y;
        if (dy == 0)
        {
            return null;
        }

        // Pads report Y growing down the pad, so sliding up is a negative dy and raises the level.
        // The carry is rounded every report: ninety reports of 0.45% have to add up to 40.5%, not
        // 40.499999999999993, which truncation would quietly drop a point from.
        var direction = _options.Invert ? 1 : -1;
        _carry = Math.Round(_carry + (dy * PercentPerPadHeight(_options.Sensitivity) * direction), 4);

        var step = (int)_carry;
        if (step == 0)
        {
            return null;
        }

        step = Math.Clamp(step, -MaxStepPerReport, MaxStepPerReport);
        _carry -= step;
        return new SlideUpdate(_kind, step);
    }

    /// <summary>Forgets the gesture. Called when the pad reports no contacts.</summary>
    internal void Reset()
    {
        _started = false;
        _engaged = false;
        _cancelled = false;
        _side = SlideSide.None;
        _startY = 0;
        _lastY = 0;
        _carry = 0;
    }

    private SlideSide ResolveSide(double x)
    {
        var zone = _options.ZoneWidth;

        if (x <= zone)
        {
            return SlideSide.Left;
        }

        return x >= 1 - zone ? SlideSide.Right : SlideSide.None;
    }

    private HardwareKind KindOf(SlideSide side) => side switch
    {
        SlideSide.Left => _options.SwapSides ? HardwareKind.Volume : HardwareKind.Brightness,
        SlideSide.Right => _options.SwapSides ? HardwareKind.Brightness : HardwareKind.Volume,
        _ => HardwareKind.Volume,
    };
}
