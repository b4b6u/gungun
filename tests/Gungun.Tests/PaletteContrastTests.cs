using Gungun.Services.Glass;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// The five shipping palettes, checked for the one thing a palette cannot be argued out of: text
/// contrast. The colours mirror <c>Gungun.Services.AppTheme.Options</c>, which is a WinUI file and
/// cannot be linked into this project, so the two lists have to be kept in step by hand.
/// </summary>
public sealed class PaletteContrastTests
{
    private sealed record Palette(string Name, Rgb Ink, Rgb[] Cards);

    private static readonly Palette[] All =
    {
        new(
            "Glass",
            Rgb.FromBytes(0x10, 0x10, 0x11),
            new[]
            {
                Rgb.FromBytes(0x9C, 0xC3, 0xA6),
                Rgb.FromBytes(0xB8, 0xA9, 0xE0),
                Rgb.FromBytes(0xDF, 0xDC, 0x7A),
                Rgb.FromBytes(0x9C, 0xC1, 0xDF),
            }),
        new(
            "Graphite",
            Rgb.FromBytes(0xED, 0xED, 0xEF),
            new[]
            {
                Rgb.FromBytes(0x2F, 0x3A, 0x38),
                Rgb.FromBytes(0x3E, 0x34, 0x42),
                Rgb.FromBytes(0x45, 0x3C, 0x24),
                Rgb.FromBytes(0x2C, 0x35, 0x45),
            }),
        new(
            "Meadow",
            Rgb.FromBytes(0x16, 0x24, 0x1B),
            new[]
            {
                Rgb.FromBytes(0x9C, 0xC9, 0xA4),
                Rgb.FromBytes(0xB6, 0xC9, 0x8F),
                Rgb.FromBytes(0xE0, 0xCB, 0x86),
                Rgb.FromBytes(0x93, 0xB6, 0xA8),
            }),
        new(
            "Sunset",
            Rgb.FromBytes(0x2A, 0x14, 0x18),
            new[]
            {
                Rgb.FromBytes(0xE7, 0xA8, 0x81),
                Rgb.FromBytes(0xD9, 0xA2, 0xB4),
                Rgb.FromBytes(0xEF, 0xC9, 0x8A),
                Rgb.FromBytes(0xC1, 0xA7, 0xD6),
            }),
        new(
            "Midnight",
            Rgb.FromBytes(0xEE, 0xF2, 0xEC),
            new[]
            {
                Rgb.FromBytes(0x24, 0x30, 0x39),
                Rgb.FromBytes(0x2C, 0x2A, 0x3C),
                Rgb.FromBytes(0x37, 0x33, 0x2A),
                Rgb.FromBytes(0x23, 0x34, 0x3F),
            }),
    };

    /// <summary>
    /// The rule <c>AppTheme</c> applies at runtime: secondary ink is derived from the card that sits
    /// closest to the ink in luminance, then has to clear AA on every card of the palette. Deriving
    /// it from the lightest card regardless of ink left 3.2:1 on Glass's darkest card.
    /// </summary>
    [Fact]
    public void SecondaryInkClearsAaOnEveryCardOfEveryPalette()
    {
        foreach (var palette in All)
        {
            var worst = palette.Cards.OrderBy(card => GlassOptic.Contrast(palette.Ink, card)).First();
            var muted = GlassOptic.MutedFor(palette.Ink, worst);

            foreach (var card in palette.Cards)
            {
                var contrast = GlassOptic.Contrast(muted, card);
                Assert.True(
                    contrast >= GlassOptic.MinimumContrast,
                    $"{palette.Name} secondary ink on {card.ToHex()} is only {contrast:F2}:1");
            }
        }
    }

    [Fact]
    public void PrimaryInkClearsAaaOnEveryCardOfEveryPalette()
    {
        foreach (var palette in All)
        {
            foreach (var card in palette.Cards)
            {
                var contrast = GlassOptic.Contrast(palette.Ink, card);
                Assert.True(
                    contrast >= 7.0,
                    $"{palette.Name} ink on {card.ToHex()} is only {contrast:F2}:1");
            }
        }
    }
}
