using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Gungun.Services;
using Gungun.Services.Calendar;

using Gungun.Localization;
namespace Gungun.Controls;

/// <summary>
/// The week strip that sits above the workspace lanes: one letter per day, the chosen day in a solid
/// ink circle, a dot per thing happening that day, and chevrons that move a week at a time.
/// </summary>
internal sealed class DateStripView : Grid
{
    private const double CircleSize = 24;
    private const double DotSize = 3;

    private readonly Grid _cells = new() { ColumnSpacing = 1 };

    internal DateStripView()
    {
        for (var column = 0; column < DateStripLogic.DayCount; column++)
        {
            _cells.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        }

        Children.Add(_cells);
    }

    /// <summary>Raised with the chosen day.</summary>
    internal event EventHandler<DateTime>? DateChosen;

    internal void Update(DateTime anchor, DateTime selected, Func<DateTime, int>? activity)
    {
        var cells = DateStripLogic.Build(anchor, selected, activity);

        _cells.Children.Clear();

        for (var index = 0; index < cells.Count; index++)
        {
            var cell = cells[index];
            var button = BuildCell(cell);

            SetColumn(button, index);
            _cells.Children.Add(button);
        }
    }

    private Button BuildCell(DateCell cell)
    {
        var stack = new StackPanel
        {
            Spacing = 3,
            HorizontalAlignment = HorizontalAlignment.Center,
        };

        stack.Children.Add(new TextBlock
        {
            Text = cell.Letter,
            FontSize = 10,
            HorizontalAlignment = HorizontalAlignment.Center,
            Foreground = MutedBrush(),
        });

        var disc = new Grid
        {
            Width = CircleSize,
            Height = CircleSize,
            HorizontalAlignment = HorizontalAlignment.Center,
        };

        if (cell.IsSelected)
        {
            var ink = InkBrush();
            disc.Children.Add(new Ellipse
            {
                Width = CircleSize,
                Height = CircleSize,
                Fill = ink,
            });

            stack.Children.Add(disc);
            disc.Children.Add(new TextBlock
            {
                Text = cell.Date.Day.ToString(),
                FontSize = 12,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,

                // The number has to read on the ink disc, which is dark in the pastel palettes and
                // light in Midnight, so the colour is chosen from the ink itself.
                Foreground = OnInkBrush(ink),
            });
        }
        else
        {
            disc.Children.Add(new TextBlock
            {
                Text = cell.Date.Day.ToString(),
                FontSize = 12,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = InkBrush(),
            });

            stack.Children.Add(disc);
        }

        var dots = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 2,
            Height = DotSize,
            HorizontalAlignment = HorizontalAlignment.Center,
        };

        for (var dot = 0; dot < cell.Activity; dot++)
        {
            dots.Children.Add(new Ellipse
            {
                Width = DotSize,
                Height = DotSize,
                Fill = InkBrush(),
                Opacity = 0.55,
            });
        }

        stack.Children.Add(dots);

        var button = new Button
        {
            Content = stack,
            Padding = new Thickness(0, 2, 0, 0),
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
        };

        ToolTipService.SetToolTip(button, Dates.When(DateShape.LongDate, cell.Date));
        button.Click += (_, _) => DateChosen?.Invoke(this, cell.Date);

        return button;
    }

    private static Brush InkBrush() =>
        ThemeBrushes.Of("GungunInkBrush", Microsoft.UI.ColorHelper.FromArgb(255, 27, 36, 28));

    private static Brush MutedBrush() =>
        ThemeBrushes.Of("GungunInkMutedBrush", Microsoft.UI.ColorHelper.FromArgb(255, 110, 118, 112));

    /// <summary>White on a dark ink, the shell colour on a light one: readable in every palette.</summary>
    private static Brush OnInkBrush(Brush ink)
    {
        if (ink is not SolidColorBrush solid)
        {
            return new SolidColorBrush(Microsoft.UI.Colors.White);
        }

        var colour = solid.Color;
        var luminance = ((0.299 * colour.R) + (0.587 * colour.G) + (0.114 * colour.B)) / 255;

        return new SolidColorBrush(luminance > 0.55
            ? Microsoft.UI.ColorHelper.FromArgb(255, 27, 36, 28)
            : Microsoft.UI.Colors.White);
    }
}
