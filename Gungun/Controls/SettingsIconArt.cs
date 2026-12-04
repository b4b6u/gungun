using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Gungun.Settings;
using Path = Microsoft.UI.Xaml.Shapes.Path;
using Point = Windows.Foundation.Point;

namespace Gungun.Controls;

/// <summary>What the layer does when the row is hovered or focused.</summary>
internal enum IconMotion
{
    None,

    /// <summary>Turns on its own centre: gear teeth, a clock hand, a magnifier handle.</summary>
    Spin,

    /// <summary>Rises a couple of pixels: a cloud arrow, a fingertip.</summary>
    Lift,

    /// <summary>Grows: dots, pupils, a check.</summary>
    Scale,

    /// <summary>Sinks: keys under a finger.</summary>
    Drop,
}

/// <summary>
/// One layer of an icon: the shapes it is drawn from, how much of the ink it takes, and what it does
/// when the row is hovered.
/// </summary>
internal sealed record IconLayer(IReadOnlyList<Shape> Shapes, double Opacity, IconMotion Motion);

/// <summary>
/// The drawings themselves. Every icon is two to four layers of ordinary shapes on a 24x24 canvas: a
/// faint backing plate, the solid body, and a detail that moves. Depth comes from opacity, not from
/// separate colours, so one ink - silver, white or the section's accent - recolours the whole icon
/// and the layers stay readable at any of them.
/// </summary>
/// <remarks>
/// These are real vector layers rather than font glyphs: each shape is a rectangle, an ellipse or a
/// polyline, so the pieces move independently (a clock hand turning, an arrow lifting, keys pressing
/// under a finger) in a way a character cannot. The geometry is polygonal on purpose - at 20 px a
/// shield or a clip is seven or eight points, and curves would cost code without buying a pixel.
/// </remarks>
internal static class SettingsIconArt
{
    /// <summary>Marks a shape as "paint me in the icon's ink". Set on Fill or on Stroke.</summary>
    internal static readonly Brush Paint = new SolidColorBrush(Microsoft.UI.Colors.White);

    public static IReadOnlyList<IconLayer> Layers(SettingsGlyph glyph) => glyph switch
    {
        SettingsGlyph.Gear => Gear(),
        SettingsGlyph.Palette => Palette(),
        SettingsGlyph.Timer => Timer(),
        SettingsGlyph.Dashboard => Dashboard(),
        SettingsGlyph.Checklist => Checklist(),
        SettingsGlyph.Cloud => Cloud(),
        SettingsGlyph.Phone => Phone(),
        SettingsGlyph.Clip => Clip(),
        SettingsGlyph.Bot => Bot(),
        SettingsGlyph.Calendar => Calendar(),
        SettingsGlyph.Shield => Shield(),
        SettingsGlyph.Keyboard => Keyboard(),
        SettingsGlyph.Touchpad => Touchpad(),
        SettingsGlyph.Notch => Notch(),
        SettingsGlyph.Heart => Heart(),
        SettingsGlyph.Update => Update(),
        _ => Search(),
    };

    // ---------------------------------------------------------------- the drawings

    private static IReadOnlyList<IconLayer> Gear() => new[]
    {
        Layer(Set(Dot(12, 12, 9.4)), 0.16),
        Layer(Set(Ring(5.8, 5.8, 12.4, 12.4, 4, 2)), 1),
        Layer(
            Set(
                Box(10.4, 1.4, 3.2, 5, 1.4),
                Box(10.4, 17.6, 3.2, 5, 1.4),
                Box(1.4, 10.4, 5, 3.2, 1.4),
                Box(17.6, 10.4, 5, 3.2, 1.4),
                Dot(12, 12, 2.4)),
            1,
            IconMotion.Spin),
    };

    private static IReadOnlyList<IconLayer> Palette() => new[]
    {
        Layer(Set(Dot(12, 12, 9.4)), 0.16),
        Layer(Set(Ring(3.6, 3.6, 16.8, 16.8, 8.4, 1.8)), 1),
        Layer(Set(Arc(true, 12, 12, 6.4, -90, 90)), 1, IconMotion.Spin),
    };

