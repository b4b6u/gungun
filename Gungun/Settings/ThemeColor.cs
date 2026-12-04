using System;
using System.Collections.Generic;

namespace Gungun.Settings;

/// <summary>
/// An sRGB colour with alpha. Deliberately free of WinUI types so the palette maths can be unit
/// tested: every text colour in the app is derived from the surfaces it lands on, and the tests
/// assert the resulting contrast ratios.
/// </summary>
/// <remarks>
/// Contrast follows WCAG 2.1: a ratio of 1 is invisible, 4.5 is the body-text minimum, 7 is AAA.
/// Blending is done in sRGB space because that is what the compositor does, so a predicted ratio
/// matches what the screen actually shows.
/// </remarks>
public readonly record struct ThemeColor(byte R, byte G, byte B, byte A)
{
    public static readonly ThemeColor White = new(0xFF, 0xFF, 0xFF, 0xFF);
    public static readonly ThemeColor Black = new(0x00, 0x00, 0x00, 0xFF);

    /// <summary>A fully opaque colour from 0xRRGGBB.</summary>
    public static ThemeColor Rgb(uint rgb) =>
        new((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 0xFF);

    /// <summary>From 0xAARRGGBB.</summary>
    public static ThemeColor Argb(uint argb) =>
        new((byte)(argb >> 16), (byte)(argb >> 8), (byte)argb, (byte)(argb >> 24));

    public bool IsOpaque => A == 0xFF;

    public ThemeColor WithAlpha(byte alpha) => this with { A = alpha };

    /// <summary>Sets alpha from 0 (transparent) to 1 (opaque), the way XAML's #AARRGGBB reads.</summary>
    public ThemeColor WithAlpha(double alpha) =>
        WithAlpha((byte)Math.Clamp(Math.Round(alpha * 255), 0, 255));

    public ThemeColor Opaque() => WithAlpha(0xFF);

    /// <summary>WCAG relative luminance; alpha is ignored, use <see cref="Over"/> for blends.</summary>
    public double Luminance
    {
        get
        {
            static double Channel(byte value)
            {
                var c = value / 255.0;
                return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
            }

            return (0.2126 * Channel(R)) + (0.7152 * Channel(G)) + (0.0722 * Channel(B));
        }
    }

    /// <summary>Contrast between two opaque colours, 1 (none) to 21 (black on white).</summary>
    public double Contrast(ThemeColor other)
    {
        var a = Luminance;
        var b = other.Luminance;
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    /// <summary>This colour painted over <paramref name="background"/>, then measured against it.</summary>
    public double ContrastOver(ThemeColor background) => Over(background).Contrast(background);

    /// <summary>This colour painted over an opaque background; the result is opaque.</summary>
    public ThemeColor Over(ThemeColor background)
    {
        if (IsOpaque)
        {
            return this;
        }

        var a = A / 255.0;
        return new ThemeColor(
            Blend(R, background.R, a),
            Blend(G, background.G, a),
            Blend(B, background.B, a),
            0xFF);

        static byte Blend(byte top, byte under, double alpha) =>
            (byte)Math.Clamp(Math.Round((top * alpha) + (under * (1 - alpha))), 0, 255);
    }

    /// <summary>Moves <paramref name="amount"/> of the way towards <paramref name="other"/>.</summary>
    public ThemeColor Lerp(ThemeColor other, double amount)
    {
        var t = Math.Clamp(amount, 0, 1);
        return new ThemeColor(
            Mix(R, other.R, t),
            Mix(G, other.G, t),
            Mix(B, other.B, t),
            Mix(A, other.A, t));

        static byte Mix(byte from, byte to, double by) =>
            (byte)Math.Clamp(Math.Round(from + ((to - from) * by)), 0, 255);
    }

    public ThemeColor Lighten(double amount) => Lerp(White, amount);

    public ThemeColor Darken(double amount) => Lerp(Black, amount);

    /// <summary>#AARRGGBB, the format the theme dictionary is written in.</summary>
    public string ToHex() => $"#{A:X2}{R:X2}{G:X2}{B:X2}";

    public override string ToString() => ToHex();

    public static ThemeColor Average(IReadOnlyList<ThemeColor> colors)
    {
        if (colors.Count == 0)
        {
            return White;
        }

        long r = 0, g = 0, b = 0;
        foreach (var color in colors)
        {
            r += color.R;
            g += color.G;
            b += color.B;
        }

        return new ThemeColor(
            (byte)(r / colors.Count),
            (byte)(g / colors.Count),
            (byte)(b / colors.Count),
            0xFF);
    }

    /// <summary>The lowest contrast this colour reaches on any of the surfaces it is drawn on.</summary>
    public static double WorstContrast(ThemeColor foreground, IReadOnlyList<ThemeColor> surfaces)
    {
        var ink = foreground.Opaque();
        var worst = double.MaxValue;
        foreach (var surface in surfaces)
        {
            worst = Math.Min(worst, ink.Contrast(surface.Opaque()));
        }

        return surfaces.Count == 0 ? 21 : worst;
    }

    /// <summary>
    /// Pushes a colour away from its backgrounds - darker on light surfaces, lighter on dark ones -
    /// until it clears <paramref name="target"/> on every one of them. Hue is kept for as long as it
    /// can be: the search moves towards black/white, not towards an arbitrary grey.
    /// </summary>
    public static ThemeColor EnsureContrast(
        ThemeColor foreground, IReadOnlyList<ThemeColor> surfaces, double target)
    {
        var ink = foreground.Opaque();
        if (surfaces.Count == 0 || WorstContrast(ink, surfaces) >= target)
        {
            return ink;
        }

        var backgroundsAreLight = AverageOf(surfaces).Luminance > 0.4;
        var pole = backgroundsAreLight ? Black : White;

        // The contrast is monotonic in the mix, so bisect for the smallest move that is enough.
        var low = 0.0;
        var high = 1.0;
        for (var i = 0; i < 20; i++)
        {
            var mid = (low + high) / 2;
            if (WorstContrast(ink.Lerp(pole, mid), surfaces) >= target)
            {
                high = mid;
            }
            else
            {
                low = mid;
            }
        }

        return ink.Lerp(pole, high);
    }

    /// <summary>
    /// The most de-emphasised version of <paramref name="foreground"/> that still clears
    /// <paramref name="floor"/> on every surface: secondary text keeps its hue and takes exactly as
    /// much fade as the background can afford, instead of a fixed alpha that breaks somewhere.
    /// </summary>
    public static ThemeColor DeEmphasize(
        ThemeColor foreground,
        ThemeColor towards,
        IReadOnlyList<ThemeColor> surfaces,
        double maxMix,
        double floor)
    {
        var ink = foreground.Opaque();
        if (surfaces.Count == 0 || WorstContrast(ink.Lerp(towards, maxMix), surfaces) >= floor)
        {
            return ink.Lerp(towards, maxMix);
        }

        var low = 0.0;
        var high = maxMix;
        for (var i = 0; i < 20; i++)
        {
            var mid = (low + high) / 2;
            if (WorstContrast(ink.Lerp(towards, mid), surfaces) >= floor)
            {
                low = mid;
            }
            else
            {
                high = mid;
            }
        }

        return ink.Lerp(towards, low);
    }

    private static ThemeColor AverageOf(IReadOnlyList<ThemeColor> colors)
    {
        var opaque = new List<ThemeColor>(colors.Count);
        foreach (var color in colors)
        {
            opaque.Add(color.Opaque());
        }

        return Average(opaque);
    }
}
