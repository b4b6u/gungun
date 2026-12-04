namespace Gungun.Services.Layout;

/// <summary>
/// The shape of the shell: a top-anchored notch whose upper corners flare out into the bezel with a
/// concave fillet, and whose lower corners are round.
/// </summary>
/// <remarks>
/// The window is wider than the shell body by one ear on each side. Everything outside the silhouette
/// is left unpainted - the window is transparent there - so the flares read as the surface melting
/// into the top edge of the screen rather than as a rounded rectangle floating below it.
///
/// Each ear is its corner square minus a quarter disc centred on the outer bottom corner: the surface
/// is flush along the bezel and along the body edge, and it thins out through a concave bite
/// underneath, so the flare looks grown out of the top of the screen instead of cut off below it. The
/// same maths answers the hit-test question in <see cref="IsTransparentAt"/>, so clicks landing in the
/// bites pass to whatever is behind the window.
///
/// Sizes are DIPs. <see cref="Outline"/> is the one description of the shape: everything the window
/// paints with it - the tint, the sheen, the lit rim and the header wash - is cut from it, so the
/// surface and its edge cannot drift apart.
/// </remarks>
internal static class NotchSilhouette
{
    /// <summary>How far the surface flares out past the body on each side, and how deep the flare runs.</summary>
    internal const double EarSize = 20;

    /// <summary>Corner radius of the bottom edge, as drawn by the shell tints.</summary>
    internal const double BodyCornerRadius = 28;

    /// <summary>
    /// How far above the window the ear fills start. The window clips it away, but it stops the very
    /// top row landing on the path's own boundary, which would blend the fill with the desktop behind
    /// and leave a pale seam along the whole bezel edge.
    /// </summary>
    internal const double TopLip = -1;

    /// <summary>The window is the body plus an ear on each side.</summary>
    internal static double WindowWidth(double bodyWidth) => Math.Max(1, bodyWidth) + (2 * EarSize);

    /// <summary>The body's width inside a window of this width.</summary>
    internal static double BodyWidth(double windowWidth) => Math.Max(1, windowWidth - (2 * EarSize));

    /// <summary>
    /// True where the window carries no surface at all: the bites inside the two flares, and the bare
    /// margins below them. <paramref name="x"/> and <paramref name="y"/> are window-local DIPs.
    /// </summary>
    internal static bool IsTransparentAt(double x, double y, double windowWidth, double earSize = EarSize)
    {
        if (earSize <= 0 || windowWidth <= 0)
        {
            return false;
        }

        var bodyRight = windowWidth - earSize;

        if (x >= earSize && x < bodyRight)
        {
            // The body itself: nothing transparent in here.
            return false;
        }

        if (y >= earSize)
        {
            // Below the flare there is no surface, only the window's transparent margin.
            return true;
        }

        // Inside an ear square the surface is full along the top edge and along the body edge, and the
        // bite is the quarter disc under the outer edge: that is what makes the flare thin out as it
        // reaches the bezel instead of ending in a wing.
        var biteX = x < earSize ? 0 : windowWidth;
        var dx = x - biteX;
        var dy = y - earSize;

        return (dx * dx) + (dy * dy) < earSize * earSize;
    }

    /// <summary>
    /// The same question, asked in screen pixels: whether the point Windows is hit-testing lands in
    /// a part of the window that carries no surface.
    /// </summary>
    /// <remarks>
    /// Everything is converted to window-local DIPs first, and a point that is not inside the window
    /// at all is answered "not transparent" - it is not ours to judge, and <c>DefSubclassProc</c>
    /// knows better than this maths does. That guard is what the display to the left of the primary
    /// needed: with the window anchored at a negative x, a rounding step in the conversion was enough
    /// to fold a screen point into the left ear's bite, and the shell answered "transparent" for
    /// clicks that were squarely on the pill - they fell through to whatever was underneath.
    /// </remarks>
    internal static bool IsTransparentAtScreenPoint(
        int screenX,
        int screenY,
        int left,
        int top,
        int widthPixels,
        int heightPixels,
        double scale,
        double earSize = EarSize)
    {
        if (scale <= 0 || widthPixels <= 0 || heightPixels <= 0)
        {
            return false;
        }

        var x = (screenX - left) / scale;
        var y = (screenY - top) / scale;
        var widthDips = widthPixels / scale;
        var heightDips = heightPixels / scale;

        // Half a DIP of slack, no more: the window's own edge is not a bite, and anything outside
        // the window is a question for the default procedure, not for this one.
        const double Slack = 0.5;
        if (x < -Slack || y < -Slack || x > widthDips + Slack || y > heightDips + Slack)
        {
            return false;
        }

        return IsTransparentAt(Math.Clamp(x, 0, widthDips), Math.Clamp(y, 0, heightDips), widthDips, earSize);
    }