    private static IReadOnlyList<IconLayer> Timer() => new[]
    {
        Layer(Set(Dot(12, 12, 9.4)), 0.16),
        Layer(Set(Ring(4.4, 4.4, 15.2, 15.2, 7.6, 1.8)), 1),
        Layer(Set(Line(new[] { (12d, 12d), (12d, 6.6d) }, 2)), 1, IconMotion.Spin),
        Layer(Set(Dot(12, 12, 1.5)), 1),
    };

    private static IReadOnlyList<IconLayer> Dashboard() => new[]
    {
        Layer(Set(Box(3, 3, 8, 18, 2), Box(13, 3, 8, 8, 2)), 1),
        Layer(Set(Box(13, 13, 8, 8, 2)), 0.5, IconMotion.Scale),
    };

    private static IReadOnlyList<IconLayer> Checklist() => new[]
    {
        Layer(Set(Box(2.2, 3.2, 19.6, 17.6, 3.4)), 0.2),
        Layer(
            Set(
                Box(10, 7.8, 10.4, 1.6, 0.8),
                Box(10, 11.6, 10.4, 1.6, 0.8),
                Box(10, 15.4, 7.4, 1.6, 0.8)),
            1),
        Layer(Set(Line(new[] { (3.8d, 9.4d), (5.9d, 11.4d), (8.8d, 7.4d) }, 2)), 1, IconMotion.Scale),
    };

    private static IReadOnlyList<IconLayer> Cloud() => new[]
    {
        Layer(
            Set(
                Dot(8.4, 13, 4.6),
                Dot(13.2, 10.8, 5.6),
                Dot(17.4, 13.4, 3.8),
                Box(4.6, 12.6, 15, 4.6, 2.3)),
            0.26),
        Layer(Set(Line(new[] { (12d, 17.6d), (12d, 9.8d) }, 2.2)), 1, IconMotion.Lift),
        Layer(Set(Line(new[] { (9.6d, 12.4d), (12d, 9.8d), (14.4d, 12.4d) }, 2.2)), 1, IconMotion.Lift),
    };

    /// <summary>A globe: the rails row for the language picker.</summary>
    private static IReadOnlyList<IconLayer> Globe() => new[]
    {
        Layer(Set(Dot(12, 12, 8.6)), 0.16),
        Layer(Set(Ring(3.4, 3.4, 17.2, 17.2, 8.6, 1.8), Line(new[] { (3.4d, 12d), (20.6d, 12d) }, 1.8)), 1),
        Layer(
            Set(
                Line(new[] { (12d, 3.4d), (8.6d, 8d), (8.6d, 16d), (12d, 20.6d) }, 1.6),
                Line(new[] { (12d, 3.4d), (15.4d, 8d), (15.4d, 16d), (12d, 20.6d) }, 1.6)),
            1,
            IconMotion.Lift),
    };

    private static IReadOnlyList<IconLayer> Phone() => new[]
    {
        Layer(Set(Box(6.4, 1.6, 11.2, 20.8, 3.4)), 0.18),
        Layer(Set(Ring(7.2, 2.4, 9.6, 19.2, 2.6, 1.8)), 1),
        Layer(Set(Dot(12, 19.2, 1.3)), 1, IconMotion.Scale),
    };

    private static IReadOnlyList<IconLayer> Clip() => new[]
    {
        Layer(Set(Box(2.6, 2.6, 18.8, 18.8, 4.5)), 0.14),
        Layer(
            Set(
                Line(new[] { (3.8d, 9.4d), (3.8d, 3.8d), (9.4d, 3.8d) }, 2),
                Line(new[] { (14.6d, 3.8d), (20.2d, 3.8d), (20.2d, 9.4d) }, 2),
                Line(new[] { (3.8d, 14.6d), (3.8d, 20.2d), (9.4d, 20.2d) }, 2),
                Line(new[] { (14.6d, 20.2d), (20.2d, 20.2d), (20.2d, 14.6d) }, 2)),
            1),
        Layer(Set(Box(9, 9, 6, 6, 1.6)), 1, IconMotion.Scale),
    };

