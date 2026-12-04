using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Gungun.Services;
using Gungun.ViewModels;
using Gungun.Wrap;
using Windows.UI;
using Gungun.Localization;

namespace Gungun;

/// <summary>
/// The evening wrap-up: what got done, what is still open, one line about the day, and a timeline
/// for tomorrow. Built in code because every section is a list that changes as the user ticks
/// boxes and drags blocks.
/// </summary>
public sealed partial class WrapView : UserControl
{
    private static readonly Color Ink = Color.FromArgb(0xFF, 0xF3, 0xF6, 0xF4);
    private static readonly Color Muted = Color.FromArgb(0x99, 0xFF, 0xFF, 0xFF);
    private static readonly Color Card = Color.FromArgb(0xFF, 0x14, 0x14, 0x15);
    private static readonly Color BlockFill = Color.FromArgb(0xFF, 0x1E, 0x3A, 0x2C);
    private static readonly Color RuleLine = Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF);

    /// <summary>Two hours of ruler to a screen inch; a quarter hour is seven pixels, which drags fine.</summary>
    private const double HourHeight = 24;

    /// <summary>The column of hour labels beside the blocks.</summary>
    private const double Gutter = 44;

    private readonly WorkspaceViewModel _viewModel;
    private readonly List<(TaskRow Row, CheckBox Box)> _carryOver = new();
    private readonly List<BlockEditor> _blocks = new();
    private readonly List<Rectangle> _rules = new();
    private Canvas? _canvas;
    private TextBox? _journal;

    internal WrapView(WorkspaceViewModel workspace)
    {
        InitializeComponent();
        _viewModel = workspace;
        Root.Background = ThemeBrushes.Of("GungunShellBrush", Color.FromArgb(0xFF, 0x05, 0x05, 0x06));
        Build();
    }

    /// <summary>Closes the sheet, which only the shell can do.</summary>
    internal event EventHandler? DismissRequested;

    internal void Refresh() => Build();

    /// <summary>One row of the timeline, its block, and the two pickers that move it.</summary>
    private sealed class BlockEditor
    {
        internal BlockEditor(TaskRow row, TomorrowBlock block)
        {
            Row = row;
            Block = block;
        }

        internal TaskRow Row { get; }

        internal TomorrowBlock Block { get; }

        internal Border Visual { get; set; } = null!;

        internal TextBlock Caption { get; set; } = null!;

        internal ComboBox Start { get; set; } = null!;

        internal ComboBox Length { get; set; } = null!;

        /// <summary>Two blocks that start together share the width rather than hide each other.</summary>
        internal int Lane { get; set; }

        /// <summary>Set while the view writes into a picker, so the change does not come back in.</summary>
        internal bool Syncing { get; set; }
    }

    private void Build()
    {
        Root.Children.Clear();
        _carryOver.Clear();
        _blocks.Clear();
        _rules.Clear();
        _canvas = null;

        var grid = new Grid { Margin = new Thickness(16, 12, 16, 14), RowSpacing = 10 };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        grid.Children.Add(BuildHeader());

        var body = new Grid { ColumnSpacing = 12 };
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        body.Children.Add(BuildToday());

        var right = new StackPanel { Spacing = 6 };
        right.Children.Add(BuildJournal());
        right.Children.Add(BuildPlan());
        Grid.SetColumn(right, 1);
        body.Children.Add(right);

        LinkTicksToBlocks();

        // One scroll region for the whole sheet: both columns stay in step, and a long task list
        // cannot push the plan past the window edge.
        var bodyHost = new ScrollViewer
        {
            Content = body,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
        Grid.SetRow(bodyHost, 1);
        grid.Children.Add(bodyHost);

        Root.Children.Add(grid);
    }

    private FrameworkElement BuildHeader()
    {
        var panel = new Grid();
        panel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        panel.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var stack = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        stack.Children.Add(new FontIcon { FontSize = 13, Foreground = new SolidColorBrush(Ink), Glyph = "\uE708" });
        stack.Children.Add(new TextBlock
        {
            Text = Loc.T("wrapview.end-of-day", "End of day"),
            FontSize = 17,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Ink),
            VerticalAlignment = VerticalAlignment.Center,
        });
        stack.Children.Add(new TextBlock
        {
            Text = _viewModel.WrapDayLabel,
            FontSize = 12,
            Foreground = new SolidColorBrush(Muted),
            VerticalAlignment = VerticalAlignment.Center,
        });

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
        };
        actions.Children.Add(BuildWrapButton());

        var close = new Button
        {
            Content = new FontIcon { FontSize = 10, Glyph = "\uE711" },
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            Padding = new Thickness(6),
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(
            close,
            Loc.T("wrapview.close-the-wrap-up", "Close the wrap-up"));
        close.Click += (_, _) => DismissRequested?.Invoke(this, EventArgs.Empty);

        actions.Children.Add(close);
        Grid.SetColumn(actions, 1);
        panel.Children.Add(stack);
        panel.Children.Add(actions);
        return panel;
    }

    /// <summary>Done today, and the open tasks: ticking one carries it into tomorrow.</summary>
    private FrameworkElement BuildToday()
    {
        var left = new StackPanel { Spacing = 6 };
        left.Children.Add(Section("Done today", $"{_viewModel.WrapDone.Count} task(s)"));
        foreach (var row in _viewModel.WrapDone)
        {
            left.Children.Add(Line(row.Title, struck: true));
        }

        // Every open task is listed and planned: a cap would silently leave tasks behind.
        left.Children.Add(Section("Still open", "tick to carry into tomorrow"));
        foreach (var row in _viewModel.WrapOpen)
        {
            var box = new CheckBox
            {
                IsChecked = true,
                MinWidth = 0,
                Content = new TextBlock { Text = row.Title, FontSize = 12, Foreground = new SolidColorBrush(Ink) },
            };
            _carryOver.Add((row, box));
            left.Children.Add(box);
        }

        return left;
    }

    private FrameworkElement BuildJournal()
    {
        var panel = new StackPanel { Spacing = 6 };
        panel.Children.Add(Section("One line about today", "saved to the journal"));

        _journal = new TextBox
        {
            PlaceholderText = Loc.T("wrapview.prompt", "What mattered today?"),
            FontSize = 12,
            Text = _viewModel.WrapJournalText,
        };
        _journal.KeyDown += async (_, e) =>
        {
            if (e.Key == global::Windows.System.VirtualKey.Enter)
            {
                await SaveJournalAsync();
            }
        };

        panel.Children.Add(_journal);
        return panel;
    }

    // ======================================================================================
    // Tomorrow's blocks: a ruler you can drag on, and a picker per task
    // ======================================================================================

    private FrameworkElement BuildPlan()
    {
        var panel = new StackPanel { Spacing = 6 };
        panel.Children.Add(Section("Tomorrow's blocks", "drag a block, or pick a time and length"));
        panel.Children.Add(BuildTimeline());

        var editors = new StackPanel { Spacing = 4, Margin = new Thickness(0, 4, 0, 0) };

        var tomorrow = _viewModel.WrapTomorrow;
        var index = 0;
        foreach (var row in _viewModel.WrapOpen)
        {
            var minutes = TomorrowBlock.Clamp(row.Model.FocusMinutes ?? 30);

            // A task that already has a deadline tomorrow keeps the time it was given.
            var start = row.Model.Deadline is { } due && due.Date == tomorrow.Date
                ? due
                : TomorrowBlock.Default(tomorrow, index, minutes).Start;

            editors.Children.Add(BuildEditor(row, new TomorrowBlock(start, minutes)));
            index++;
        }

        if (_blocks.Count == 0)
        {
            editors.Children.Add(new TextBlock
            {
                Text = Loc.T("wrapview.nothing-open", "Nothing is open, so tomorrow has no blocks."),
                FontSize = 11,
                Foreground = new SolidColorBrush(Muted),
            });
        }

        panel.Children.Add(editors);
        Relayout();
        return panel;
    }

    /// <summary>The 06:00–22:00 ruler with one block per task, moved by dragging.</summary>
    private FrameworkElement BuildTimeline()
    {
        var host = new ScrollViewer
        {
            Height = 104,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };

        var height = (TomorrowBlock.DayEndMinutes - TomorrowBlock.DayStartMinutes) / 60.0 * HourHeight;
        var canvas = new Canvas { Height = height, Width = 280 };
        _canvas = canvas;

        for (var minutes = TomorrowBlock.DayStartMinutes; minutes <= TomorrowBlock.DayEndMinutes; minutes += 60)
        {
            var y = (minutes - TomorrowBlock.DayStartMinutes) / 60.0 * HourHeight;

            var label = new TextBlock
            {
                Text = Dates.When(DateShape.HourOnly, DateTime.Today.AddMinutes(minutes)),
                FontSize = 9,
                Foreground = new SolidColorBrush(Muted),
            };
            Canvas.SetLeft(label, 2);
            Canvas.SetTop(label, y - 6);
            canvas.Children.Add(label);

            var rule = new Rectangle
            {
                Height = 1,
                Width = 220,
                Fill = new SolidColorBrush(RuleLine),
            };
            Canvas.SetLeft(rule, Gutter);
            Canvas.SetTop(rule, y);
            canvas.Children.Add(rule);
            _rules.Add(rule);
        }

        host.Content = canvas;
        host.SizeChanged += (_, e) => Resize(e.NewSize.Width);

        host.Loaded += (_, _) =>
        {
            // The first SizeChanged arrives before the column has its final width; by Loaded it has.
            Resize(host.ActualWidth);

            // Start the ruler at the first block rather than at 06:00 or wherever it lands.
            var first = _blocks.Count == 0 ? 0 : BlockTop(_blocks[0].Block);
            host.ChangeView(null, Math.Max(0, first - 6), null, disableAnimation: true);
        };

        // The blocks are added by BuildEditor, which is called with the same canvas in hand.
        return host;
    }

    private FrameworkElement BuildEditor(TaskRow row, TomorrowBlock block)
    {
        var editor = new BlockEditor(row, block);
        _blocks.Add(editor);

        var caption = new TextBlock
        {
            FontSize = 10.5,
            Foreground = new SolidColorBrush(Ink),
            MaxLines = 1,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
        };

        var visual = new Border
        {
            Height = BlockHeight(block),
            Width = 220,
            Padding = new Thickness(7, 2, 7, 2),
            CornerRadius = new CornerRadius(8),
            Background = new SolidColorBrush(BlockFill),
            Child = caption,
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(
            visual,
            Loc.T("wrapview.block", "{title} block", new { title = row.Title }));
        ToolTipService.SetToolTip(
            visual,
            Loc.T(
                "wrapview.drag-to-move-this-block",
                "Drag to move this block. It becomes the task's deadline tomorrow."));

        editor.Visual = visual;
        editor.Caption = caption;
        AttachDrag(editor);

        if (_canvas is { } canvas)
        {
            Canvas.SetLeft(visual, Gutter);
            Canvas.SetTop(visual, BlockTop(block));
            canvas.Children.Add(visual);
        }

        var start = new ComboBox
        {
            Width = 92,
            MinHeight = 28,
            FontSize = 10.5,
            VerticalAlignment = VerticalAlignment.Center,
            ItemsSource = TomorrowBlock.Slots(),
            SelectedIndex = TomorrowBlock.SlotIndex(block.Start),
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(
            start,
            Loc.T("wrapview.start-time", "{title} start time", new { title = row.Title }));

        var length = new ComboBox
        {
            Width = 78,
            MinHeight = 28,
            FontSize = 10.5,
            VerticalAlignment = VerticalAlignment.Center,
            ItemsSource = TomorrowBlock.Lengths.Select(minutes => $"{minutes} min").ToList(),
            SelectedIndex = Array.IndexOf(TomorrowBlock.Lengths, block.Minutes),
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(
            length,
            Loc.T("wrapview.length", "{title} length", new { title = row.Title }));

        start.SelectionChanged += (_, _) =>
        {
            if (editor.Syncing || start.SelectedIndex < 0)
            {
                return;
            }

            block.MoveToMinutes(TomorrowBlock.DayStartMinutes + (start.SelectedIndex * TomorrowBlock.StepMinutes));
            Relayout();
        };

        length.SelectionChanged += (_, _) =>
        {
            if (editor.Syncing || length.SelectedIndex < 0)
            {
                return;
            }

            block.SetMinutes(TomorrowBlock.Lengths[length.SelectedIndex]);
            Relayout();
        };

        var title = new TextBlock
        {
            Text = row.Title,
            FontSize = 11.5,
            Foreground = new SolidColorBrush(Ink),
            MaxLines = 1,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
        };

        var grid = new Grid { ColumnSpacing = 6 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(title);
        Grid.SetColumn(start, 1);
        Grid.SetColumn(length, 2);
        grid.Children.Add(start);
        grid.Children.Add(length);

        editor.Start = start;
        editor.Length = length;

        return grid;
    }

    /// <summary>Press, move, release: the block follows the pointer on fifteen-minute steps.</summary>
    private void AttachDrag(BlockEditor editor)
    {
        var dragging = false;
        double grabY = 0;
        double originTop = 0;

        editor.Visual.PointerPressed += (_, e) =>
        {
            if (_canvas is null)
            {
                return;
            }

            dragging = true;
            originTop = Canvas.GetTop(editor.Visual);
            grabY = e.GetCurrentPoint(_canvas).Position.Y;
            editor.Visual.CapturePointer(e.Pointer);
            e.Handled = true;
        };

        editor.Visual.PointerMoved += (_, e) =>
        {
            if (!dragging || _canvas is null)
            {
                return;
            }

            var y = e.GetCurrentPoint(_canvas).Position.Y;
            var top = Math.Clamp(originTop + (y - grabY), 0, Math.Max(0, _canvas.Height - editor.Visual.Height));
            var minutes = TomorrowBlock.DayStartMinutes + (int)Math.Round(top / HourHeight * 60);

            editor.Block.MoveToMinutes(minutes);
            Relayout();
            e.Handled = true;
        };

        editor.Visual.PointerReleased += (_, e) =>
        {
            if (!dragging)
            {
                return;
            }

            dragging = false;
            editor.Visual.ReleasePointerCapture(e.Pointer);
        };

        editor.Visual.PointerCaptureLost += (_, _) => dragging = false;
    }

    /// <summary>
    /// Redraws every block from its model. Lanes are worked out from the times, not from the
    /// order the tasks happen to sit in, so a block dragged onto another one moves beside it
    /// instead of disappearing underneath.
    /// </summary>
    private void Relayout()
    {
        if (_canvas is null)
        {
            return;
        }

        var laneEnds = new List<DateTime>();
        foreach (var editor in _blocks.OrderBy(candidate => candidate.Block.Start).ToList())
        {
            var lane = laneEnds.FindIndex(end => end <= editor.Block.Start);
            if (lane < 0)
            {
                laneEnds.Add(editor.Block.End);
                lane = laneEnds.Count - 1;
            }
            else
            {
                laneEnds[lane] = editor.Block.End;
            }

            editor.Lane = Math.Min(lane, 2);
        }

        var lanes = Math.Clamp(laneEnds.Count, 1, 3);
        var width = Math.Max(56, (_canvas.Width - Gutter - 8 - (4 * (lanes - 1))) / lanes);

        foreach (var rule in _rules)
        {
            rule.Width = Math.Max(60, _canvas.Width - Gutter - 8);
        }

        foreach (var editor in _blocks)
        {
            editor.Visual.Height = BlockHeight(editor.Block);
            editor.Visual.Width = width;
            Canvas.SetLeft(editor.Visual, Gutter + (editor.Lane * (width + 4)));
            Canvas.SetTop(editor.Visual, BlockTop(editor.Block));

            editor.Caption.Text = $"{editor.Block.RangeLabel}  ·  {editor.Block.LengthLabel}";

            editor.Syncing = true;
            editor.Start.SelectedIndex = TomorrowBlock.SlotIndex(editor.Block.Start);
            editor.Length.SelectedIndex = Array.IndexOf(TomorrowBlock.Lengths, editor.Block.Minutes);
            editor.Syncing = false;
        }
    }

    private void Resize(double width)
    {
        if (_canvas is null || width <= 0)
        {
            return;
        }

        _canvas.Width = Math.Max(Gutter + 60, width);
        Relayout();
    }

    private static double BlockTop(TomorrowBlock block) =>
        (block.StartMinutes - TomorrowBlock.DayStartMinutes) / 60.0 * HourHeight;

    /// <summary>A short block still needs to be readable, so 15 minutes keeps a full line.</summary>
    private static double BlockHeight(TomorrowBlock block) =>
        Math.Max(20, (block.Minutes / 60.0 * HourHeight) - 1);

    /// <summary>An unticked task is dimmed on the timeline: it will not be written tomorrow.</summary>
    private void LinkTicksToBlocks()
    {
        foreach (var (row, box) in _carryOver)
        {
            var editor = _blocks.FirstOrDefault(candidate => ReferenceEquals(candidate.Row, row));
            if (editor is null)
            {
                continue;
            }

            box.Checked += (_, _) => editor.Visual.Opacity = 1;
            box.Unchecked += (_, _) => editor.Visual.Opacity = 0.45;
        }
    }

    private FrameworkElement BuildWrapButton()
    {
        var wrap = new Button
        {
            Content = Loc.T("wrapview.wrap-up", "Wrap up"),
            Padding = new Thickness(12, 4, 12, 4),
            VerticalAlignment = VerticalAlignment.Center,
        };

        wrap.Click += async (_, _) =>
        {
            await SaveJournalAsync();

            var ticked = _carryOver
                .Where(pair => pair.Box.IsChecked == true)
                .Select(pair => pair.Row)
                .ToHashSet();

            // Everything open has a block, so a ticked task's block is the plan: its start becomes
            // tomorrow's deadline and its length the task's focus minutes.
            foreach (var editor in _blocks.Where(candidate => ticked.Contains(candidate.Row)))
            {
                await _viewModel.PlanAsync(editor.Row, editor.Block.Start, editor.Block.Minutes);
            }

            AppLogger.Log($"Wrap-up: planned {ticked.Count} block(s).");

            DismissRequested?.Invoke(this, EventArgs.Empty);
        };

        return wrap;
    }

    // ======================================================================================
    // Pieces shared by every section
    // ======================================================================================

    private TextBlock Section(string title, string hint) => new()
    {
        Text = $"{title}  ·  {hint}",
        FontSize = 11,
        Margin = new Thickness(0, 4, 0, 0),
        Foreground = new SolidColorBrush(Muted),
    };

    private FrameworkElement Line(string text, bool struck)
    {
        var border = new Border
        {
            Padding = new Thickness(9, 5, 9, 5),
            CornerRadius = new CornerRadius(9),
            Background = new SolidColorBrush(Card),
            Child = new TextBlock
            {
                Text = text,
                FontSize = 12,
                MaxLines = 1,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Foreground = new SolidColorBrush(Ink),
                TextDecorations = struck ? global::Windows.UI.Text.TextDecorations.Strikethrough : global::Windows.UI.Text.TextDecorations.None,
            },
        };

        return border;
    }

    private async Task SaveJournalAsync()
    {
        if (_journal is null)
        {
            return;
        }

        await _viewModel.SaveJournalAsync(_journal.Text);
    }
}
