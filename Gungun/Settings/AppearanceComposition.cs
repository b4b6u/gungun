using System;
using System.Collections.Generic;

namespace Gungun.Settings;

/// <summary>
/// The colour maths behind the two surfaces the user can make see-through, kept free of WinUI types
/// so it can be tested: how opaque the shell tint and the card fills have to be before their own
/// lettering clears WCAG 2.1.
/// </summary>
/// <remarks>
/// A translucent surface sits on whatever the desktop happens to show, so the only honest way to
/// promise contrast is to measure the worst backdrop. For light lettering that is pure white; for
/// dark lettering it is pure black. Each function below therefore composites the surface over both
/// extremes and solves for the smallest alpha that keeps every text token readable.
/// </remarks>
/// <remarks>
/// Glass clarity itself has no floor: it is the person's slider, and stopping short of clear is the
/// app deciding how much contrast they are allowed. The card fill still has one, because a card is a
/// reading surface rather than a window. The accent darkening step is unchanged either way, so a
/// tinted shell keeps its lettering.
/// </remarks>
public static class AppearanceComposition
{
    /// <summary>WCAG 2.1 AA for normal text. Every label in this app is small, so this is the text floor.</summary>
    public const double TextContrast = 4.5;

    /// <summary>WCAG 2.1 AA for large text and for the graphical objects that carry meaning.</summary>
    public const double GraphicContrast = 3.0;

    /// <summary>
    /// The clearest the glass goes, as a percentage of see-through - which is also the top of the
    /// slider. Not 100: at 100 the tint is gone along with the notch's shape, so on a wallpaper of the
    /// same tone there is nothing to aim at and the wordmark sits on raw desktop. A tenth of the tint
    /// stays, and that tenth is what keeps the surface a surface.
    /// </summary>
    public const int MaxClarity = 90;

    /// <summary>
    /// Backdrops a translucent surface can land on. White and black bound every other colour for
    /// each polarity, and the greys catch tints whose composite is not monotonic in the middle.
    /// </summary>
    public static readonly IReadOnlyList<ThemeColor> Desktops = new[]
    {
        ThemeColor.Rgb(0xFFFFFF),
        ThemeColor.Rgb(0x000000),
        ThemeColor.Rgb(0x808080),
        ThemeColor.Rgb(0xF2F2F2),
        ThemeColor.Rgb(0x3C3C3C),
    };

    /// <summary>The shell as it is actually composited: the tint over a desktop.</summary>
    public static ThemeColor ShellSurface(ThemeColor paint, byte alpha, ThemeColor desktop) =>
        paint.WithAlpha(alpha).Over(desktop);

    /// <summary>
    /// How much of a clear card is frost rather than the desktop itself.
    /// </summary>
    /// <remarks>
    /// A card is a reading surface: its lettering is dark, so a fill that let a black window through
    /// unsoftened could never be clearer than about 99 % - which is what the slider used to be, a
    /// one-percent range that looked like it did nothing. Cards are frosted instead: the fill is laid
    /// over a milky veil that grows as the fill thins, so the desktop's colours come through and move
    /// with it while the surface stays light enough to carry its own ink. A solid card has no veil.
    /// </remarks>
    public const double CardVeil = 0.72;

    /// <summary>
    /// The frost's own colour: white under dark ink, black under light ink. A card is always read
    /// on the side of its lettering, so the veil is whichever of white and black keeps that ink
    /// furthest from the desktop behind it.
    /// </summary>
    public static ThemeColor CardVeilColor(ThemePalette palette) =>
        palette.Ink.Luminance > 0.5 ? ThemeColor.Black : ThemeColor.White;

    /// <summary>The veil painted under a card fill at <paramref name="fillAlpha"/>.</summary>
    /// <remarks>
    /// The square root is load-bearing. A veil that grew in step with the fill would let the card
    /// dip *darker* than solid on its way to clear - losing four percent of a light fill outruns
    /// gaining three percent of white - and the dimmest ink in the card (a moss action green on
    /// lilac) only clears AA by a hair even when solid. Growing the frost faster than the fill
    /// thins keeps the surface on one side: never darker than the solid card, never lighter than
    /// the desktop it lets through.
    /// </remarks>
    public static byte CardVeilAlpha(byte fillAlpha) =>
        (byte)Math.Clamp(Math.Round(CardVeil * 255 * Math.Sqrt(1 - (fillAlpha / 255.0))), 0, 255);