    /// <summary>The shell's three surface sizes: the pill, the workspace and a tray.</summary>
    private static IReadOnlyList<IconLayer> Notch() => new[]
    {
        Layer(Set(Box(3, 3.4, 18, 4.6, 2.3)), 1),
        Layer(Set(Box(4.6, 9.6, 14.8, 4.6, 2.3)), 0.55, IconMotion.Scale),
        Layer(Set(Box(6.4, 15.8, 11.2, 4.6, 2.3)), 0.3),
    };

    private static IReadOnlyList<IconLayer> Bot() => new[]
    {
        Layer(Set(Box(3.4, 7.2, 17.2, 13.2, 4)), 0.16),
        Layer(Set(Ring(4.4, 8, 15.2, 11.2, 3, 1.8), Line(new[] { (12d, 8d), (12d, 4.6d) }, 1.8)), 1),
        Layer(Set(Dot(9.4, 13.2, 1.7), Dot(14.6, 13.2, 1.7)), 1, IconMotion.Scale),
    };

    private static IReadOnlyList<IconLayer> Calendar() => new[]
    {
        Layer(Set(Box(2.4, 5, 19.2, 16.4, 3.2)), 0.16),
        Layer(Set(Ring(3.4, 6, 17.2, 14.4, 2.8, 1.8), Box(3.4, 9.4, 17.2, 1.6, 0.8)), 1),
        Layer(Set(Dot(8.4, 14.4, 1.7), Dot(12, 14.4, 1.7), Dot(15.6, 14.4, 1.7)), 1, IconMotion.Scale),
    };

    private static IReadOnlyList<IconLayer> Heart() => new[]
    {
        Layer(Set(Dot(12, 12, 9.4)), 0.14),
        Layer(
            Set(
                Polygon(
                    true,
                    0,
                    (12, 20.4),
                    (4.6, 13.6),
                    (3.4, 10.4),
                    (4.2, 7.4),
                    (6.6, 5.8),
                    (9.4, 6.2),
                    (12, 8.6),
                    (14.6, 6.2),
                    (17.4, 5.8),
                    (19.8, 7.4),
                    (20.6, 10.4),
                    (19.4, 13.6))),
            1,
            IconMotion.Scale),
    };

    /// <summary>The updates row: an arrow into a tray, which is what a download is.</summary>
    private static IReadOnlyList<IconLayer> Update() => new[]
    {
        Layer(Set(Box(3.4, 3.4, 17.2, 17.2, 4)), 0.14),
        Layer(
        Set(
        Line(new[] { (12d, 4.6d), (12d, 13.6d) }, 2.2)),
        1,
        IconMotion.Lift),
        Layer(
        Set(
        Line(new[] { (8.8d, 10.4d), (12d, 13.6d), (15.2d, 10.4d) }, 2.2),
        Box(5.8, 15.2, 12.4, 4.2, 1.6)),
        1),
    };

    private static IReadOnlyList<IconLayer> Shield() => new[]
    {
        Layer(Set(Polygon(true, 0, (12, 2), (20.6, 5.4), (20.6, 12), (12, 22), (3.4, 12), (3.4, 5.4))), 0.18),
        Layer(Set(Polygon(false, 1.8, (12, 3.2), (19.4, 6.2), (19.4, 12), (12, 20.6), (4.6, 12), (4.6, 6.2))), 1),
        Layer(Set(Line(new[] { (8.6d, 12.2d), (11d, 14.6d), (15.6d, 9.4d) }, 2)), 1, IconMotion.Scale),
    };

    private static IReadOnlyList<IconLayer> Keyboard() => new[]
    {
        Layer(Set(Box(2, 6.4, 20, 11.6, 3)), 0.16),
        Layer(Set(Ring(2.8, 7.2, 18.4, 10, 2.6, 1.8)), 1),
        Layer(
            Set(
                Box(5.2, 10, 3, 2.2, 0.7),
                Box(9, 10, 3, 2.2, 0.7),
                Box(12.8, 10, 3, 2.2, 0.7),
                Box(16.4, 10, 2.4, 2.2, 0.7),
                Box(8.6, 14, 6.8, 1.8, 0.9)),
            1,
            IconMotion.Drop),
    };

