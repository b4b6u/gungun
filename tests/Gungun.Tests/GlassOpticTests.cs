using Gungun.Services.Glass;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// The optic model is the contract behind the glass: it decides where the bevel ends, how the
/// spectral split is weighted, and - the part that matters most - whether light text still clears
/// WCAG AA once the card is composited over an arbitrary wallpaper.
/// </summary>
public sealed class GlassOpticTests
{
    private static readonly Rgb White = new(1, 1, 1);
    private static readonly Rgb Black = new(0, 0, 0);
    private static readonly Rgb MidGrey = Rgb.FromBytes(0x80, 0x80, 0x80);

    /// <summary>The four glass tints, straight from the shipped palette.</summary>
    public static TheoryData<Rgb, string> CardTints => new()
    {
        { Rgb.FromBytes(0x8C, 0xAF, 0xE1), "Mist Blue" },
        { Rgb.FromBytes(0xE8, 0xA5, 0x82), "Warm Apricot" },
        { Rgb.FromBytes(0xDC, 0xD2, 0xBE), "Warm Sand" },
        { Rgb.FromBytes(0xB9, 0xA0, 0xE6), "Muted Lavender" },
    };

    [Fact]
    public void BevelIsFullOnTheRimAndSpentInside()
    {
        Assert.Equal(1.0, GlassOptic.Bevel(0, 16), 3);
        Assert.Equal(0.5, GlassOptic.Bevel(-8, 16), 3);
        Assert.Equal(0.0, GlassOptic.Bevel(-16, 16), 3);
        Assert.Equal(0.0, GlassOptic.Bevel(-64, 16), 3);
    }

    [Fact]
    public void InteriorIsOpticallyFlat()
    {
        // Anything past the bevel is flat, which is what keeps text on a card undistorted.
        Assert.Equal(0.0, GlassOptic.FlatMask(0, 16), 3);
        Assert.Equal(1.0, GlassOptic.FlatMask(-16, 16), 3);
        Assert.Equal(1.0, GlassOptic.FlatMask(-200, 16), 3);
    }

    [Fact]
    public void FresnelRisesOnlyAtGrazingAngles()
    {
        Assert.Equal(0.0, GlassOptic.Fresnel(1.0), 6);
        Assert.Equal(1.0, GlassOptic.Fresnel(0.0), 6);
        Assert.True(GlassOptic.Fresnel(0.2) > GlassOptic.Fresnel(0.6));
        Assert.True(GlassOptic.Fresnel(0.9) < 0.01);
    }

    [Fact]
    public void AbsorptionThickensWithPathLength()
    {
        var tint = Rgb.FromBytes(0x8C, 0xAF, 0xE1);
        var thin = GlassOptic.BeerLambert(tint, 0.1);
        var thick = GlassOptic.BeerLambert(tint, 1.0);

        Assert.True(thin.R > thick.R);
        Assert.True(thin.G > thick.G);
        Assert.True(thin.B > thick.B);
    }

    [Fact]
    public void SpectrumSplitsRedFromBlue()
    {
        var red = GlassOptic.Spectrum(610);
        var blue = GlassOptic.Spectrum(465);

        Assert.True(red.R > red.B);
        Assert.True(blue.B > blue.R);
    }

    [Fact]
    public void DispersionIsCentredAndSymmetric()
    {
        Assert.Equal(-1.0, GlassOptic.DispersionOffset(0), 6);
        Assert.Equal(1.0, GlassOptic.DispersionOffset(GlassOptic.DispersionSteps - 1), 6);
        Assert.Equal(0.0, GlassOptic.DispersionOffset(4, 9), 6);
    }

    [Fact]
    public void SpecularPeaksOnAxis()
    {
        Assert.Equal(1.0, GlassOptic.Specular(1.0, GlassOptic.KeyLightPower), 6);
        Assert.True(GlassOptic.Specular(0.2, GlassOptic.KeyLightPower) < 1e-9);
        Assert.True(GlassOptic.Specular(0.9, GlassOptic.BounceLightPower) > GlassOptic.Specular(0.9, GlassOptic.KeyLightPower));
    }

    [Fact]
    public void TheSmootherApproachesWithoutOvershooting()
    {
        var value = 0.0;
        for (var i = 0; i < 400; i++)
        {
            value = GlassOptic.Lag(value, 1.0);
            Assert.InRange(value, 0.0, 1.0);
        }

        Assert.Equal(1.0, value, 3);
    }

