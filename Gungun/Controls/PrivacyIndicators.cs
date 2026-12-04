using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Gungun.Services;

namespace Gungun.Controls;

/// <summary>
/// The two privacy lamps in the header: microphone and camera, each showing whether something on
/// the machine is holding the device open right now.
/// </summary>
/// <remarks>
/// A status display is not a control. Nothing here takes a click, a hover or a keystroke: the host
/// panel is hit-test invisible, the lamps carry no pointer handlers, and the only thing they do is
/// swap the plain icon for the struck-through one as <see cref="Services.Privacy.PrivacyMonitor"/>
/// reports a change. The idle lamp is dimmed rather than hidden, so the row never reflows as a call
/// starts and stops.
/// </remarks>
internal sealed class PrivacyIndicators
{
    /// <summary>Square the lamp is drawn in: the 12 DIP glyph plus the air the strike needs.</summary>
    private const double Box = 14;

    /// <summary>Twelve DIP: the size of every other header icon, so the pair sits in the row.</summary>
    private const double GlyphSize = 12;
    private const double StrikeThickness = 1.5;

    /// <summary>The struck-through lamp is dimmed, but not so far that it reads as a different weight.</summary>
    private const double IdleOpacity = 0.7;

    /// <summary>E720 is the same microphone glyph the dictation buttons use; E714 the camera one.</summary>
    private const string MicrophoneGlyph = "\uE720";

    private const string CameraGlyph = "\uE714";

    private readonly Lamp _microphone;
    private readonly Lamp _camera;

    internal PrivacyIndicators(Panel host)
    {
        var brush = ThemeBrushes.Of("GungunShellTextBrush", Microsoft.UI.Colors.White);

        _microphone = Build("Microphone", MicrophoneGlyph, brush);
        _camera = Build("Camera", CameraGlyph, brush);

        host.Children.Add(_microphone.Root);
        host.Children.Add(_camera.Root);

        Render(microphoneActive: false, cameraActive: false);
    }

    /// <summary>Repaints both lamps. Cheap enough to call on every poll that reports a change.</summary>
    internal void Render(bool microphoneActive, bool cameraActive)
    {
        Paint(_microphone, microphoneActive);
        Paint(_camera, cameraActive);
    }

    private static void Paint(Lamp lamp, bool active)
    {
        lamp.InUse.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
        lamp.Off.Visibility = active ? Visibility.Collapsed : Visibility.Visible;
        lamp.Root.Opacity = active ? 1 : IdleOpacity;
        AutomationProperties.SetName(lamp.Root, active ? $"{lamp.Label} in use" : $"{lamp.Label} not in use");
    }

    /// <summary>One lamp: the plain glyph, and the same glyph with a stroke through it.</summary>
    private static Lamp Build(string label, string glyph, Brush brush)
    {
        var inUse = new FontIcon
        {
            Glyph = glyph,
            FontSize = GlyphSize,
            Foreground = brush,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };

        var off = new Grid();
        off.Children.Add(new FontIcon
        {
            Glyph = glyph,
            FontSize = GlyphSize,
            Foreground = brush,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        });
        off.Children.Add(new Line
        {
            X1 = 2,
            Y1 = 2,
            X2 = Box - 2,
            Y2 = Box - 2,
            Stroke = brush,
            StrokeThickness = StrikeThickness,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
        });

        var root = new Grid
        {
            Width = Box,
            Height = Box,
            IsHitTestVisible = false,
        };
        root.Children.Add(inUse);
        root.Children.Add(off);

        return new Lamp(root, inUse, off, label);
    }

    private sealed record Lamp(Grid Root, FontIcon InUse, Grid Off, string Label);
}
