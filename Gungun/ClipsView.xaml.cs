using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Shapes;
using Gungun.Pro.Clips;
using Gungun.Services;
using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;
using Windows.Graphics;
using Windows.Storage;
using Windows.UI;
using Gungun.Localization;

namespace Gungun;

/// <summary>
/// The clip line. Cards are pegged to a rope in capture order, newest on the left, and every action
/// the footer advertises works on the card it is pointed at: one click copies, two opens, drag hands
/// the clip to another app.
/// </summary>
public sealed partial class ClipsView : UserControl
{
    private const double CardWidth = 210;
    private const double CardHeight = 150;

    private static readonly Color PinBody = Color.FromArgb(0xFF, 0xD9, 0xB7, 0x86);
    private static readonly Color RopeTone = Color.FromArgb(0xFF, 0xBF, 0xAE, 0x8E);
    private static readonly Color MutedText = Color.FromArgb(0x8C, 0xFF, 0xFF, 0xFF);
    private static readonly Color PinShade = Color.FromArgb(0xFF, 0xA8, 0x84, 0x57);
    private static readonly Color CardPaper = Color.FromArgb(0xFF, 0xFA, 0xFA, 0xF7);
    private static readonly Color CardNote = Color.FromArgb(0xFF, 0xF4, 0xEE, 0xB4);
    private static readonly Color CardInk = Color.FromArgb(0xFF, 0x1A, 0x1A, 0x1A);

    /// <summary>The shot action's fill, and the two shades its hover and press states use.</summary>
    private static readonly Color DarkPill = Color.FromArgb(0xE6, 0x11, 0x13, 0x12);

    private static readonly Color DarkPillHot = Color.FromArgb(0xF2, 0x1E, 0x23, 0x1F);

    private static readonly Color DarkPillPressed = Color.FromArgb(0xFF, 0x2B, 0x31, 0x2C);

    /// <summary>Copy, then the tick that says the click landed. Both are Segoe Fluent glyphs.</summary>
    private const string CopyGlyph = "";

    private const string CopiedGlyph = "";

    private readonly ClipStore _store;
    private readonly ClipboardWatcher _watcher;
    private readonly ClipOcrService? _ocr;

    internal ClipsView(ClipStore store, ClipboardWatcher watcher, ClipOcrService? ocr = null)
    {
        InitializeComponent();

        _store = store;
        _watcher = watcher;
        _ocr = ocr;

        if (_ocr is not null)
        {
            // A shot that has just been read grows its action, so the board follows the recognizer.
            _ocr.StateChanged += OnStoreChanged;
        }

        Root.Background = ThemeBrushes.Of("GungunShellBrush", Color.FromArgb(0xFF, 0x05, 0x05, 0x06));

        _store.Changed += OnStoreChanged;

        // The line is wider than the window as soon as there are more than four clips, so the row
        // gets the same "there is more" chevron the week board has.
        BoardScroll.ViewChanged += (_, _) => UpdateScrollHint();
        BoardScroll.SizeChanged += (_, _) => UpdateScrollHint();
        Board.SizeChanged += (_, _) => UpdateScrollHint();
        Loaded += (_, _) => UpdateScrollHint();

        Build();
    }

