using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Gungun.Settings;
using Windows.UI.ViewManagement;
using WinColor = global::Windows.UI.Color;

namespace Gungun.Controls;

/// <summary>
/// One icon in the settings rail: a 28x28 rounded tile in the section's colour, holding a layered
/// 24x24 vector drawing in the ink that colour can carry.
/// </summary>
/// <remarks>
/// The drawing is not a font glyph. <see cref="SettingsIconArt"/> describes each icon as two to four
/// layers of shapes - a backing plate, the body, a detail - and this control stacks them as separate
/// canvases so each can move on its own: a clock hand turns, a cloud's arrow lifts, keys sink under a
/// finger. Depth is opacity over a single ink, so selecting a row recolours every layer at once
/// instead of swapping artwork.
/// <para>
/// The whole row drives the motion: the settings window calls <see cref="PlayHover"/> from the
/// button's pointer and focus events, so the animation fires from anywhere on the row rather than
/// from the 28 px square. <see cref="MotionAllowed"/> carries Gungun's Hero animations switch, and
/// the OS animation setting is read here, so both silences are respected without touching the row.
/// </para>
/// </remarks>
internal sealed class SettingsIcon : Grid
{
    /// <summary>How much white sits over the tile when the row is hovered or selected.</summary>
    private const double HoverLight = 0.12;

    private const double SelectedLight = 0.2;

    /// <summary>One reader for the OS animation preference, not one per hover.</summary>
    private static readonly UISettings SystemSettings = new();

    private const double Box = 24;
    private const double Tile = 28;
    private const double HoverScale = 1.05;

    private readonly SolidColorBrush _ink;
    private readonly SolidColorBrush _glow = new(WinColor.FromArgb(0x00, 0xFF, 0xFF, 0xFF));
    private readonly Border _wash;
    private readonly CompositeTransform _tile = new() { CenterX = Tile / 2, CenterY = Tile / 2 };
    private readonly List<LayerMotion> _layers = new();
    private Storyboard? _tileHover;
    private Storyboard? _tileRest;
    private bool _selected;
    private bool _hovered;

    public SettingsIcon(SettingsGlyph glyph, ThemeColor accent)
    {
        Width = Tile;
        Height = Tile;
        HorizontalAlignment = HorizontalAlignment.Center;
        VerticalAlignment = VerticalAlignment.Center;
        RenderTransform = _tile;

        // The tile and its ink are solved together: the reference's saturated colours do not all
        // carry a white glyph, so the amber row gets dark ink instead of a glyph that disappears.
        var paint = SettingsChromeCatalogue.Tile(accent);
        _ink = new SolidColorBrush(ToWin(paint.Ink));
        _wash = new Border
        {
            CornerRadius = new CornerRadius(7),
            Background = new SolidColorBrush(ToWin(paint.Background)),
        };

        var art = new Canvas { Width = Box, Height = Box };

        foreach (var layer in SettingsIconArt.Layers(glyph))
        {
            var canvas = new Canvas { Width = Box, Height = Box, Opacity = layer.Opacity };
            var transform = new CompositeTransform { CenterX = Box / 2, CenterY = Box / 2 };
            canvas.RenderTransform = transform;

            foreach (var shape in layer.Shapes)
            {
                // The catalogue marks the pieces it wants painted; the ink replaces the marker so a
                // selection or a hover recolours every layer of the drawing in one assignment.
                if (shape.Fill is not null)
                {
                    shape.Fill = _ink;
                }

                if (shape.Stroke is not null)
                {
                    shape.Stroke = _ink;
                }

                canvas.Children.Add(shape);
            }

            art.Children.Add(canvas);
            _layers.Add(new LayerMotion(transform, layer.Motion));
        }

        // A Grid has no corner radius, and Border is sealed: two children carry the tile and the
        // light that lifts it on hover.
        var glow = new Border { CornerRadius = new CornerRadius(7), Background = _glow };
        Children.Add(_wash);
        Children.Add(glow);
        Children.Add(art);
    }

    /// <summary>
    /// Gungun's own switch. The window hands in the live Hero animations setting, so the toggle that
    /// folds the notch instantly also stops these layers from moving.
    /// </summary>
    public Func<bool>? MotionAllowed { get; set; }

    /// <summary>Paints the selected state: the tile lifts, the row behind it carries the pill.</summary>
    public void SetSelected(bool selected)
    {
        _selected = selected;
        ApplyInk();
    }

    /// <summary>
    /// Plays the hover motion. Called by the whole row - pointer or keyboard focus - not by the
    /// drawing, so the animation fires from anywhere on the button.
    /// </summary>
    public void PlayHover() => Play(forward: true);

