using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Gungun.Localization;
using Gungun.Services;
using Gungun.ViewModels;

namespace Gungun;

/// <summary>
/// The Language section: System Default first, then every bundled language in its own script.
/// </summary>
/// <remarks>
/// Rows are rebuilt rather than bound. Each one carries the native name at full weight and the
/// English name in the muted tier, because a person looking for their language is looking for the
/// shape of their own script, not for the word "Telugu" - and somebody reading over their shoulder
/// may need the English either way.
///
/// Choosing a row writes the setting and switches the interface in place: no window is rebuilt and
/// nothing is lost, because every label on every page is a key the service re-fills.
/// </remarks>
public sealed partial class LanguagePage : UserControl
{
    private readonly WorkspaceViewModel _workspace;
    private bool _subscribed;

    public LanguagePage(WorkspaceViewModel workspace)
    {
        InitializeComponent();

        _workspace = workspace;

        Loaded += (_, _) =>
        {
            if (!_subscribed)
            {
                _subscribed = true;
                LocalizationService.Instance.LanguageChanged += OnLanguageChanged;
            }

            Rebuild();
        };

        Unloaded += (_, _) =>
        {
            if (_subscribed)
            {
                _subscribed = false;
                LocalizationService.Instance.LanguageChanged -= OnLanguageChanged;
            }
        };

        Rebuild();
    }

    private void OnLanguageChanged(object? sender, EventArgs e) => Rebuild();

    private void OnSearchTextChanged(object sender, TextChangedEventArgs e) => Rebuild();

    private void OnRowClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string code } && !string.Equals(code, _workspace.Language, StringComparison.OrdinalIgnoreCase))
        {
            _workspace.Language = code;
        }
    }

    /// <summary>Redraws the list from the registry, the current choice and whatever the search box holds.</summary>
    private void Rebuild()
    {
        var loc = LocalizationService.Instance;
        var query = (SearchBox.Text ?? string.Empty).Trim();
        var shown = 0;

        LocaleRows.Children.Clear();

        void Add(string code, string nativeName, string englishName)
        {
            var haystack = $"{code} {nativeName} {englishName}";

            if (query.Length > 0 && !haystack.Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            LocaleRows.Children.Add(BuildRow(code, nativeName, englishName));
            shown++;
        }

        // Always the first row, whether or not it is the current choice: the way back to following
        // Windows has to be visible from any other language. A search filters it out like any row.
        Add(
            LocaleRegistry.AutoCode,
            loc.Text("languagepage.system-default") + " (" + LocalizationService.DetectSystemNativeName() + ")",
            loc.Text("languagepage.follow-windows"));

        foreach (var locale in LocaleRegistry.All)
        {
            Add(locale.Code, locale.NativeName, locale.Name);
        }

        EmptyLabel.Visibility = shown == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private FrameworkElement BuildRow(string code, string nativeName, string englishName)
    {
        var current = code == LocaleRegistry.AutoCode
            ? LocalizationService.Instance.IsFollowingSystem
            : string.Equals(_workspace.Language, code, StringComparison.OrdinalIgnoreCase);

        var tick = new FontIcon
        {
            Glyph = "\uE73E",
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = ThemeBrushes.Themed(this, "SettingsAccentBrush"),
            Visibility = current ? Visibility.Visible : Visibility.Collapsed,
        };

        var name = new TextBlock
        {
            Text = nativeName,
            FontSize = 15,
            FontWeight = FontWeights.SemiBold,
            Foreground = ThemeBrushes.Themed(this, "SettingsInkBrush"),
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.NoWrap,
        };

        var english = new TextBlock
        {
            Text = englishName,
            FontSize = 12,
            Foreground = ThemeBrushes.Themed(this, "SettingsMutedBrush"),
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.NoWrap,
        };

        // Native name and English name on one line where there is room, stacked where a long pair
        // would otherwise meet in the middle - Malayalam and Bahasa Indonesia are the two that do.
        var pair = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center };
        pair.Children.Add(name);
        pair.Children.Add(english);

        var grid = new Grid { ColumnSpacing = 10 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(tick);
        Grid.SetColumn(pair, 1);
        grid.Children.Add(pair);

        var row = new Button
        {
            Tag = code,
            Content = grid,
            Style = (Style)Application.Current.Resources["SettingsNavButtonStyle"],
            Padding = new Thickness(10, 7, 10, 7),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Background = current
                ? ThemeBrushes.Themed(this, "SettingsRowBrush")
                : new SolidColorBrush(Microsoft.UI.Colors.Transparent),
        };

        row.Click += OnRowClick;
        AutomationProperties.SetName(row, $"{nativeName} — {englishName}");

        return row;
    }
}