    /// <summary>Shows the row's chevron only while the clips actually overflow.</summary>
    private void UpdateScrollHint()
    {
        // ScrollableWidth is only meaningful once the scroll viewer has measured, and the row is
        // rebuilt whenever a clip arrives - so the overflow is taken as whichever of the two
        // measurements is larger, and the chevron follows either signal.
        var overflow = Math.Max(BoardScroll.ScrollableWidth, Board.ActualWidth - BoardScroll.ViewportWidth);
        BoardScrollHint.Visibility = overflow > 1 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnScrollBoardClick(object sender, RoutedEventArgs e)
    {
        // One card at a time: a bigger jump skips the card that was on the edge.
        var step = CardWidth + 18;
        var target = Math.Min(BoardScroll.ScrollableWidth, BoardScroll.HorizontalOffset + step);
        BoardScroll.ChangeView(target, null, null);
        UpdateScrollHint();
    }

    private void OnStoreChanged(object? sender, EventArgs e) => Build();

    private void Build()
    {
        var muted = ThemeBrushes.Of("GungunShellTextMutedBrush", MutedText);
        CountLabel.Foreground = muted;
        HintLabel.Foreground = muted;
        FooterLabel.Foreground = muted;
        ClearButton.Foreground = muted;

        // The title already says "Clips", so the count is a suffix rather than a second sentence -
        // "Clips 50 clips" said the word twice in a row.
        CountLabel.Text = "· " + _store.Items.Count.ToString(System.Globalization.CultureInfo.CurrentCulture);
        Board.Children.Clear();

        if (_store.Items.Count == 0)
        {
            Board.Children.Add(new TextBlock
            {
                Text = Loc.T("clipsview.nothing-yet", "Nothing on the line yet. Copy something and it will appear here."),
                Foreground = ThemeBrushes.Of("GungunShellTextMutedBrush", MutedText),
                FontSize = 13,
                Margin = new Thickness(0, 120, 0, 0),
            });

            UpdateScrollHint();
            return;
        }

        foreach (var clip in _store.Items)
        {
            Board.Children.Add(BuildCard(clip));
        }

        UpdateScrollHint();
    }

    private FrameworkElement BuildCard(ClipItem clip)
    {
        var stack = new StackPanel { Width = CardWidth, Spacing = 0 };

        // The peg first, then the rope across it. In that order every card's peg is drawn and the
        // rope passes through the pinch, which is the whole visual joke - drawn the other way round
        // the peg covered the line and the first card of a freshly built row could come up with the
        // line painted over an invisible peg.
        var pin = new StackPanel
        {
            Orientation = Orientation.Vertical,
            HorizontalAlignment = HorizontalAlignment.Center,
            Spacing = 0,
            Margin = new Thickness(0, 6, 0, -24),
        };
        pin.Children.Add(new Border
        {
            Width = 7,
            Height = 9,
            Background = ThemeBrushes.Of("GungunChipBrush", PinShade),
            CornerRadius = new CornerRadius(2),
        });
        pin.Children.Add(new Border
        {
            Width = 11,
            Height = 20,
            Background = ThemeBrushes.Of("GungunDeepGreenBrush", PinBody),
            CornerRadius = new CornerRadius(3),
        });
        stack.Children.Add(pin);

        // The line the clips hang from: one taut strand of rope behind every peg, at the same
        // height in every card so the cards read as a row rather than a grid.
        stack.Children.Add(new Border
        {
            Width = CardWidth,
            Height = 2,
            Margin = new Thickness(0, 20, 0, 0),
            Background = ThemeBrushes.Of("GungunShellTextMutedBrush", RopeTone),
        });

        var card = BuildCardSurface(clip);

        var host = new Grid();
        host.Children.Add(card);
        host.CanDrag = true;
        host.Tapped += (_, e) =>
        {
            e.Handled = true;
            _ = CopyAsync(clip);
        };
        host.DoubleTapped += async (_, e) =>
        {
            e.Handled = true;
            await ShowPreviewAsync(clip);
        };
        host.DragStarting += async (_, e) => await OnDragStartingAsync(e, clip);

        stack.Children.Add(host);
        stack.Children.Add(new TextBlock
        {
            Text = clip.Caption,
            FontSize = 11,
            Foreground = ThemeBrushes.Of("GungunShellTextMutedBrush", MutedText),
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 10, 0, 0),
        });

        return stack;
    }