    /// <summary>Returns the drawing to rest when the row loses the pointer or the focus.</summary>
    public void PlayRest() => Play(forward: false);

    private void Play(bool forward)
    {
        _hovered = forward;
        ApplyInk();

        if (!Animate())
        {
            // No motion at all rather than a jump to the end pose: the ink still changes, which is
            // what tells a reduced-motion user the row is live.
            _tile.ScaleX = forward ? HoverScale : 1;
            _tile.ScaleY = _tile.ScaleX;

            foreach (var layer in _layers)
            {
                Restore(layer.Transform);
            }

            return;
        }

        if (forward)
        {
            (_tileHover ??= ScaleTo(_tile, HoverScale, 170)).Begin();
        }
        else
        {
            (_tileRest ??= ScaleTo(_tile, 1, 130)).Begin();
        }

        foreach (var layer in _layers)
        {
            if (layer.Motion == IconMotion.None)
            {
                continue;
            }

            if (forward)
            {
                layer.Rest?.Stop();
                (layer.Hover ??= Motion(layer.Transform, layer.Motion, forward: true)).Begin();
            }
            else
            {
                layer.Hover?.Stop();
                (layer.Rest ??= Motion(layer.Transform, layer.Motion, forward: false)).Begin();
            }
        }
    }

    /// <summary>
    /// The glyph keeps its solved ink in every state - recolouring it on hover was how the rail
    /// said "live" when the icons were bare drawings. With a coloured tile behind them, the tile's
    /// brightness carries the state instead, so the icon never swaps contrast as the pointer arrives.
    /// </summary>
    private void ApplyInk()
    {
        var light = _selected ? SelectedLight : _hovered ? HoverLight : 0;
        _glow.Color = WinColor.FromArgb((byte)Math.Round(light * 255), 0xFF, 0xFF, 0xFF);
    }

    private static WinColor ToWin(ThemeColor color) => WinColor.FromArgb(color.A, color.R, color.G, color.B);

    /// <summary>
    /// Motion needs both switches: the OS animation setting (the desktop equivalent of
    /// prefers-reduced-motion) and Gungun's Hero animations.
    /// </summary>
    private bool Animate() => (MotionAllowed?.Invoke() ?? true) && SystemSettings.AnimationsEnabled;

    private static void Restore(CompositeTransform transform)
    {
        transform.ScaleX = 1;
        transform.ScaleY = 1;
        transform.Rotation = 0;
        transform.TranslateX = 0;
        transform.TranslateY = 0;
    }

    /// <summary>One storyboard per layer and direction, built the first time it is played.</summary>
    private static Storyboard Motion(CompositeTransform transform, IconMotion motion, bool forward)
    {
        var board = new Storyboard();
        var duration = new Duration(TimeSpan.FromMilliseconds(forward ? 200 : 150));
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };

        void Add(string property, double to)
        {
            var animation = new DoubleAnimation { To = to, Duration = duration, EasingFunction = ease };
            Storyboard.SetTarget(animation, transform);
            Storyboard.SetTargetProperty(animation, property);
            board.Children.Add(animation);
        }

        switch (motion)
        {
            case IconMotion.Spin:
                Add("Rotation", forward ? 18 : 0);
                break;

            case IconMotion.Lift:
                Add("TranslateY", forward ? -2 : 0);
                break;

            case IconMotion.Drop:
                Add("TranslateY", forward ? 1.6 : 0);
                break;

            case IconMotion.Scale:
                Add("ScaleX", forward ? 1.22 : 1);
                Add("ScaleY", forward ? 1.22 : 1);
                break;
        }

        return board;
    }

    private static Storyboard ScaleTo(CompositeTransform transform, double to, int milliseconds)
    {
        var duration = new Duration(TimeSpan.FromMilliseconds(milliseconds));
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };

        var x = new DoubleAnimation { To = to, Duration = duration, EasingFunction = ease };
        Storyboard.SetTarget(x, transform);
        Storyboard.SetTargetProperty(x, "ScaleX");

        var y = new DoubleAnimation { To = to, Duration = duration, EasingFunction = ease };
        Storyboard.SetTarget(y, transform);
        Storyboard.SetTargetProperty(y, "ScaleY");

        var board = new Storyboard();
        board.Children.Add(x);
        board.Children.Add(y);
        return board;
    }

    /// <summary>A layer's transform, what it does, and the two storyboards built for it.</summary>
    private sealed class LayerMotion(CompositeTransform transform, IconMotion motion)
    {
        public CompositeTransform Transform { get; } = transform;

        public IconMotion Motion { get; } = motion;

        public Storyboard? Hover { get; set; }

        public Storyboard? Rest { get; set; }
    }
}
