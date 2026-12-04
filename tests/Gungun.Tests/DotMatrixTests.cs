using Gungun.Controls;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// The dot glyphs. A wrong pattern draws a wrong digit, and nothing on screen would tell you that
/// "45:00" was really "45:08", so the shapes are pinned here rather than trusted.
/// </summary>
public sealed class DotMatrixTests
{
    [Fact]
    public void EveryDigitAndTheColonHaveASevenByFiveGlyph()
    {
        foreach (var glyph in "0123456789:")
        {
            Assert.True(DotMatrix.HasGlyph(glyph), glyph.ToString());

            var rows = DotMatrix.RowsFor(glyph);
            Assert.Equal(DotMatrix.GlyphHeight, rows.Count);
            Assert.All(rows, row =>
            {
                Assert.Equal(DotMatrix.GlyphWidth, row.Length);
                Assert.All(row, cell => Assert.True(cell is '0' or '1'));
            });
        }
    }

    [Fact]
    public void TheDigitsAreAllDifferent()
    {
        var patterns = "0123456789"
            .Select(glyph => string.Join('/', DotMatrix.RowsFor(glyph)))
            .ToList();

        Assert.Equal(patterns.Count, patterns.Distinct().Count());
    }

    [Fact]
    public void ZeroIsAHollowBoxAndFourHasItsBar()
    {
        var zero = DotMatrix.RowsFor('0');
        Assert.Equal("01110", zero[0]);
        Assert.Equal("10001", zero[1]);
        Assert.Equal("01110", zero[6]);

        Assert.Equal("11111", DotMatrix.RowsFor('4')[4]);
    }

    [Fact]
    public void AnUnknownCharacterDrawsNothing()
    {
        Assert.False(DotMatrix.HasGlyph('x'));

        var rows = DotMatrix.RowsFor('x');
        Assert.All(rows, row => Assert.Equal("00000", row));
    }

    [Fact]
    public void WidthGrowsWithEveryGlyph()
    {
        const double dot = 4;
        const double gap = 2;
        const double letter = 8;

        var cell = (DotMatrix.GlyphWidth * dot) + ((DotMatrix.GlyphWidth - 1) * gap);

        Assert.Equal(0, DotMatrix.WidthFor(string.Empty, dot, gap, letter));
        Assert.Equal(cell, DotMatrix.WidthFor("4", dot, gap, letter));
        Assert.Equal((cell * 5) + (letter * 4), DotMatrix.WidthFor("45:00", dot, gap, letter));
    }

    [Fact]
    public void HeightIsSevenDotsAndTheirGaps()
    {
        Assert.Equal((7 * 4d) + (6 * 2d), DotMatrix.HeightFor(4, 2));
    }
}
