namespace Gungun.Controls;

/// <summary>
/// The dot grid behind the timer's digits. Seven rows of five dots per glyph, the same shape a
/// flip-clock or an LED matrix uses, so 45:00 reads as 45:00 from across a desk instead of as text.
/// Pure geometry: the caller hands in a Canvas and a brush.
/// </summary>
internal static class DotMatrix
{
    internal const int GlyphWidth = 5;

    internal const int GlyphHeight = 7;

    private static readonly Dictionary<char, string[]> Glyphs = new()
    {
        ['0'] = new[] { "01110", "10001", "10011", "10101", "11001", "10001", "01110" },
        ['1'] = new[] { "00100", "01100", "00100", "00100", "00100", "00100", "01110" },
        ['2'] = new[] { "01110", "10001", "00001", "00010", "00100", "01000", "11111" },
        ['3'] = new[] { "11111", "00010", "00100", "00010", "00001", "10001", "01110" },
        ['4'] = new[] { "00010", "00110", "01010", "10010", "11111", "00010", "00010" },
        ['5'] = new[] { "11111", "10000", "11110", "00001", "00001", "10001", "01110" },
        ['6'] = new[] { "00110", "01000", "10000", "11110", "10001", "10001", "01110" },
        ['7'] = new[] { "11111", "00001", "00010", "00100", "01000", "01000", "01000" },
        ['8'] = new[] { "01110", "10001", "10001", "01110", "10001", "10001", "01110" },
        ['9'] = new[] { "01110", "10001", "10001", "01111", "00001", "00010", "01100" },
        [':'] = new[] { "00000", "01100", "01100", "00000", "01100", "01100", "00000" },
    };

    internal static bool HasGlyph(char glyph) => Glyphs.ContainsKey(glyph);

    /// <summary>The rows of a glyph as strings of '0' and '1'; unknown characters draw nothing.</summary>
    internal static IReadOnlyList<string> RowsFor(char glyph) =>
        Glyphs.TryGetValue(glyph, out var rows)
            ? rows
            : Enumerable.Repeat(new string('0', GlyphWidth), GlyphHeight).ToArray();

    /// <summary>
    /// Width of the rendered block in DIPs. Every glyph, the colon included, occupies one cell: a
    /// clock's colon sits in its own column, which is what makes the digits line up.
    /// </summary>
    internal static double WidthFor(string text, double dot, double gap, double letterGap)
    {
        if (string.IsNullOrEmpty(text))
        {
            return 0;
        }

        var cell = (GlyphWidth * dot) + ((GlyphWidth - 1) * gap);
        return (text.Length * cell) + ((text.Length - 1) * letterGap);
    }

    internal static double HeightFor(double dot, double gap) =>
        (GlyphHeight * dot) + ((GlyphHeight - 1) * gap);
}
