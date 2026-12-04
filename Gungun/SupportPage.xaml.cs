using System;
using System.Diagnostics;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Gungun.Controls;
using Gungun.Services;
using Gungun.Settings;
using WinColor = global::Windows.UI.Color;
using Gungun.Localization;

namespace Gungun;

/// <summary>
/// The support page: this month's goal, the ways to give, who has given, and the answers to the
/// questions a donation page should not leave open.
/// </summary>
/// <remarks>
/// The numbers and the names come from <see cref="SupportCopy"/>, so the bar, the percentage and the
/// sentence beside them are one value read three ways. The one thing this page does not do is
/// pretend: a wallet with no published address says so and the copy key stays disabled, and a real
/// run with no supporters yet says that too rather than inventing a list.
/// </remarks>
public sealed partial class SupportPage : UserControl
{
    /// <summary>The tile colours the supporter chips cycle through, in the rail's own palette.</summary>
    private static readonly (WinColor Background, WinColor Ink)[] ChipColors = BuildChipColors();

    private readonly SettingsWindow _window;

    /// <summary>The figures on screen; replaced when the site answers.</summary>
    private SupportSnapshot _snapshot = SupportSnapshot.Empty;

    internal SupportPage(SettingsWindow window)
    {
        _window = window;
        InitializeComponent();

        _snapshot = SupportFeedService.Current;

        ShowGoal();
        ShowOptions();
        ShowSupporters();
        ShowNotes();
    }

    /// <summary>
    /// Rebuilds the page from figures that arrived after it opened. Called on the UI thread.
    /// </summary>
    internal void Apply(SupportSnapshot snapshot)
    {
        _snapshot = snapshot;
        ShowGoal();
        ShowSupporters();
    }

    private void ShowGoal()
    {
        var goal = SupportCopy.Goal(DateTime.Today, _snapshot);

        GoalTitle.Text = goal.Title;
        GoalMonth.Text = goal.MonthLabel;
        GoalDescription.Text = goal.Description;
        GoalPercent.Text = goal.PercentText;
        GoalBar.Value = goal.Percent;

        AutomationProperties.SetName(
            GoalBar,
            $"{goal.Title}, {goal.MonthLabel}: {goal.PercentText} funded");
    }

    private void ShowOptions()
    {
        var first = true;
        foreach (var option in SupportCopy.Options)
        {
            AddOptionRow(option, first);
            first = false;
        }
    }

