using System.Globalization;

namespace Gungun.Services.Glass;

/// <summary>A colour as three 0-1 channels, so the optic model stays free of WinUI types.</summary>
public readonly record struct Rgb(double R, double G, double B)
{
    public static Rgb FromBytes(byte r, byte g, byte b) => new(r / 255.0, g / 255.0, b / 255.0);

    public static readonly Rgb White = new(1, 1, 1);
    public static readonly Rgb Black = new(0, 0, 0);

    public Rgb Scale(double factor) => new(R * factor, G * factor, B * factor);

    /// <summary>Straight alpha composite of <paramref name="top"/> over <paramref name="bottom"/>.</summary>
    public static Rgb Over(Rgb top, double alpha, Rgb bottom) =>
        new(
            top.R * alpha + bottom.R * (1 - alpha),
            top.G * alpha + bottom.G * (1 - alpha),
            top.B * alpha + bottom.B * (1 - alpha));

    public string ToHex() => string.Create(
        CultureInfo.InvariantCulture,
        $"#{ToByte(R):X2}{ToByte(G):X2}{ToByte(B):X2}");

    private static byte ToByte(double channel) =>
        (byte)Math.Clamp(Math.Round(channel * 255.0), 0, 255);
}

/// <summary>
/// The optic model behind the glass cards, ported from <c>Effects/LiquidGlass.hlsl</c> so the same
/// numbers drive the shipped gradients. Everything here is pure maths: no WinUI, no GPU, which is
/// what lets the tests pin the legibility guarantees.
///
/// The two rules the model exists to enforce:
/// 1. the card interior is optically flat - bevel 0, dispersion 0 - so text on a card is never
///    bent, blurred or colour-fringed;
/// 2. the composited card colour keeps WCAG AA contrast against its ink at every clarity setting,
///    over any wallpaper, including pure white.
/// </summary>
public static class GlassOptic
{
    /// <summary>Spectral split at the rim, as a fraction of the bevel offset.</summary>
    public const double Dispersion = 0.025;

    public const int DispersionSteps = 10;

    /// <summary>Beer-Lambert density. Higher absorbs faster, so the rim reads denser than the body.</summary>
    public const double Absorb = 1.6;

    public const double KeyLightPower = 200.0;

    public const double RimLightPower = 300.0;

    public const double BounceLightPower = 30.0;

    /// <summary>Card fill alpha at clarity 0 (tinted) and 100 (clear).</summary>
    public const double MaxTintAlpha = 0.30;

    public const double MinTintAlpha = 0.10;

    /// <summary>
    /// The near-black veil between the desktop and the cards, at clarity 0 and 100. The pair is
    /// pinned by the contrast test: the lightest card tint over a pure-white wallpaper has to keep
    /// 4.5:1 against #F5F5F7 at both ends of the slider, not only in the middle.
    /// </summary>
    public const double MaxVeil = 0.80;

    public const double MinVeil = 0.65;

    /// <summary>Primary text on a liquid card, the light-glass rule from the design spec.</summary>
    public static readonly Rgb GlassInk = Rgb.FromBytes(0xF5, 0xF5, 0xF7);

    /// <summary>Primary text on a solid paper card.</summary>
    public static readonly Rgb PaperInk = Rgb.FromBytes(0x1D, 0x1D, 0x1F);

    /// <summary>The floor used when deriving a secondary ink: AA, with a little headroom.</summary>
    public const double MutedContrastFloor = 4.75;

    /// <summary>The WCAG AA floor for normal-size text.</summary>
    public const double MinimumContrast = 4.5;

    // The three catchlights, normalised exactly as the shader normalises them.
    public static readonly (double X, double Y, double Z) KeyLight = Normalize(0.5, 0.9, -0.3);

    public static readonly (double X, double Y, double Z) RimLight = Normalize(-0.9, 0.4, -0.3);

    public static readonly (double X, double Y, double Z) BounceLight = Normalize(-0.1, -0.9, -0.1);

    /// <summary>
    /// Bevel weight at a pixel: 1 on the outer rim, falling to 0 by the time the bevel is spent.
    /// <paramref name="distance"/> is the rounded-rect SDF, negative inside.
    /// </summary>
    public static double Bevel(double distance, double bevelWidth)
    {
        if (bevelWidth <= 0)
        {
            return 0;
        }

        return Math.Clamp(1.0 + distance / bevelWidth, 0.0, 1.0);
    }

    /// <summary>
    /// How flat the interior is: 1 once the pixel is clear of the bevel, 0 on the rim. The shader
    /// gates its normal blend on this, which is what keeps card text undistorted.
    /// </summary>
    public static double FlatMask(double distance, double bevelWidth)
    {
        if (bevelWidth <= 0)
        {
            return 1;
        }

        var spent = Math.Clamp(-distance / bevelWidth, 0.0, 1.0);
        return SmoothStep(0.94, 1.0, spent);
    }

    /// <summary>Schlick's approximation, with the shader's fifth power.</summary>
    public static double Fresnel(double nDotR) => Math.Pow(1.0 - Math.Clamp(nDotR, 0.0, 1.0), 5.0);

    /// <summary>Beer-Lambert transmittance through a tinted medium of the given thickness.</summary>
    public static Rgb BeerLambert(Rgb tint, double thickness, double density = Absorb)
    {
        var thru = Math.Max(0.0, thickness);
        return new Rgb(
            Math.Exp(-Math.Max(1e-3, 1.0 - tint.R) * density * thru),
            Math.Exp(-Math.Max(1e-3, 1.0 - tint.G) * density * thru),
            Math.Exp(-Math.Max(1e-3, 1.0 - tint.B) * density * thru));
    }

