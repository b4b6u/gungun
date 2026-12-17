using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Gungun.Localization;
using Gungun.Services;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.UI;

namespace Gungun.Pro.Shelf;

/// <summary>
/// The shelf itself: a row of cards, one per path, each of which can be handed back out to another
/// application. Everything here is a reference - the view never copies or moves a file, so taking
/// something off the shelf is exactly as safe as putting it there.
/// </summary>
public sealed partial class ShelfView : UserControl
{
    private const double CardWidth = 178;
    private const double CardHeight = 118;

    private static readonly Color CardFill = Color.FromArgb(0xF4, 0xFF, 0xFF, 0xFF);
    private static readonly Color CardInk = Color.FromArgb(0xFF, 0x14, 0x17, 0x15);
    private static readonly Color CardMuted = Color.FromArgb(0xA6, 0x14, 0x17, 0x15);

    private readonly ShelfStore _store;

    internal ShelfView(ShelfStore store)
    {
        _store = store;
        InitializeComponent();

        // The store outlives every view that shows it, and the shell reuses this one, so the
        // subscription is deliberately never removed.
        _store.Changed += OnStoreChanged;
        Build();
    }

    private void OnStoreChanged(object? sender, EventArgs e) => Build();

    private void OnClearClick(object sender, RoutedEventArgs e) => _store.Clear();

    private void Build()
    {
        Board.Children.Clear();

        var items = _store.Items;
        // The title already says "Shelf": the count is a suffix, not a second noun.
        CountLabel.Text = "· " + items.Count.ToString(System.Globalization.CultureInfo.CurrentCulture);
        ClearButton.Visibility = items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        if (items.Count == 0)
        {
            Board.Children.Add(BuildEmptyState());
            return;
        }

        foreach (var item in items)
        {
            Board.Children.Add(BuildCard(item));
        }
    }

    /// <summary>The state a new shelf is in, which is where most people will meet it.</summary>
    private FrameworkElement BuildEmptyState()
    {
        var stack = new StackPanel { Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        stack.Children.Add(new TextBlock
        {
            Text = Loc.T("shelf.nothing-on-the-shelf", "Nothing on the shelf"),
            FontSize = 15,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Color.FromArgb(0xE6, 0xFF, 0xFF, 0xFF)),
            HorizontalAlignment = HorizontalAlignment.Center,
        });
        stack.Children.Add(new TextBlock
        {
            Text = Loc.T(
                "shelf.empty-hint",
                "Drag files or folders onto the top edge of the screen and they will wait here."),
            FontSize = 12,
            Foreground = new SolidColorBrush(Color.FromArgb(0x8C, 0xFF, 0xFF, 0xFF)),
            HorizontalAlignment = HorizontalAlignment.Center,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            MaxLines = 2,
        });

        // No outline or fill: the shelf tray itself is already the shell glass, so an extra
        // rounded rectangle here reads as a second surface pasted on top of it.
        return new Border
        {
            Width = 460,
            Height = CardHeight,
            Padding = new Thickness(18, 0, 18, 0),
            Background = new SolidColorBrush(Colors.Transparent),
            BorderThickness = new Thickness(0),
            Child = stack,
        };
    }

    private FrameworkElement BuildCard(ShelfItem item)
    {
        var glyph = new FontIcon
        {
            Glyph = item.Glyph,
            FontSize = 15,
            Foreground = new SolidColorBrush(CardInk),
            VerticalAlignment = VerticalAlignment.Top,
        };

        var name = new TextBlock
        {
            Text = item.Name,
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(CardInk),
            TextWrapping = TextWrapping.Wrap,
            MaxLines = 2,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };

        var kind = new TextBlock
        {
            Text = item.Exists ? item.Kind : $"{item.Kind} · missing",
            FontSize = 11,
            Foreground = new SolidColorBrush(CardMuted),
            TextTrimming = TextTrimming.CharacterEllipsis,
        };

        var caption = new TextBlock
        {
            Text = item.Caption,
            FontSize = 11,
            Foreground = new SolidColorBrush(CardMuted),
        };

        var header = new Grid { ColumnSpacing = 8 };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.Children.Add(glyph);
        Grid.SetColumn(name, 1);
        header.Children.Add(name);

        var body = new StackPanel
        {
            Spacing = 2,
            Children = { header, kind, caption },
        };

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 2,
            HorizontalAlignment = HorizontalAlignment.Right,
            Children =
            {
                IconAction(item, "\uE8C8", "Copy path", () => _ = CopyPathAsync(item)),
                IconAction(item, "\uE838", "Show in Explorer", () => Reveal(item)),
                IconAction(item, "\uE74D", "Take off the shelf", () => _store.Remove(item.Id)),
            },
        };