    private void AddOptionRow(SupportOption option, bool separator)
    {
        if (separator)
        {
            OptionsList.Children.Add(new Rectangle
            {
                Height = 1,
                Fill = ThemeBrushes.Themed(this, "SettingsDividerBrush"),
            });
        }

        // l10n-ignore: a glyph, not language
        const string kofiGlyph = "\uE7F4";

        var tile = new Border
        {
            Width = 34,
            Height = 34,
            CornerRadius = new CornerRadius(9),
            VerticalAlignment = VerticalAlignment.Center,
            Background = ThemeBrushes.Themed(this, "SettingsRowBrush"),
            Child = new FontIcon
            {
                FontSize = 15,
                Foreground = ThemeBrushes.Themed(this, "SettingsInkBrush"),
                Glyph = kofiGlyph,
            },
        };

        var title = new TextBlock
        {
            Text = option.Title,
            FontSize = (double)Application.Current.Resources["FontSizeRowTitle"],
            FontWeight = FontWeights.Medium,
            Foreground = ThemeBrushes.Themed(this, "SettingsTextPrimaryBrush"),
        };

        var detail = new TextBlock
        {
            Text = option.Detail,
            FontSize = (double)Application.Current.Resources["FontSizeRowDescription"],
            Foreground = ThemeBrushes.Themed(this, "SettingsTextSecondaryBrush"),
            TextTrimming = TextTrimming.CharacterEllipsis,
        };

        var text = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(title);
        text.Children.Add(detail);

        var action = new FontIcon
        {
            FontSize = 14,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = ThemeBrushes.Themed(this, "SettingsTextSecondaryBrush"),
            Glyph = "\uE8A7",
        };

        var row = new Grid { ColumnSpacing = 12, Padding = new Thickness(16, 10, 16, 10) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.Children.Add(tile);
        Grid.SetColumn(text, 1);
        row.Children.Add(text);
        Grid.SetColumn(action, 2);
        row.Children.Add(action);

        var button = new Button
        {
            Content = row,
            Padding = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(12),
            Style = (Style)Application.Current.Resources["SettingsNavButtonStyle"],
        };

        AutomationProperties.SetName(
            button,
            Loc.T(
                "supportpage.open-option",
                "Open {title}: {detail}",
                new { title = option.Title, detail = option.Detail }));
        button.Click += (_, _) => OpenLink(option.Url);

        OptionsList.Children.Add(button);
    }

    private void ShowSupporters()
    {
        var names = SupportCopy.Supporters(AppData.IsDemo, _snapshot);
        SupporterHost.Children.Clear();

        if (names.Count == 0)
        {
            SupporterHost.Children.Add(new TextBlock
            {
                Text = Loc.T(
                "supportpage.no-supporters",
                "No Ko-fi supporters yet. Supporters who leave a public name on Ko-fi appear here."),
                TextWrapping = TextWrapping.Wrap,
                FontSize = (double)Application.Current.Resources["FontSizeRowDescription"],
                Foreground = ThemeBrushes.Themed(this, "SettingsTextSecondaryBrush"),
            });
            return;
        }

        var panel = new ChipPanel { Spacing = 6 };
        for (var i = 0; i < names.Count; i++)
        {
            panel.Children.Add(Chip(names[i], ChipColors[i % ChipColors.Length]));
        }

        SupporterHost.Children.Add(panel);
    }

    private Border Chip(string name, (WinColor Background, WinColor Ink) accent)
    {
        var initial = new Border
        {
            Width = 20,
            Height = 20,
            CornerRadius = new CornerRadius(10),
            Background = new SolidColorBrush(accent.Background),
            Child = new TextBlock
            {
                Text = name[..1].ToUpperInvariant(),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(accent.Ink),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            },
        };

        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7 };
        row.Children.Add(initial);
        row.Children.Add(new TextBlock
        {
            Text = name,
            FontSize = (double)Application.Current.Resources["FontSizeAuxLabel"],
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = ThemeBrushes.Themed(this, "SettingsTextPrimaryBrush"),
        });

        return new Border
        {
            Padding = new Thickness(9, 4, 11, 4),
            CornerRadius = new CornerRadius(14),
            Background = ThemeBrushes.Themed(this, "SettingsRowBrush"),
            Child = row,
        };
    }

    private void ShowNotes()
    {
        NotesList.Children.Clear();

        foreach (var note in SupportCopy.GoodToKnow)
        {
            var row = new Grid { ColumnSpacing = 9 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            row.Children.Add(new FontIcon
            {
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(1, 3, 0, 0),
                Foreground = ThemeBrushes.Themed(this, "SettingsGoalBrush"),
                Glyph = "\uE73E",
            });

            var text = new TextBlock
            {
                Text = note,
                TextWrapping = TextWrapping.Wrap,
                FontSize = (double)Application.Current.Resources["FontSizeRowDescription"],
                LineHeight = (double)Application.Current.Resources["LineHeightRowDescription"],
                LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
                Foreground = ThemeBrushes.Themed(this, "SettingsTextSecondaryBrush"),
            };
            Grid.SetColumn(text, 1);
            row.Children.Add(text);

            NotesList.Children.Add(row);
        }
    }

    private static void OpenLink(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return;
        }

        // Only a web address is ever launched from here. A file:, ms-settings: or shell-style target
        // would turn a settings card into a way to run something.
        if (!Uri.TryCreate(url, UriKind.Absolute, out var target) ||
            !string.Equals(target.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            AppLogger.Log("Refused to open a support link that was not https");
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(target.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            AppLogger.Log($"Could not open {url}", ex);
        }
    }

    /// <summary>
    /// The chip colours, taken from the rail's own accents so the two lists read as one palette.
    /// Solved for white initials by the same rule the tiles use.
    /// </summary>
    private static (WinColor Background, WinColor Ink)[] BuildChipColors()
    {
        var ids = new[] { "support", "appearance", "focus", "workspace", "clips", "calendars", "privacy", "tasks", "phone" };
        var colors = new (WinColor, WinColor)[ids.Length];

        for (var i = 0; i < ids.Length; i++)
        {
            var accent = SettingsChromeCatalogue.For(ids[i])?.Accent ?? ThemeColor.Rgb(0x0A84FF);
            var tile = SettingsChromeCatalogue.Tile(accent);
            colors[i] = (ToWin(tile.Background), ToWin(tile.Ink));
        }

        return colors;
    }

    private static WinColor ToWin(ThemeColor color) => WinColor.FromArgb(color.A, color.R, color.G, color.B);
}