    /// <summary>Visible-spectrum response for a wavelength in nanometres.</summary>
    public static Rgb Spectrum(double wavelengthNm) => new(
        Math.Exp(-0.5 * Math.Pow((wavelengthNm - 610.0) / 42.0, 2.0)),
        Math.Exp(-0.5 * Math.Pow((wavelengthNm - 545.0) / 38.0, 2.0)),
        Math.Exp(-0.5 * Math.Pow((wavelengthNm - 465.0) / 34.0, 2.0)));

    /// <summary>
    /// The normalised sample offset for dispersion step <paramref name="step"/>: -1 for the
    /// shortest wavelength, +1 for the longest, 0 in the middle.
    /// </summary>
    public static double DispersionOffset(int step, int steps = DispersionSteps)
    {
        if (steps <= 1)
        {
            return 0;
        }

        var t = Math.Clamp(step, 0, steps - 1) / (double)(steps - 1);
        return (t - 0.5) * 2.0;
    }

    /// <summary>Blinn-Phong catchlight for a given half-vector alignment.</summary>
    public static double Specular(double nDotH, double power) =>
        Math.Pow(Math.Clamp(nDotH, 0.0, 1.0), power);

    /// <summary>
    /// One step of the exponential pointer smoother: <paramref name="factor"/> is the fraction of
    /// the remaining distance covered per frame, 0.05 in the shader.
    /// </summary>
    public static double Lag(double current, double target, double factor = 0.05) =>
        current + (target - current) * Math.Clamp(factor, 0.0, 1.0);

    /// <summary>
    /// The two-stage pointer filter behind the interactive catchlight: a fast first stage that
    /// carries velocity (p0 to p1) and a slow second stage that is what the light actually reads
    /// (p1 to p2). The lag is what makes the highlight trail the cursor instead of snapping.
    /// </summary>
    public static (double Fast, double Slow) LagChain(double fast, double slow, double target)
    {
        var nextFast = Lag(fast, target, 0.28);
        var nextSlow = Lag(slow, nextFast, 0.05);
        return (nextFast, nextSlow);
    }

    /// <summary>
    /// Fill alpha and shell veil for a clarity setting (0 = tinted, 100 = clear). The veil is
    /// tightened as the tint thins so a bright wallpaper can never wash the text out.
    /// </summary>
    public static (double TintAlpha, double Veil) LiquidFill(double clarity)
    {
        var c = Math.Clamp(clarity, 0.0, 1.0);
        return (MaxTintAlpha - (MaxTintAlpha - MinTintAlpha) * c, MaxVeil - (MaxVeil - MinVeil) * c);
    }

    /// <summary>The colour a card actually reads as: tint over veil over whatever is behind.</summary>
    public static Rgb CardOver(Rgb backdrop, Rgb tint, double clarity)
    {
        var (alpha, veil) = LiquidFill(clarity);
        var veiled = Rgb.Over(Rgb.Black, veil, backdrop);
        return Rgb.Over(tint, alpha, veiled);
    }

    /// <summary>WCAG 2.x relative luminance of an sRGB colour.</summary>
    public static double RelativeLuminance(Rgb color) =>
        0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B);

    /// <summary>WCAG 2.x contrast ratio, 1:1 to 21:1.</summary>
    public static double Contrast(Rgb foreground, Rgb background)
    {
        var a = RelativeLuminance(foreground);
        var b = RelativeLuminance(background);
        var lighter = Math.Max(a, b);
        var darker = Math.Min(a, b);
        return (lighter + 0.05) / (darker + 0.05);
    }

    /// <summary>
    /// The dimmest secondary ink that still clears AA on this card. Muted text cannot be a fixed
    /// alpha of the primary ink: on a light card 54% ink is a mid grey at 3:1, and on a dark card it
    /// is nearly invisible. So the ink is walked towards the card until the next step would break
    /// the floor, and the last colour that still passes is the one that ships.
    /// </summary>
    public static Rgb MutedFor(Rgb ink, Rgb card, double floor = MutedContrastFloor)
    {
        var best = ink;

        for (var step = 1; step <= 100; step++)
        {
            var candidate = Rgb.Over(card, step / 100.0, ink);
            if (Contrast(candidate, card) < floor)
            {
                break;
            }

            best = candidate;
        }

        return best;
    }

    /// <summary>Pulls a colour towards black; used for the solid-mode shadow under glass rims.</summary>
    public static Rgb Darken(Rgb color, double amount) =>
        color.Scale(1.0 - Math.Clamp(amount, 0.0, 1.0));

    private static double Linear(double channel) =>
        channel <= 0.04045 ? channel / 12.92 : Math.Pow((channel + 0.055) / 1.055, 2.4);

    private static double SmoothStep(double edge0, double edge1, double x)
    {
        if (edge0 == edge1)
        {
            return x < edge0 ? 0 : 1;
        }

        var t = Math.Clamp((x - edge0) / (edge1 - edge0), 0.0, 1.0);
        return t * t * (3 - 2 * t);
    }

    private static (double X, double Y, double Z) Normalize(double x, double y, double z)
    {
        var length = Math.Sqrt(x * x + y * y + z * z);
        return (x / length, y / length, z / length);
    }
}
