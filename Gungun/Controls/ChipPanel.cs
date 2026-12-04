using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace Gungun.Controls;

/// <summary>
/// Chips that flow left to right and start a new row when the width runs out.
/// </summary>
/// <remarks>
/// WinUI has no wrap panel of its own, and <c>ItemsWrapGrid</c> wants one item size for the whole
/// list - which chips never have. Measuring each child and arranging the rows by hand is a dozen
/// lines and keeps the gap honest at every width.
/// </remarks>
internal sealed class ChipPanel : Panel
{
    /// <summary>The gap between chips, in both directions.</summary>
    public double Spacing { get; set; } = 6;

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsInfinity(availableSize.Width) ? 0 : availableSize.Width;
        double runWidth = 0, runHeight = 0, totalHeight = 0;

        foreach (var child in Children)
        {
            // Measured against the row, not against infinity: a chip whose text is allowed to wrap
            // then wraps inside the row instead of overhanging it and being clipped by its card.
            child.Measure(new Size(availableSize.Width, availableSize.Height));
            var size = child.DesiredSize;

            // A child wider than the row starts its own row rather than being squashed: a chip is
            // a name, and a clipped name is worse than a tall list.
            if (runWidth > 0 && runWidth + Spacing + size.Width > width)
            {
                totalHeight += runHeight + Spacing;
                runWidth = 0;
                runHeight = 0;
            }

            runWidth += (runWidth > 0 ? Spacing : 0) + size.Width;
            runHeight = Math.Max(runHeight, size.Height);
        }

        totalHeight += runHeight;
        return new Size(width, totalHeight);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double x = 0, y = 0, runHeight = 0;

        foreach (var child in Children)
        {
            var size = child.DesiredSize;
            if (x > 0 && x + Spacing + size.Width > finalSize.Width)
            {
                y += runHeight + Spacing;
                x = 0;
                runHeight = 0;
            }

            if (x > 0)
            {
                x += Spacing;
            }

            child.Arrange(new Rect(x, y, size.Width, size.Height));
            x += size.Width;
            runHeight = Math.Max(runHeight, size.Height);
        }

        return finalSize;
    }
}
