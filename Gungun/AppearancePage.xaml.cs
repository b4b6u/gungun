using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Gungun.Services;
using Gungun.Settings;
using Gungun.ViewModels;
using Windows.Storage.Pickers;
using WinColor = global::Windows.UI.Color;
using WinRT.Interop;
using Gungun.Localization;

namespace Gungun;

/// <summary>
/// The Appearance section of the settings window: the accent the glass is tinted, the palette, and
/// the type and motion switches. The finish itself - clarity, outlines, card transparency, where the
/// pill sits - lives on <see cref="ShellPage"/>.
/// </summary>
/// <remarks>
/// Every control writes through <see cref="AppearanceSettingsViewModel"/>, which saves and then
/// applies through <see cref="AppearanceService"/> - the same brush mutation the notch already
/// listens to, so the change lands there with no message bus and no restart.
/// </remarks>
public sealed partial class AppearancePage : UserControl
{
    private readonly Window _owner;
    private readonly WorkspaceSettings _settings;
    private readonly Flyout _customAccentFlyout;
    private readonly ColorPicker _customAccentPicker;

    public AppearancePage(WorkspaceViewModel workspace, Window owner)
    {
        InitializeComponent();

        _owner = owner;
        _settings = workspace.Settings;

        // The custom swatch opens this. A Flyout cannot live in the page's visual tree, so it is
        // built here and shown against the swatch that asked for it.
        _customAccentPicker = new ColorPicker
        {
            IsAlphaEnabled = false,
            IsColorChannelTextInputVisible = false,
            IsColorSliderVisible = true,
            IsColorSpectrumVisible = true,
            IsHexInputVisible = true,
            IsMoreButtonVisible = false,
        };

        // The handler reads ViewModel when the wheel turns, not when this line runs, so it is
        // wired here and safe: nothing can pick a colour before the page is on screen.
        _customAccentPicker.ColorChanged += (_, args) => SetCustomAccent(args.NewColor);

        _customAccentFlyout = new Flyout
        {
            Placement = Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.Bottom,
            Content = new StackPanel
            {
                Spacing = 8,
                Children =
                {
                    new TextBlock
                    {
                        Text = Loc.T("appearancepage.pick-accent", "Pick your accent"),
                        FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                        FontSize = Application.Current.Resources["FontSizeAuxLabel"] is double size ? size : 12,
                    },
                    new TextBlock
                    {
                        Text = Loc.T("appearancepage.accent-hint", "Gungun keeps the glass dark enough for its lettering whatever you choose."),
                        Style = Application.Current.Resources["SettingsHintText"] as Style,
                        TextWrapping = TextWrapping.Wrap,
                        MaxWidth = 260,
                    },
                    _customAccentPicker,
                },
            },
        };

        ViewModel = new AppearanceSettingsViewModel(workspace.Settings, workspace.SaveSettings);

        StyleSegments();

        ViewModel.PropertyChanged += OnViewModelPropertyChanged;
        Unloaded += (_, _) => ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
    }

    public AppearanceSettingsViewModel ViewModel { get; }

    private void OnViewModelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(ViewModel.CurrentTheme):
                StyleSegments();
                break;
        }
    }

    private void StyleSegments()
    {
        var mode = ViewModel.CurrentTheme;

        foreach (var (button, value) in new[]
                 {
                     (SystemSegment, AppThemeMode.System),
                     (LightSegment, AppThemeMode.Light),
                     (DarkSegment, AppThemeMode.Dark),
                 })
        {
            var active = mode == value;

            // Both brushes are read from the theme dictionary the settings window repaints, so the
            // chosen segment is a raised pill in the dark theme and a light grey one in the light
            // theme. This used to hold a dark literal captured at construction, which is why the
            // selected segment stayed a black slab on a white card.
            button.Background = active
                ? ThemeBrushes.Themed(this, "SettingsRowBrush")
                : new SolidColorBrush(Microsoft.UI.Colors.Transparent);
            button.Foreground = ThemeBrushes.Themed(this, active ? "SettingsInkBrush" : "SettingsMutedBrush");
            button.FontWeight = active
                ? Microsoft.UI.Text.FontWeights.SemiBold
                : Microsoft.UI.Text.FontWeights.Normal;
        }
    }

    private void OnThemeSegmentClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string tag })
        {
            return;
        }

        ViewModel.CurrentTheme = tag switch
        {
            AppearanceIds.Light => AppThemeMode.Light,
            AppearanceIds.Dark => AppThemeMode.Dark,
            _ => AppThemeMode.System,
        };
    }

    private void SetCustomAccent(WinColor color) => ViewModel.SetCustomAccent(color);

    private void OnAccentClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string id } button)
        {
            return;
        }

        if (AppearanceIds.IsCustomAccent(id))
        {
            // The dot is the way into the picker, not a colour of its own: open it showing whatever
            // is stored so the wheel starts where the shell already is.
            _customAccentPicker.Color = ViewModel.CustomAccentColor;
            _customAccentFlyout.ShowAt(button);
            return;
        }

        ViewModel.Accent = id;
    }


    private async void OnImportFontClick(object sender, RoutedEventArgs e)
    {
        var picker = new FileOpenPicker();
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(_owner));
        picker.FileTypeFilter.Add(".ttf");
        picker.FileTypeFilter.Add(".otf");

        var file = await picker.PickSingleFileAsync();
        if (file is null)
        {
            return;
        }

        FontStatusText.Text = ViewModel.ImportFont(file.Path);
    }

    private void OnClearFontClick(object sender, RoutedEventArgs e)
    {
        ViewModel.ClearCustomFont();
        FontStatusText.Text = ViewModel.FontStatus;
    }
}