        var layout = new Grid { RowSpacing = 0 };
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.Children.Add(body);
        Grid.SetRow(actions, 1);
        layout.Children.Add(actions);

        var card = new Border
        {
            Width = CardWidth,
            Height = CardHeight,
            Padding = new Thickness(11, 9, 8, 6),
            CornerRadius = new CornerRadius(10),
            Background = new SolidColorBrush(CardFill),
            Opacity = item.Exists ? 1 : 0.55,
            CanDrag = item.Exists,
            Child = layout,
        };

        AutomationProperties.SetName(card, $"{item.Name}, {item.Kind}");
        ToolTipService.SetToolTip(card, item.Path);
        card.DragStarting += OnDragStarting;

        card.DataContext = item;
        card.DoubleTapped += (_, _) => Open(item);

        return card;
    }

    private static Button IconAction(ShelfItem item, string glyph, string label, Action click)
    {
        var button = new Button
        {
            Width = 22,
            Height = 22,
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(11),
            Background = new SolidColorBrush(Colors.Transparent),
            BorderThickness = new Thickness(0),
            Content = new FontIcon
            {
                Glyph = glyph,
                FontSize = 11,
                Foreground = new SolidColorBrush(CardMuted),
            },
        };

        AutomationProperties.SetName(button, $"{label}: {item.Name}");
        ToolTipService.SetToolTip(button, label);
        button.Click += (_, _) => click();

        return button;
    }

    /// <summary>
    /// Hands the card back to Windows as a real file, so any drop target that accepts a file from
    /// Explorer accepts one from the shelf - Explorer, a mail client, an upload field, an image
    /// editor. The item is left on the shelf: dragging is a copy, not a move.
    /// </summary>
    private async void OnDragStarting(UIElement sender, DragStartingEventArgs args)
    {
        if (sender is not FrameworkElement { DataContext: ShelfItem item } || !item.Exists)
        {
            args.Cancel = true;
            return;
        }

        var deferral = args.GetDeferral();

        try
        {
            IStorageItem storage = item.IsFolder
                ? await StorageFolder.GetFolderFromPathAsync(item.Path)
                : await StorageFile.GetFileFromPathAsync(item.Path);

            args.Data.SetStorageItems(new[] { storage });
            args.Data.RequestedOperation = DataPackageOperation.Copy;
            args.Data.Properties.Title = item.Name;
        }
        catch (Exception ex) when (ex is COMException or FileNotFoundException or UnauthorizedAccessException)
        {
            // Moved or locked since the card was drawn; there is nothing to hand over.
            args.Cancel = true;
        }
        finally
        {
            deferral.Complete();
        }
    }

    private static async Task CopyPathAsync(ShelfItem item)
    {
        var copied = await ClipboardWriter.SetTextAsync(item.Path);
        AppLogger.Log(copied
            ? $"Copied a shelf path: {item.Path}"
            : $"The clipboard refused a shelf path: {item.Path}");
    }

    /// <summary>Opens a folder in Explorer, or selects a file in the folder that holds it.</summary>
    private static void Reveal(ShelfItem item)
    {
        try
        {
            Process.Start(item.IsFolder
                ? new ProcessStartInfo("explorer.exe", $"\"{item.Path}\"") { UseShellExecute = true }
                : new ProcessStartInfo("explorer.exe", $"/select,\"{item.Path}\"") { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            AppLogger.Log($"Explorer could not show {item.Path}", ex);
        }
    }

    /// <summary>
    /// Opens a folder, or a document whose type is on the shelf's open list. Anything else is
    /// revealed instead: a dropped .exe, .lnk or .bat must not run because a card was double-clicked.
    /// </summary>
    private static void Open(ShelfItem item)
    {
        if (!item.MayOpen)
        {
            Reveal(item);
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(item.Path) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            AppLogger.Log($"Nothing could open {item.Path}", ex);
        }
    }
}
