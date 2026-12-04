namespace Gungun.Services.Layout;

/// <summary>
/// The arithmetic behind a card resize, kept apart from the pointer plumbing so the snap, the limits
/// and the "how much taller did the shell need to become" answer can be tested without a window.
/// </summary>
internal static class CardSizing
{
    /// <summary>Everything lands on this grid, so two cards dragged by the same amount line up.</summary>
    internal const double Step = 16;

    internal const double MinHeight = 160;

    internal const double MaxHeight = 560;

    /// <summary>The height a lane card has when it has never been dragged.</summary>
    internal const double DefaultHeight = 300;

    internal const double MinWidth = 192;

    internal const double MaxWidth = 360;

    /// <summary>
    /// The space the lane has for card bodies in the default shell: 1000 DIP of window, less the
    /// surface's padding and the three gaps. Weights are kept adding up to this, which is what makes
    /// a card grow by exactly the pixels the grip was dragged.
    /// </summary>
    internal const double LaneWidth = 956;

    internal const double DefaultWidth = 232;

    /// <summary>
    /// Scales weights so they add up to <paramref name="target"/> while keeping their proportions.
    /// The lane uses it to give the dragged card its new width and hand the remainder to the rest.
    /// </summary>
    internal static IReadOnlyList<double> FitTo(IReadOnlyList<double> weights, double target)
    {
        var total = 0d;
        foreach (var weight in weights)
        {
            total += weight;
        }

        if (total <= 0 || target <= 0)
        {
            return weights;
        }

        var scale = target / total;
        var fitted = new double[weights.Count];
        for (var index = 0; index < weights.Count; index++)
        {
            fitted[index] = weights[index] * scale;
        }

        return fitted;
    }

    internal static double Snap(double value) =>
        Math.Round(value / Step, MidpointRounding.AwayFromZero) * Step;

    /// <summary>Snaps first, then clamps, so a card cannot land off-grid at the extremes.</summary>
    internal static double ClampHeight(double value) =>
        Math.Clamp(Snap(value), MinHeight, MaxHeight);

    /// <summary>Where a drag should put the card, given where it started and how far the pointer moved.</summary>
    internal static double During(double startHeight, double deltaY) =>
        ClampHeight(startHeight + deltaY);

    internal static double ClampWidth(double value) =>
        Math.Clamp(Snap(value), MinWidth, MaxWidth);

    internal static double DuringWidth(double startWidth, double deltaX) =>
        ClampWidth(startWidth + deltaX);

    /// <summary>The resting width when a card has never been dragged sideways.</summary>
    internal static double RestoreWidth(double stored) =>
        double.IsFinite(stored) && stored > 0 ? ClampWidth(stored) : DefaultWidth;

    /// <summary>
    /// How much taller the shell has to be for a card of this height. A card shorter than the lane
    /// asks for nothing: the lane is already that tall and the card simply centres in it.
    /// </summary>
    internal static double Extra(double height, double baseline) =>
        Math.Max(0, ClampHeight(height) - Math.Max(baseline, MinHeight));

    /// <summary>The tallest card's demand, which is what the shell has to satisfy.</summary>
    internal static double ExtraFor(IEnumerable<double> heights, double baseline)
    {
        var tallest = 0d;
        foreach (var height in heights)
        {
            tallest = Math.Max(tallest, Extra(height, baseline));
        }

        return tallest;
    }

    /// <summary>A size read back from disk is untrusted: anything silly becomes "never resized".</summary>
    internal static double? Restore(double stored) =>
        stored <= 0 || double.IsNaN(stored) ? null : ClampHeight(stored);
}
