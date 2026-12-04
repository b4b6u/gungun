using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Gungun.Controls;
using Gungun.Pro.Week;
using Gungun.Services;
using Gungun.ViewModels;
using Windows.ApplicationModel.DataTransfer;
using Windows.Graphics;
using Windows.UI;
using Gungun.Localization;

namespace Gungun;

/// <summary>
/// The week board. Columns are built in code rather than declared, because the board is rebuilt on
/// every drop and every week change and because dropping needs a live element to attach to. The
/// layout mirrors the shipped look: the inbox first, then today highlighted, then the days after it.
/// </summary>
public sealed partial class WeekView : UserControl
{
    private const double ColumnWidth = 218;
    private const double ColumnMinHeight = 380;

    /// <summary>Reserved on every column, so highlighting one never reflows it.</summary>
    private const double HighlightThickness = 1.2;
    private const double BoardPadding = 12;

    private static readonly Color Ink = Color.FromArgb(0xFF, 0xF3, 0xF6, 0xF4);
    private static readonly Color MutedInk = Color.FromArgb(0x99, 0xFF, 0xFF, 0xFF);
    private static readonly Color Card = Color.FromArgb(0xFF, 0x14, 0x14, 0x15);
    private static readonly Color TodayCard = Color.FromArgb(0xFF, 0xB7, 0xD9, 0xC0);
    private static readonly Color TodayInk = Color.FromArgb(0xFF, 0x16, 0x24, 0x1B);
    private static readonly Color RingStroke = Color.FromArgb(0x8A, 0x4C, 0x5C, 0x50);

    /// <summary>Fallbacks only: the shipped values live in Theme.xaml and are repainted in place.</summary>
    private static readonly Color ColumnSurface = Color.FromArgb(0xFF, 0x0C, 0x0D, 0x0F);
    private static readonly Color ScrimTone = Color.FromArgb(0x80, 0x05, 0x05, 0x07);
    private static readonly Color HeaderTone = Color.FromArgb(0xB8, 0x0B, 0x0B, 0x0C);

    /// <summary>The idle outline, shared so a drag does not allocate a brush per event.</summary>
    private static readonly Brush NoOutline = new SolidColorBrush(Colors.Transparent);

    private readonly WeekViewModel _viewModel;
    private readonly WorkspaceViewModel _workspace;

    /// <summary>One grip per column, keyed "week.inbox" or "week.2026-11-21".</summary>
    private readonly Dictionary<string, CardResizer> _resizers = new(StringComparer.Ordinal);

    /// <summary>The columns currently on the board, so a viewport change can re-fit them.</summary>
    private readonly List<Border> _columns = new();

    /// <summary>Guards the fit against the size change its own assignment would raise.</summary>
    private bool _fitting;

    internal WeekView(WorkspaceViewModel workspace)
    {
        InitializeComponent();

        _viewModel = new WeekViewModel(workspace);
        _workspace = workspace;

        PaintSurfaces();
        Build();

        // The board's columns are fitted to the viewport, so their bottom corners are always the
        // card's own radius rather than a chop at the window edge. A resize is the one thing that
        // changes that measurement.
        // Both matter: the viewport changes when the shell is resized, and the root changes when the
        // user switches tabs (the board is built before it has ever been measured).
        BoardScroll.SizeChanged += (_, _) => FitColumns();
        Root.SizeChanged += (_, _) => FitColumns();

        // The chevron follows the same two signals as the fit, plus the board's own width: the
        // columns are rebuilt on every week and filter change, and the extent is only known after
        // that layout pass.
        BoardScroll.SizeChanged += (_, _) => UpdateScrollHint();
        Board.SizeChanged += (_, _) => UpdateScrollHint();
        BoardScroll.ViewChanged += (_, _) => UpdateScrollHint();
        Loaded += (_, _) => FitColumns();
        Loaded += (_, _) => UpdateScrollHint();
        AppearanceService.Changed += OnAppearanceChanged;
    }

    /// <summary>Re-reads the workspace. Called every time the tab comes back into view.</summary>
    internal void Refresh() => Build();

