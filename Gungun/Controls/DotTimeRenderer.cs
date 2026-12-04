using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;

namespace Gungun.Controls;

/// <summary>
/// Draws a time like 45:00 as dots. The brush is the palette's ink instance, so a theme change
/// repaints the digits in place without the window redrawing them.
/// </summary>
internal static class DotTimeRenderer
{
    internal const double Dot = 4.2;

    internal const double Gap = 2.6;

    internal const double LetterGap = 8;

    internal static void Render(Canvas canvas, string? text, Brush brush)
    {
        canvas.Children.Clear();

        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        canvas.Width = DotMatrix.WidthFor(text, Dot, Gap, LetterGap);
        canvas.Height = DotMatrix.HeightFor(Dot, Gap);

        var x = 0d;
        for (var index = 0; index < text.Length; index++)
        {
            var rows = DotMatrix.RowsFor(text[index]);

            for (var row = 0; row < rows.Count; row++)
            {
                var columns = rows[row];
                for (var column = 0; column < columns.Length; column++)
                {
                    if (columns[column] != '1')
                    {
                        continue;
                    }

                    var dot = new Ellipse
                    {
                        Width = Dot,
                        Height = Dot,
                        Fill = brush,
                    };

                    Canvas.SetLeft(dot, x + (column * (Dot + Gap)));
                    Canvas.SetTop(dot, row * (Dot + Gap));
                    canvas.Children.Add(dot);
                }
            }

            x += (DotMatrix.GlyphWidth * Dot) + ((DotMatrix.GlyphWidth - 1) * Gap);

            if (index < text.Length - 1)
            {
                x += LetterGap;
            }
        }
    }

    /// <summary>The canvas width a string will need, for callers that reserve space before drawing.</summary>
    internal static double WidthFor(string? text) =>
        string.IsNullOrWhiteSpace(text)
            ? 0
            : DotMatrix.WidthFor(text, Dot, Gap, LetterGap);

    internal static double Height => DotMatrix.HeightFor(Dot, Gap);

}
