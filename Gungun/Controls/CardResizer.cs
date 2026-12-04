using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Gungun.Localization;
using Gungun.Services.Layout;

namespace Gungun.Controls;

/// <summary>What a resize drag settled on, ready to be written to the layout table.</summary>
internal readonly record struct CardSize(double Height, double? Weight);

/// <summary>
/// The grip in the bottom-right corner of a lane card. Pointer capture does the dragging, the size
/// snaps to the 16 DIP grid as it moves, and the result is only written to the database when the
/// pointer comes up - a drag across the grid should not be fifty saves.
/// </summary>
/// <remarks>
/// Height lands on the card itself. Sideways the card is <em>not</em> given a pixel width: the lane
/// is a weighted grid, so the drag changes this card's share and the neighbours give up the rest.
/// That is what keeps every card inside the window at any mix of widths.
/// </remarks>
internal sealed class CardResizer
{
    /// <summary>
    /// The hit area, kept inside the card's own padding. A card pads 12 px at its edge, so a 16 px
    /// grip sits almost entirely in that margin instead of on top of the row that lives there - the
    /// reason the old 20 px grip covered "Add a task..." and the note's Saved row.
    /// </summary>
    private const double HandleSize = 16;

    /// <summary>How far the grip's ink sits from the corner, in the card's padding.</summary>
    private const double GripInset = 1;

    private readonly Border _card;
    private readonly FrameworkElement _handle;
    private readonly Func<double> _weightAtRest;
    private readonly bool _heightOnly;
    private bool _dragging;
    private double _startX;
    private double _startY;
    private double _startHeight;
    private double _startWidth;

    private CardResizer(Border card, string key, Func<double> weightAtRest, bool heightOnly)
    {
        _card = card;
        _weightAtRest = weightAtRest;
        _heightOnly = heightOnly;
        Key = key;

        var content = card.Child;
        card.Child = null;

        var host = new Grid { Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent) };
        host.Children.Add(content);

        var grip = new Microsoft.UI.Xaml.Shapes.Path
        {
            Stroke = new SolidColorBrush(Microsoft.UI.Colors.Black),
            StrokeThickness = 1.4,
            Opacity = 0.28,
            Data = new GeometryGroup
            {
                Children =
                {
                    new LineGeometry { StartPoint = new Point(8, 14), EndPoint = new Point(14, 8) },
                    new LineGeometry { StartPoint = new Point(11, 14), EndPoint = new Point(14, 11) },
                },
            },
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, GripInset, GripInset),
            IsHitTestVisible = false,
        };

        var handle = new Grid
        {
            Width = HandleSize,
            Height = HandleSize,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
        };
        handle.Children.Add(grip);
        ToolTipService.SetToolTip(handle, Loc.T("cardresizer.drag-to-resize-this-card", "Drag to resize this card"));

        // A drag-only affordance is invisible to a screen reader unless it says so, and a name is
        // also what tells the UI Automation tree this corner is a control rather than a decoration.
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(
            handle,
            Loc.T("cardresizer.resize-this-card", "Resize this card"));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(
            handle,
            Loc.T(
                "cardresizer.drag-to-change-the-height-and-width",
                "Drag to change the height and width"));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(handle, "CardGrip:" + key);

        host.Children.Add(handle);
        card.Child = host;
        _handle = handle;

        handle.PointerPressed += OnPointerPressed;
        handle.PointerMoved += OnPointerMoved;
        handle.PointerReleased += OnPointerReleased;
        handle.PointerCanceled += OnPointerReleased;
        handle.PointerCaptureLost += OnPointerReleased;
    }

    /// <summary>Stable name for this card in the layout table: "workspace.tasks" and so on.</summary>
    // (week columns use "week.<day>")
    internal string Key { get; }

    /// <summary>The height the card had before anyone dragged it, which the shell is sized against.</summary>
    internal double Baseline { get; private set; } = CardSizing.DefaultHeight;

    /// <summary>What the user dragged it to, or null while it is still at its natural height.</summary>
    internal double? Height { get; private set; }

    /// <summary>Raised while dragging and once more on release, so the shell can follow.</summary>
    internal event EventHandler? Changed;

    /// <summary>
    /// The card's share of the lane, in the same units the widths were stored in. Null until the
    /// user drags it; the lane then falls back to an even split.
    /// </summary>
    internal double? Weight { get; private set; }

    /// <summary>Raised on release only: the moment worth persisting, with both dimensions.</summary>
    internal event EventHandler<CardSize>? Committed;

    internal static CardResizer Attach(Border card, string key, Func<double> weightAtRest, bool heightOnly = false)
    {
        var resizer = new CardResizer(card, key, weightAtRest, heightOnly);

        // The card's natural height is only known after layout; capture it then, before any drag
        // has had a chance to change it.
        card.Loaded += (_, _) =>
        {
            if (resizer.Height is null && card.ActualHeight > 0)
            {
                resizer.Baseline = card.ActualHeight;
                resizer.Changed?.Invoke(resizer, EventArgs.Empty);
            }
        };

        return resizer;
    }

    /// <summary>Applies a stored height. Anything silly in the database is ignored rather than obeyed.</summary>
    internal void Restore(double stored)
    {
        if (CardSizing.Restore(stored) is not { } height)
        {
            return;
        }

        Height = height;
        _card.Height = height;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Applies a stored weight, clamped to the same range a drag would allow. The card is not
    /// widened here: the lane turns the weight into a star column when it lays the row out.
    /// </summary>
    internal void RestoreWeight(double stored)
    {
        Weight = CardSizing.RestoreWidth(stored);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Takes a share the lane worked out for this card without raising <see cref="Changed"/>: the
    /// lane balances the row in one pass below the drag, it does not re-enter through the grip.
    /// </summary>
    internal void ApplyWeight(double weight) => Weight = weight;

    private void OnPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        _startY = e.GetCurrentPoint(_card).Position.Y;
        _startX = e.GetCurrentPoint(_card).Position.X;
        _startHeight = Height ?? _card.ActualHeight;
        _startWidth = Weight ?? _weightAtRest();

        if (_startHeight <= 0 || (_startWidth <= 0 && !_heightOnly))
        {
            return;
        }

        _dragging = _handle.CapturePointer(e.Pointer);
        e.Handled = true;
    }

    private void OnPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!_dragging)
        {
            return;
        }

        var point = e.GetCurrentPoint(_card).Position;
        var height = CardSizing.During(_startHeight, point.Y - _startY);

        // A week column's width is the board's business, not the grip's: its days are a fixed
        // measure and a dragged column would push the rest off the strip.
        var weight = _heightOnly && Weight is { } kept ? kept : CardSizing.DuringWidth(_startWidth, point.X - _startX);

        var sameHeight = Height is { } current && Math.Abs(current - height) < 0.5;
        var sameWeight = Weight is { } currentWeight && Math.Abs(currentWeight - weight) < 0.5;

        if (sameHeight && sameWeight)
        {
            return;
        }

        Height = height;
        Weight = weight;
        _card.Height = height;
        Changed?.Invoke(this, EventArgs.Empty);
        e.Handled = true;
    }

    private void OnPointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (!_dragging)
        {
            return;
        }

        _dragging = false;
        _handle.ReleasePointerCapture(e.Pointer);
        e.Handled = true;

        if (Height is { } height)
        {
            Committed?.Invoke(this, new CardSize(height, Weight));
        }
    }
}