    /// <summary>
    /// The single colour a card brush is painted with: its fill and the frost under it folded into
    /// one alpha, so a card stays one brush and every window holding it repaints in place.
    /// </summary>
    public static ThemeColor CardPaint(ThemeColor fill, byte fillAlpha, ThemeColor veil)
    {
        var f = fillAlpha / 255.0;
        var v = CardVeilAlpha(fillAlpha) / 255.0;
        var alpha = 1 - ((1 - v) * (1 - f));

        // Nothing left to paint: no veil and no fill. The slider never asks for it - the clearest
        // card is the veil itself - but the maths has to return something rather than divide by zero.
        if (alpha <= 0)
        {
            return fill.WithAlpha(0);
        }

        var fillWeight = (1 - v) * f;

        static byte Channel(byte tint, byte frost, double fillWeight, double frostWeight, double alpha) =>
            (byte)Math.Clamp(Math.Round(((frostWeight * frost) + (fillWeight * tint)) / alpha), 0, 255);

        return new ThemeColor(
            Channel(fill.R, veil.R, fillWeight, v, alpha),
            Channel(fill.G, veil.G, fillWeight, v, alpha),
            Channel(fill.B, veil.B, fillWeight, v, alpha),
            (byte)Math.Clamp(Math.Round(alpha * 255), 0, 255));
    }

    /// <summary>A card as it is actually composited: the frosted fill over a desktop.</summary>
    public static ThemeColor CardSurface(ThemeColor fill, byte alpha, ThemeColor desktop, ThemeColor veil) =>
        CardPaint(fill, alpha, veil).Over(desktop);

    /// <summary>Card transparency (0-100, the slider) to the fill alpha every card brush is painted at.</summary>
    public static byte CardClearAlpha(int clarity)
    {
        var amount = Math.Clamp(clarity, 0, 100) / 100.0;
        return (byte)Math.Clamp(Math.Round(255 - (amount * 255)), 0, 255);
    }

    /// <summary>
    /// Worst ratio any of <paramref name="texts"/> reaches on the shell at this alpha, including
    /// the hover and press washes a chip paints under its own label.
    /// </summary>
    public static double ShellContrast(
        ThemeColor paint,
        byte alpha,
        IEnumerable<ThemeColor> texts,
        IReadOnlyList<ThemeColor>? washes = null)
    {
        var worst = double.MaxValue;
        foreach (var desktop in Desktops)
        {
            var surface = ShellSurface(paint, alpha, desktop);
            foreach (var text in texts)
            {
                worst = Math.Min(worst, text.Contrast(surface));
                if (washes is null)
                {
                    continue;
                }

                foreach (var wash in washes)
                {
                    worst = Math.Min(worst, text.Contrast(wash.Over(surface)));
                }
            }
        }

        return worst;
    }

    /// <summary>
    /// Clarity (0-100, the slider) to tint alpha: 0 is fully tinted, 100 is fully see-through.
    /// </summary>
    /// <remarks>
    /// No floor, deliberately. The slider belongs to the person moving it, and stopping short of clear
    /// is the app deciding how much contrast they are allowed. The accent is still darkened, so a
    /// tinted shell keeps its lettering; a clear shell is the desktop showing through, which is what
    /// asking for clear means. The top of the slider is deliberately not here: MaxClarity caps it
    /// below 100, so the ramp stops while a tenth of the tint is still on the glass.
    /// </remarks>
    public static byte ShellTintAlpha(int clarity)
    {
        var amount = Math.Clamp(clarity, 0, 100) / 100.0;
        return (byte)Math.Round(255 - (amount * 255));
    }

    /// <summary>
    /// The paint itself, pulled toward black until an opaque tint of it clears the floor.
    /// </summary>
    /// <remarks>
    /// Alpha can only make a surface more opaque, and past fully opaque there is nothing left to
    /// spend. A pale accent still leaves the shell's dimmest token short - a yellow pulled 16 % of the
    /// way to black is a dark yellow, not a dark surface - so the colour is darkened just enough to
    /// carry the lettering. The shipped accents need none of this, which is why the shell looks
    /// exactly as it did; a colour the user chooses is simply held to the same promise.
    /// </remarks>
    public static ThemeColor ShellPaintFloor(
        ThemeColor paint,
        ThemePalette palette,
        double floor = TextContrast,
        int steps = 40)
    {
        var working = paint;
        var texts = new[] { palette.ShellText, palette.ShellTextMuted, palette.ShellDisabled };
        var washes = new[] { palette.ShellHover, palette.ShellPressed };

        for (var step = 0; step < steps; step++)
        {
            if (ShellContrast(working, 0xFF, texts, washes) >= floor)
            {
                return working;
            }

            working = working.Darken(0.9);
        }

        return working;
    }
}