    private static IReadOnlyList<IconLayer> Touchpad() => new[]
    {
        Layer(Set(Box(2.4, 5, 19.2, 14.6, 3)), 0.16),
        Layer(Set(Ring(3.4, 6, 17.2, 12.6, 2.6, 1.8)), 1),
        Layer(Set(Dot(12, 12.2, 1.9)), 1, IconMotion.Lift),
    };

    private static IReadOnlyList<IconLayer> Search() => new[]
    {
        Layer(Set(Dot(10.6, 10.4, 6.4)), 0.14),
        Layer(Set(Ring(4.6, 4.4, 12, 12, 6, 1.8)), 1),
        Layer(Set(Line(new[] { (15.4d, 15.2d), (20d, 19.8d) }, 2.2)), 1, IconMotion.Spin),
    };

    // ---------------------------------------------------------------- shapes

    /// <summary>A filled box, optionally rounded.</summary>
    private static Rectangle Box(double x, double y, double width, double height, double radius) =>
        At(
            new Rectangle
            {
                Width = width,
                Height = height,
                RadiusX = radius,
                RadiusY = radius,
                Fill = Paint,
            },
            x,
            y);

    /// <summary>The same box as an outline.</summary>
    private static Rectangle Ring(double x, double y, double width, double height, double radius, double thickness) =>
        At(
            new Rectangle
            {
                Width = width,
                Height = height,
                RadiusX = radius,
                RadiusY = radius,
                Stroke = Paint,
                StrokeThickness = thickness,
            },
            x,
            y);

    private static Ellipse Dot(double centreX, double centreY, double radius) =>
        At(
            new Ellipse { Width = radius * 2, Height = radius * 2, Fill = Paint },
            centreX - radius,
            centreY - radius);

    /// <summary>An open polyline, walked with round joins so corners read as drawn, not cut.</summary>
    private static Path Line((double X, double Y)[] points, double thickness) =>
        new()
        {
            Data = Figure(points, closed: false),
            Stroke = Paint,
            StrokeThickness = thickness,
            StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
        };

    /// <summary>A polygon, filled or outlined.</summary>
    private static Path Polygon(bool filled, double thickness, params (double X, double Y)[] points) =>
        new()
        {
            Data = Figure(points, closed: true),
            Fill = filled ? Paint : null,
            Stroke = filled ? null : Paint,
            StrokeThickness = thickness,
            StrokeLineJoin = PenLineJoin.Round,
        };

    /// <summary>A pie slice from <paramref name="startDegrees"/> to <paramref name="endDegrees"/>.</summary>
    private static Path Arc(bool filled, double centreX, double centreY, double radius, double startDegrees, double endDegrees)
    {
        var steps = 24;
        var points = new (double X, double Y)[steps + 1];

        for (var i = 0; i <= steps; i++)
        {
            var angle = (startDegrees + ((endDegrees - startDegrees) * i / steps)) * Math.PI / 180;
            points[i] = (centreX + (radius * Math.Cos(angle)), centreY + (radius * Math.Sin(angle)));
        }

        return Polygon(filled, 0, points);
    }

    private static PathGeometry Figure((double X, double Y)[] points, bool closed)
    {
        var figure = new PathFigure
        {
            StartPoint = new Point(points[0].X, points[0].Y),
            IsClosed = closed,
            IsFilled = closed,
        };

        var segment = new PolyLineSegment();
        for (var i = 1; i < points.Length; i++)
        {
            segment.Points.Add(new Point(points[i].X, points[i].Y));
        }

        figure.Segments.Add(segment);

        var geometry = new PathGeometry();
        geometry.Figures.Add(figure);
        return geometry;
    }

    private static T At<T>(T element, double x, double y)
        where T : Microsoft.UI.Xaml.FrameworkElement
    {
        Canvas.SetLeft(element, x);
        Canvas.SetTop(element, y);
        return element;
    }

    private static Shape[] Set(params Shape[] shapes) => shapes;

    private static IconLayer Layer(Shape[] shapes, double opacity, IconMotion motion = IconMotion.None) =>
        new(shapes, opacity, motion);
}