    private FrameworkElement BuildCardSurface(ClipItem clip)
    {
        var isText = clip.Kind == ClipKind.Text;
        var border = new Border
        {
            Width = CardWidth,
            Height = CardHeight,
            CornerRadius = new CornerRadius(10),
            Background = isText
                ? ThemeBrushes.Of("GungunButterCardBrush", CardNote)
                : clip.Kind == ClipKind.Link
                    ? ThemeBrushes.Of("GungunMintCardBrush", CardPaper)
                    : ThemeBrushes.Of("GungunShellTextBrush", CardPaper),
            BorderThickness = new Thickness(1),
            BorderBrush = ThemeBrushes.Of("GungunGridBrush", Color.FromArgb(0x22, 0, 0, 0)),
        };

        if (clip.Kind == ClipKind.Image && clip.HasImage)
        {
            var image = new Image
            {
                Stretch = Stretch.UniformToFill,
                Source = new BitmapImage(new Uri(_store.ThumbnailOf(clip))),
            };

            var surface = new Grid();
            surface.Children.Add(image);

            if (clip.HasOcrText)
            {
                surface.Children.Add(BuildCopyTextAction(clip));
            }
            else if (_ocr?.IsReading(clip.Id) == true)
            {
                surface.Children.Add(BuildReadingBadge());
            }

            border.Child = surface;
            return border;
        }

        if (clip.Kind == ClipKind.Link)
        {
            // Link cards borrow the browser's shape: a globe mark and the host that was copied.
            var link = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Spacing = 10,
            };
            link.Children.Add(new FontIcon
            {
                Glyph = "\uE774",
                FontSize = 34,
                Foreground = ThemeBrushes.Of("GungunInkFaintBrush", CardInk),
                HorizontalAlignment = HorizontalAlignment.Center,
            });
            link.Children.Add(new TextBlock
            {
                Text = clip.Domain ?? clip.Preview,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = ThemeBrushes.Of("GungunInkBrush", CardInk),
                HorizontalAlignment = HorizontalAlignment.Center,
            });
            border.Child = link;
            return border;
        }

        border.Padding = new Thickness(14);
        border.Child = new TextBlock
        {
            Text = clip.Preview,
            FontSize = 13,
            LineHeight = 19,
            Foreground = ThemeBrushes.Of("GungunInkBrush", CardInk),
            TextWrapping = TextWrapping.Wrap,
            MaxLines = 5,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };

        return border;
    }

    /// <summary>
    /// The action a read shot grows: "Copy Text" over the bottom of its thumbnail. It sits on a
    /// soft scrim because the thing underneath is a photograph of somebody's screen and may be any
    /// colour at all.
    /// </summary>
    private FrameworkElement BuildCopyTextAction(ClipItem clip)
    {
        var glyph = new FontIcon
        {
            Glyph = CopyGlyph,
            FontSize = 10,
            Foreground = new SolidColorBrush(Colors.White),
        };

        var label = new TextBlock
        {
            Text = Loc.T("clipsview.copy-text", "Copy Text"),
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Colors.White),
        };

        var button = new Button
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 9),
            Padding = new Thickness(9, 4, 10, 4),
            Background = new SolidColorBrush(DarkPill),
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(10),
            UseSystemFocusVisuals = false,
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Children = { glyph, label },
            },
        };

        // The template repaints the fill on hover and press, which would put white ink on grey
        // over a photograph; the pill keeps its own dark fill in every state instead.
        button.Resources["ButtonBackgroundPointerOver"] = new SolidColorBrush(DarkPillHot);
        button.Resources["ButtonBackgroundPressed"] = new SolidColorBrush(DarkPillPressed);
        button.Resources["ButtonBorderBrushPointerOver"] = new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));
        button.Resources["ButtonBorderBrushPressed"] = new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));
        button.Resources["ButtonForegroundPointerOver"] = new SolidColorBrush(Colors.White);
        button.Resources["ButtonForegroundPressed"] = new SolidColorBrush(Colors.White);

        AutomationProperties.SetName(button, Loc.T("clipsview.copy-the-text-in-this-shot", "Copy the text in this shot"));
        ToolTipService.SetToolTip(
            button,
            Loc.T(
                "clipsview.copy-the-text-in-this-shot-summary",
                "Copy the text in this shot: {summary}",
                new { summary = OcrText.Summary(clip.OcrText) }));

        button.Click += async (_, _) =>
        {
            if (await _watcher.CopyTextAsync(clip.OcrText ?? string.Empty))
            {
                Flash(glyph, label, CopiedGlyph, Loc.T("clipsview.copied", "Copied"));
            }
            else
            {
                Flash(glyph, label, CopyGlyph, Loc.T("clipsview.clipboard-busy", "Clipboard busy"));
            }
        };

        return Overlay(button);
    }

    /// <summary>Quietly says the recognizer is busy, so a shot with no action yet is not a mystery.</summary>
    private FrameworkElement BuildReadingBadge()
    {
        var badge = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 9),
            Padding = new Thickness(9, 4, 10, 4),
            Background = new SolidColorBrush(Color.FromArgb(0x99, 0x11, 0x13, 0x12)),
            CornerRadius = new CornerRadius(10),
            Child = new TextBlock
            {
                Text = Loc.T("clipsview.reading-text", "Reading text…"),
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF)),
            },
        };

        return Overlay(badge);
    }

    /// <summary>Puts an action at the foot of the thumbnail with a scrim behind it.</summary>
    private static FrameworkElement Overlay(FrameworkElement action)
    {
        var scrim = new Border
        {
            Height = 46,
            VerticalAlignment = VerticalAlignment.Bottom,
            Background = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(0, 1),
                GradientStops =
                {
                    new GradientStop { Color = Color.FromArgb(0x00, 0x00, 0x00, 0x00), Offset = 0 },
                    new GradientStop { Color = Color.FromArgb(0x59, 0x00, 0x00, 0x00), Offset = 1 },
                },
            },
        };

        var host = new Grid();
        host.Children.Add(scrim);
        host.Children.Add(action);
        return host;
    }

    /// <summary>Turns the action into a confirmation for a moment, so the click is visibly done.</summary>
    private static void Flash(FontIcon glyph, TextBlock label, string flashGlyph, string flashText)
    {
        glyph.Glyph = flashGlyph;
        label.Text = flashText;

        var queue = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
        var timer = queue.CreateTimer();
        timer.Interval = TimeSpan.FromMilliseconds(1300);
        timer.IsRepeating = false;
        timer.Tick += (_, _) =>
        {
            glyph.Glyph = CopyGlyph;
            label.Text = Loc.T("clipsview.copy-text", "Copy Text");
        };
        timer.Start();
    }

    private async Task CopyAsync(ClipItem clip)
    {
        if (clip.Kind == ClipKind.Image && clip.HasImage)
        {
            await _watcher.CopyImageAsync(_store.PathOf(clip));
            return;
        }

        await _watcher.CopyTextAsync(clip.Text ?? string.Empty);
    }

    private async Task ShowPreviewAsync(ClipItem clip)
    {
        FrameworkElement content;

        if (clip.Kind == ClipKind.Image && clip.HasImage)
        {
            content = new Image
            {
                Source = new BitmapImage(new Uri(_store.PathOf(clip))),
                Stretch = Stretch.Uniform,
                MaxHeight = 460,
            };
        }
        else
        {
            content = new ScrollViewer
            {
                MaxHeight = 420,
                Content = new TextBlock
                {
                    Text = clip.Text ?? string.Empty,
                    IsTextSelectionEnabled = true,
                    TextWrapping = TextWrapping.Wrap,
                    FontSize = 13,
                },
            };
        }

        var dialog = new ContentDialog
        {
            Title = clip.Kind == ClipKind.Link ? clip.Domain! : clip.Caption,
            Content = content,
            PrimaryButtonText = Loc.T("common.copy", "Copy"),
            CloseButtonText = Loc.T("common.close", "Close"),
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = Content.XamlRoot,
        };

        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            await CopyAsync(clip);
        }
    }

    private async Task OnDragStartingAsync(DragStartingEventArgs e, ClipItem clip)
    {
        var deferral = e.GetDeferral();
        try
        {
            e.Data.RequestedOperation = DataPackageOperation.Copy;

            if (clip.Kind == ClipKind.Image && clip.HasImage)
            {
                var file = await StorageFile.GetFileFromPathAsync(_store.PathOf(clip));
                e.Data.SetStorageItems(new[] { file });
                e.Data.Properties.Title = System.IO.Path.GetFileName(_store.PathOf(clip));
            }
            else if (clip.Text is { } text)
            {
                e.Data.SetText(text);
                if (clip.Kind == ClipKind.Link && Uri.TryCreate(text, UriKind.Absolute, out var uri))
                {
                    e.Data.SetWebLink(uri);
                }
            }
        }
        finally
        {
            deferral.Complete();
        }
    }

    private void OnClearClick(object sender, RoutedEventArgs e) => _store.Clear();
}