    [Fact]
    public void TheLaggedCatchlightTrailsThePointer()
    {
        var (fast, slow) = (0.0, 0.0);
        for (var i = 0; i < 3; i++)
        {
            (fast, slow) = GlassOptic.LagChain(fast, slow, 1.0);
        }

        // The slow stage is what the light reads: it is always behind the fast one on the way in.
        Assert.True(fast > slow);
        Assert.True(slow > 0);
    }

    [Fact]
    public void ClarityMovesTintAndVeilInOppositeDirections()
    {
        var tinted = GlassOptic.LiquidFill(0.0);
        var clear = GlassOptic.LiquidFill(1.0);

        Assert.Equal(GlassOptic.MaxTintAlpha, tinted.TintAlpha, 6);
        Assert.Equal(GlassOptic.MinTintAlpha, clear.TintAlpha, 6);
        Assert.Equal(GlassOptic.MaxVeil, tinted.Veil, 6);
        Assert.Equal(GlassOptic.MinVeil, clear.Veil, 6);
    }

    [Theory]
    [MemberData(nameof(CardTints))]
    public void LightInkClearsAaAtEveryClarityOverAnyWallpaper(Rgb tint, string name)
    {
        foreach (var clarity in new[] { 0.0, 0.25, 0.5, 0.75, 1.0 })
        {
            foreach (var backdrop in new[] { Black, MidGrey, White })
            {
                var card = GlassOptic.CardOver(backdrop, tint, clarity);
                var contrast = GlassOptic.Contrast(GlassOptic.GlassInk, card);

                Assert.True(
                    contrast >= GlassOptic.MinimumContrast,
                    $"{name} at clarity {clarity:P0} over {backdrop.ToHex()} is only {contrast:F2}:1");
            }
        }
    }

    [Theory]
    [MemberData(nameof(CardTints))]
    public void DarkInkClearsAaOnSolidPaper(Rgb tint, string name)
    {
        var contrast = GlassOptic.Contrast(GlassOptic.PaperInk, tint);
        Assert.True(
            contrast >= GlassOptic.MinimumContrast,
            $"{name} on solid paper is only {contrast:F2}:1");
    }

    [Theory]
    [MemberData(nameof(CardTints))]
    public void SecondaryInkClearsAaOnSolidPaper(Rgb tint, string name)
    {
        var muted = GlassOptic.MutedFor(GlassOptic.PaperInk, tint);

        Assert.True(
            GlassOptic.Contrast(muted, tint) >= GlassOptic.MinimumContrast,
            $"{name} secondary ink is only {GlassOptic.Contrast(muted, tint):F2}:1");
        Assert.True(
            GlassOptic.Contrast(muted, tint) <= 6.0,
            "Secondary ink should actually recede instead of being the primary ink again.");
    }

    [Theory]
    [MemberData(nameof(CardTints))]
    public void SecondaryInkClearsAaOnLiquidGlassToo(Rgb tint, string name)
    {
        // The lightest the tinted card can get: a white wallpaper at the clearest setting.
        var card = GlassOptic.CardOver(White, tint, 1.0);
        var muted = GlassOptic.MutedFor(GlassOptic.GlassInk, card);

        Assert.True(
            GlassOptic.Contrast(muted, card) >= GlassOptic.MinimumContrast,
            $"{name} secondary ink is only {GlassOptic.Contrast(muted, card):F2}:1");
    }

    [Fact]
    public void SecondaryInkNeverTurnsIntoThePrimaryInkOnADarkCard()
    {
        var card = Rgb.FromBytes(0x2F, 0x3A, 0x38);
        var muted = GlassOptic.MutedFor(GlassOptic.GlassInk, card);

        Assert.True(GlassOptic.Contrast(muted, card) >= GlassOptic.MinimumContrast);
        Assert.NotEqual(GlassOptic.GlassInk, muted);
    }

    [Fact]
    public void ContrastIsSymmetricAndBounded()
    {
        Assert.Equal(21.0, GlassOptic.Contrast(White, Black), 3);
        Assert.Equal(1.0, GlassOptic.Contrast(MidGrey, MidGrey), 3);
        Assert.Equal(
            GlassOptic.Contrast(White, Black),
            GlassOptic.Contrast(Black, White),
            6);
    }

    [Fact]
    public void TheLightsAreNormalised()
    {
        foreach (var light in new[] { GlassOptic.KeyLight, GlassOptic.RimLight, GlassOptic.BounceLight })
        {
            var length = Math.Sqrt(light.X * light.X + light.Y * light.Y + light.Z * light.Z);
            Assert.Equal(1.0, length, 6);
            Assert.True(light.Z < 0, "A catchlight has to come from in front of the card.");
        }
    }
}