    /// <summary>
    /// One edge of the silhouette, ending at <paramref name="x"/>,<paramref name="y"/>. A positive
    /// radius makes it an arc of that radius, turning clockwise on screen; zero makes it a line.
    /// </summary>
    internal readonly record struct OutlineStep(double X, double Y, double Radius, bool Clockwise)
    {
        internal bool IsArc => Radius > 0;
    }

    /// <summary>
    /// The silhouette cut off horizontally at <paramref name="bandHeight"/>: the shape of a wash that
    /// covers only the header, flares included. A plain rectangle cannot follow the top corners, and
    /// the header scrim is the one layer that has to stop part-way down the surface.
    /// </summary>
    internal static IReadOnlyList<OutlineStep> Band(double windowWidth, double windowHeight, double bandHeight, double inset = 0)
    {
        var width = Math.Max((2 * EarSize) + 1, windowWidth);
        var height = Math.Max(1, windowHeight);
        var d = Math.Max(0, inset);
        var band = Math.Clamp(bandHeight, EarSize + d, height);

        var (bite, shoulder, left) = EarGeometry(d);

        return new List<OutlineStep>(8)
        {
            new(shoulder, d, 0, false),
            new(width - shoulder, d, 0, false),
            new(width - left, EarSize, bite, false),
            new(width - left, band, 0, false),
            new(left, band, 0, false),
            new(left, EarSize, 0, false),
            new(shoulder, d, bite, false),
        };
    }

    /// <summary>
    /// The whole shell as one closed outline: flat along the bezel, the concave flare under each ear,
    /// the body's sides and its rounded bottom. One outline means the fill, the lit rim and the sheen
    /// can never disagree about where the surface is - which is what left a hairline between the ear
    /// fills and the body tint, and left the top corners without the rim the rest of the edge had.
    /// The first entry is the start point; the rest are edges that end at their own point.
    /// </summary>
    /// <param name="windowWidth">The window's width, flares included.</param>
    /// <param name="windowHeight">The window's height.</param>
    /// <param name="cornerRadius">The bottom corner radius the surface is drawn with.</param>
    /// <param name="inset">How far inside the outline to sit, in DIP. Zero is the surface itself;
    /// one puts a stroke on the inside edge of it.</param>
    internal static IReadOnlyList<OutlineStep> Outline(double windowWidth, double windowHeight, double cornerRadius, double inset = 0)
    {
        var width = Math.Max((2 * EarSize) + 1, windowWidth);
        var height = Math.Max(1, windowHeight);
        var radius = Math.Clamp(cornerRadius, 0, height / 2);
        var d = Math.Max(0, inset);

        var right = width - EarSize;
        var bottom = height - d;
        var inner = Math.Max(0, radius - d);
        var (bite, shoulder, left) = EarGeometry(d);

        if (d <= 0)
        {
            // The lip stops the top row landing on the path's own boundary; the window clips it.
            return new List<OutlineStep>(10)
            {
                new(0, TopLip, 0, false),
                new(width, TopLip, 0, false),
                new(width, 0, 0, false),
                new(right, EarSize, EarSize, false),
                new(right, height - radius, 0, false),
                new(right - radius, height, radius, true),
                new(EarSize + radius, height, 0, false),
                new(EarSize, height - radius, radius, true),
                new(EarSize, EarSize, 0, false),
                new(0, 0, EarSize, false),
            };
        }

        return new List<OutlineStep>(10)
        {
            new(shoulder, d, 0, false),
            new(width - shoulder, d, 0, false),
            new(width - left, EarSize, bite, false),
            new(width - left, bottom - inner, 0, false),
            new(width - left - inner, bottom, inner, true),
            new(left + inner, bottom, 0, false),
            new(left, bottom - inner, inner, true),
            new(left, EarSize, 0, false),
            new(shoulder, d, bite, false),
        };
    }

    /// <summary>
    /// An inset boundary sits further from the bite's centre, not closer, so the concave radius grows
    /// as the top edge drops; the two meet where the arc crosses the top line.
    /// </summary>
    private static (double Bite, double Shoulder, double Left) EarGeometry(double inset)
    {
        var bite = EarSize + inset;
        var shoulder = Math.Sqrt(Math.Max(0, (bite * bite) - ((EarSize - inset) * (EarSize - inset))));
        return (bite, shoulder, inset + EarSize);
    }
}