    /// <summary>A palette or clarity change repaints the two washes the board sits on.</summary>
    private void OnAppearanceChanged(object? sender, EventArgs e) => PaintSurfaces();

    /// <summary>Rebuilds the whole board: five columns of a few rows each, so this is not worth optimising.</summary>
    private void Build()
    {
        RangeLabel.Text = _viewModel.RangeText;

        Board.Children.Clear();
        _columns.Clear();
        _resizers.Clear();
        BuildFilters();

        Board.Children.Add(BuildColumn("Inbox", string.Empty, _viewModel.InboxCountText, _viewModel.Inbox.ToList(), null, false, "week.inbox"));
        foreach (var day in _viewModel.Days)
        {
            Board.Children.Add(BuildColumn(
                day.Label,
                day.DateLabel,
                day.CountText,
                day.Tasks.ToList(),
                day.Date,
                day.IsToday,
                "week." + day.Date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)));
        }

        FitColumns();
        UpdateScrollHint();
    }

    /// <summary>
    /// Sizes every column to the visible height, so the board looks like cards on the desktop rather
    /// than a column of text cut off by the window edge. A column the user has dragged keeps its own
    /// height: their choice outranks the fit.
    /// </summary>
    private void FitColumns()
    {
        if (_fitting)
        {
            return;
        }

        // Before the first layout pass the viewport has no height; the board then keeps its own
        // minimum rather than collapsing to nothing.
        var available = BoardScroll.ActualHeight - Board.Padding.Top - Board.Padding.Bottom;
        if (double.IsNaN(available) || available < 160)
        {
            available = ColumnMinHeight;
        }

        _fitting = true;
        try
        {
            foreach (var column in _columns)
            {
                var key = column.Tag as string;
                if (key is not null && _resizers.TryGetValue(key, out var resizer) && resizer.Height is not null)
                {
                    continue;
                }

                if (Math.Abs(column.Height - available) > 0.5)
                {
                    column.Height = available;
                }
            }
        }
        finally
        {
            _fitting = false;
        }
    }

    /// <summary>
    /// The filter chips: one per category plus "All". Quiet when there are none, rather than a row of
    /// dead buttons a free install has no way to fill.
    /// </summary>
    private void BuildFilters()
    {
        FilterBar.Children.Clear();
        FilterBar.Children.Add(BuildFilterChip(null, "All"));

        foreach (var category in _viewModel.Categories)
        {
            FilterBar.Children.Add(BuildFilterChip(category.Id, category.Name));
        }

        if (_viewModel.Categories.Count == 0)
        {
            FilterBar.Children.Add(new TextBlock
            {
                Text = Loc.T("weekview.no-categories", "No categories yet - add them in Settings."),
                FontSize = 11,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = ThemeBrushes.Of("GungunShellTextMutedBrush", MutedInk),
            });
        }
    }

    private Button BuildFilterChip(Guid? id, string label)
    {
        var selected = _viewModel.SelectedCategoryId == id;

        var chip = new Button
        {
            // A chip is a capsule with its label centred in it. The button's own 32 px minimum was
            // taller than the capsule, so the label was clipped top and bottom by a shape smaller
            // than the control inside it: the minimum is stood down and the height set instead.
            Content = new TextBlock
            {
                Text = label,
                FontSize = 11,
                VerticalAlignment = VerticalAlignment.Center,
            },
            MinHeight = 0,
            Height = 24,
            Padding = new Thickness(12, 0, 12, 0),
            VerticalContentAlignment = VerticalAlignment.Center,
            CornerRadius = new CornerRadius(12),
            BorderThickness = new Thickness(0),
            Background = selected
                ? ThemeBrushes.Of("GungunChipActiveBrush", Ink)
                : ThemeBrushes.Of("GungunChipBrush", Ink),

            // The strong chip is a light pill in every palette, so its label comes from the
            // matching token rather than the card ink (which is light on the deep palettes).
            Foreground = selected
                ? ThemeBrushes.Of("GungunChipStrongTextBrush", Ink)
                : ThemeBrushes.Of("GungunInkBrush", Ink),
        };

        chip.Click += (_, _) =>
        {
            _viewModel.SelectCategory(id);
            Build();
        };

        return chip;
    }

    private Border BuildColumn(
        string label,
        string dateLabel,
        string countText,
        IReadOnlyList<TaskRow> tasks,
        DateTime? dropDate,
        bool isToday,
        string key)
    {
        // Today wears the theme's accent card and the ink that goes on it; the other days wear the
        // shell's own text on a faint wash, so a board built for Paper still reads in Obsidian.
        // Every column is a surface, not a hole. A 8 % wash was see-through enough that a light
        // window behind the shell wrote straight through the board's text, so the off-today columns
        // take the same near-opaque fill the workspace cards use.
        var cardBrush = isToday
            ? ThemeBrushes.Of("GungunMintCardBrush", TodayCard)
            : ThemeBrushes.Of("GungunWeekColumnBrush", ColumnSurface);
        var ink = isToday
            ? ThemeBrushes.Of("GungunInkBrush", TodayInk)
            : ThemeBrushes.Of("GungunShellTextBrush", Ink);
        var muted = isToday
            ? ThemeBrushes.Of("GungunInkMutedBrush", Color.FromArgb(0x99, 0x16, 0x24, 0x1B))
            : ThemeBrushes.Of("GungunShellTextMutedBrush", MutedInk);

        // The drop highlight is the column's own ink rather than a hand-picked green: dark on
        // today's pastel card, pale on the shell-dark columns, so one rule reads on both.
        var dropOutline = ThemeBrushes.Of("GungunInkFaintBrush", Color.FromArgb(0x59, 0x16, 0x24, 0x1B));

        var header = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var title = new TextBlock
        {
            Text = label,
            FontSize = 16,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground = ink,
            VerticalAlignment = VerticalAlignment.Center,
        };

        var day = new TextBlock
        {
            Text = dateLabel,
            FontSize = 11,
            Foreground = muted,
            Margin = new Thickness(8, 2, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        Grid.SetColumn(day, 1);

        var count = new TextBlock
        {
            Text = countText,
            FontSize = 11,
            Foreground = muted,
            VerticalAlignment = VerticalAlignment.Center,
        };
        Grid.SetColumn(count, 2);

        header.Children.Add(title);
        header.Children.Add(day);
        header.Children.Add(count);

        // The rows scroll inside the column instead of stretching it: the column's height is the
        // board's, so a busy day must not turn the card into something taller than its own corners.
        var rows = new StackPanel { Spacing = 0 };
        foreach (var row in tasks)
        {
            rows.Children.Add(BuildTaskRow(row, isToday, ink, muted));
        }

        var rowScroller = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            HorizontalScrollMode = ScrollMode.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollMode = ScrollMode.Auto,
            Content = rows,
        };

        var stack = new Grid();
        stack.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        stack.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        stack.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        stack.Children.Add(header);
        Grid.SetRow(rowScroller, 1);
        stack.Children.Add(rowScroller);

        var add = new Button
        {
            Content = Loc.T("weekview.add-task", "+ Add task"),
            FontSize = 12,
            Foreground = muted,
            Background = new SolidColorBrush(Colors.Transparent),
            BorderThickness = new Thickness(0),
            Padding = new Thickness(0, 10, 0, 4),
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        add.Click += async (_, _) => await PromptAddAsync(dropDate);
        add.Margin = new Thickness(0, 0, 0, 14);
        Grid.SetRow(add, 2);
        stack.Children.Add(add);

        var border = new Border
        {
            Width = ColumnWidth,
            Padding = new Thickness(14),
            CornerRadius = new CornerRadius(16),
            Background = cardBrush,
            Child = stack,
            Tag = key,

            // The outline is reserved at its highlighted thickness and simply not painted:
            // swapping 0 for 1.2 on hover would change the column's inside and shuffle its text.
            BorderThickness = new Thickness(HighlightThickness),
            BorderBrush = NoOutline,
        };

        // The column is the drop target: the whole card, so a dropped row never misses by a few pixels.
        border.AllowDrop = true;

        // The insertion mark keeps its slot at the top of the row list and fades in instead of
        // collapsing, so a drag never moves the rows it is about to shuffle.
        var insertion = new Rectangle
        {
            Height = 2,
            Margin = new Thickness(0, 0, 0, 6),
            RadiusX = 1,
            RadiusY = 1,
            Fill = ink,
            Opacity = 0,
        };
        rows.Children.Insert(0, insertion);

        void Highlight(bool on)
        {
            insertion.Opacity = on ? 1 : 0;
            border.BorderBrush = on ? dropOutline : NoOutline;
        }

        border.DragEnter += (_, _) => Highlight(true);
        border.DragLeave += (_, _) => Highlight(false);
        border.DragOver += (_, e) =>
        {
            e.AcceptedOperation = DataPackageOperation.Move;
            e.DragUIOverride.Caption = dropDate is { } date
                ? Loc.T("weekview.move-to", "Move to {date}", new { date = Dates.When(DateShape.DayMonth, date) })
                : Loc.T("weekview.move-to-inbox", "Move to Inbox");
            e.DragUIOverride.IsCaptionVisible = true;
        };
        border.Drop += async (_, e) =>
        {
            Highlight(false);
            await OnDroppedAsync(e, dropDate);
        };

        _columns.Add(border);

        // Height only: a column's width is the board's fixed measure, so a sideways drag here would
        // push the week off the strip. The grip is the same one the workspace cards use.
        var resizer = CardResizer.Attach(border, key, () => 1, heightOnly: true);
        resizer.Committed += async (_, size) => await _workspace.SaveCardHeightAsync(key, size.Height);
        _resizers[key] = resizer;

        if (_workspace.CardHeights.TryGetValue(key, out var stored))
        {
            resizer.Restore(stored);
        }

        return border;
    }

    /// <summary>
    /// Paints the two washes the board sits on: one behind the whole panel, one behind the header.
    /// Both are theme brushes, so the light theme lightens them in place.
    /// </summary>
    private void PaintSurfaces()
    {
        BoardScrim.Background = ThemeBrushes.Of("GungunBoardScrimBrush", ScrimTone);
        HeaderScrim.Background = ThemeBrushes.Of("GungunBoardHeaderBrush", HeaderTone);
    }

    /// <summary>
    /// Shows the board's "there is more" chevron only while the columns actually overflow, so a
    /// wide monitor does not get a button that does nothing.
    /// </summary>
    private void UpdateScrollHint()
    {
        // ScrollableWidth is only meaningful once the viewport has measured, and the columns are
        // rebuilt whenever the week or a filter changes - so whichever measurement is larger wins.
        var overflow = Math.Max(BoardScroll.ScrollableWidth, Board.ActualWidth - BoardScroll.ViewportWidth);
        BoardScrollHint.Visibility = overflow > 1 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnScrollBoardClick(object sender, RoutedEventArgs e)
    {
        // One column per press: a bigger jump hides the column that was on the edge and the user
        // loses the thread they were following.
        var step = ColumnWidth + 12;
        var target = Math.Min(BoardScroll.ScrollableWidth, BoardScroll.HorizontalOffset + step);
        BoardScroll.ChangeView(target, null, null);
        UpdateScrollHint();
    }

    private FrameworkElement BuildTaskRow(TaskRow row, bool isToday, Brush ink, Brush muted)
    {
        // A minimum, not a height: the title may take two lines, and a fixed 46 px row cut the
        // second one in half rather than wrapping it.
        var rowGrid = new Grid
        {
            MinHeight = 46,
            Padding = new Thickness(0, 4, 0, 4),
            Background = new SolidColorBrush(Colors.Transparent),
        };
        rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        rowGrid.CanDrag = true;

        var ring = new Ellipse
        {
            Width = 17,
            Height = 17,
            Stroke = isToday ? ThemeBrushes.Of("GungunInkMutedBrush", RingStroke) : muted,
            StrokeThickness = 1.4,
        };

        var toggle = new Button
        {
            Content = ring,
            Width = 28,
            Height = 28,
            Padding = new Thickness(0),
            Background = new SolidColorBrush(Colors.Transparent),
            BorderThickness = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(
            toggle,
            Loc.T("weekview.complete-task", "Complete {title}", new { title = row.Title }));
        toggle.Click += (_, _) =>
        {
            // The row persists through CompletionChanged; the board just needs to re-read the list.
            row.IsCompleted = true;
            Build();
        };

        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 1 };
        var titleBlock = new TextBlock
        {
            Text = row.Title,
            FontSize = 13,
            Foreground = ink,
            TextWrapping = TextWrapping.Wrap,
            MaxLines = 2,
            TextTrimming = TextTrimming.CharacterEllipsis,
            LineHeight = 17,
            LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
        };
        Microsoft.UI.Xaml.Controls.ToolTipService.SetToolTip(titleBlock, row.Title);
        text.Children.Add(titleBlock);

        var meta = new List<string>(2);
        if (row.Model.Deadline is { } deadline)
        {
            meta.Add(Dates.When(DateShape.Time, deadline));
        }

        if (row.CategoryName is { Length: > 0 } categoryName)
        {
            meta.Add(categoryName);
        }

        if (meta.Count > 0)
        {
            text.Children.Add(new TextBlock
            {
                Text = string.Join(" · ", meta),
                FontSize = 10.5,
                Foreground = muted,
            });
        }

        Grid.SetColumn(text, 1);
        rowGrid.Children.Add(toggle);
        rowGrid.Children.Add(text);

        // Drag payload is the task id, so a drop can find the row again without holding a reference
        // across windows.
        rowGrid.DragStarting += (_, e) =>
        {
            e.Data.SetText(row.Id.ToString());
            e.Data.RequestedOperation = DataPackageOperation.Move;
        };

        return rowGrid;
    }

    private async Task OnDroppedAsync(DragEventArgs e, DateTime? dropDate)
    {
        if (!e.DataView.Contains(StandardDataFormats.Text))
        {
            return;
        }

        var payload = await e.DataView.GetTextAsync();
        if (!Guid.TryParse(payload, out var id))
        {
            return;
        }

        var row = FindRow(id);
        if (row is null)
        {
            return;
        }

        if (dropDate is { } date)
        {
            await _viewModel.MoveAsync(row, date);
        }
        else
        {
            await _viewModel.MoveToInboxAsync(row);
        }

        Build();
    }

    private TaskRow? FindRow(Guid id) =>
        _viewModel.Inbox.FirstOrDefault(candidate => candidate.Id == id)
        ?? _viewModel.Days.SelectMany(day => day.Tasks).FirstOrDefault(candidate => candidate.Id == id);

    private async Task PromptAddAsync(DateTime? date)
    {
        var input = new TextBox
        {
            PlaceholderText = date is null
                ? Loc.T("weekview.something-for-later", "Something for later")
                : Loc.T("weekview.what-needs-doing", "What needs doing that day?"),
            Width = 320,
        };

        var dialog = new ContentDialog
        {
            Title = date is { } day
                ? Loc.T("weekview.add-to", "Add to {date}", new { date = Dates.When(DateShape.DayMonth, day) })
                : Loc.T("weekview.add-to-inbox", "Add to the inbox"),
            PrimaryButtonText = Loc.T("common.add", "Add"),
            CloseButtonText = Loc.T("common.cancel", "Cancel"),
            DefaultButton = ContentDialogButton.Primary,
            Content = input,
            XamlRoot = (Content as FrameworkElement)?.XamlRoot,
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return;
        }

        var title = input.Text.Trim();
        if (title.Length == 0)
        {
            return;
        }

        if (date is { } target)
        {
            await _viewModel.AddAsync(title, target);
        }
        else
        {
            await _viewModel.AddToInboxAsync(title);
        }

        Build();
    }

    private void OnPreviousClick(object sender, RoutedEventArgs e)
    {
        _viewModel.GoPrevious();
        Build();
    }

    private void OnNextClick(object sender, RoutedEventArgs e)
    {
        _viewModel.GoNext();
        Build();
    }


}
