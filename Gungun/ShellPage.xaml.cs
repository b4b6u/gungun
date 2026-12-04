using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Gungun.Services;
using Gungun.Settings;
using Gungun.ViewModels;

namespace Gungun;

/// <summary>
/// The shell's own section of the settings window: how the notch sits on screen, what it is made of,
/// how much of the desktop it lets through, and where the folded pill lives when it is not open.
/// </summary>
/// <remarks>
/// It shares the <see cref="AppearanceSettingsViewModel"/> with the Appearance page rather than
/// building a second one - two view models over one settings object would each save the whole file
/// and each raise their own change notifications, and the previews would drift apart the moment a
/// slider moved on one page while the other was open.
/// </remarks>
public sealed partial class ShellPage : UserControl
{
    private readonly WorkspaceSettings _settings;
    private bool _syncing;

    public ShellPage(AppearanceSettingsViewModel viewModel, WorkspaceViewModel workspace)
    {
        InitializeComponent();

        ViewModel = viewModel;
        Workspace = workspace;
        _settings = workspace.Settings;

        _syncing = true;
        WindowModeBox.SelectedIndex = Math.Max(0, Array.IndexOf(AppearanceIds.WindowModes, _settings.WindowMode));
        AppStyleBox.SelectedIndex = Math.Max(0, Array.IndexOf(AppearanceIds.Styles, _settings.AppStyle));
        PillModeBox.SelectedIndex = Math.Max(0, Array.IndexOf(AppearanceIds.PillModes, Workspace.PillMode));
        _syncing = false;

        RefreshPreview();

        ViewModel.PropertyChanged += OnViewModelPropertyChanged;
        Workspace.PropertyChanged += OnWorkspacePropertyChanged;
        Unloaded += (_, _) =>
        {
            ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
            Workspace.PropertyChanged -= OnWorkspacePropertyChanged;
        };
    }

    public AppearanceSettingsViewModel ViewModel { get; }

    /// <summary>The workspace: the pill's own three-way choice and hover-to-open, not appearance.</summary>
    public WorkspaceViewModel Workspace { get; }

    private void OnViewModelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(ViewModel.GlassOpacity):
            case nameof(ViewModel.Accent):
            case nameof(ViewModel.AppStyle):
                RefreshPreview();
                break;
        }
    }

    private void OnWorkspacePropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Workspace.PillMode))
        {
            _syncing = true;
            PillModeBox.SelectedIndex = Math.Max(0, Array.IndexOf(AppearanceIds.PillModes, Workspace.PillMode));
            _syncing = false;
        }
    }

    /// <summary>Paints the previews from the values the notch is actually wearing.</summary>
    private void RefreshPreview()
    {
        var tint = new SolidColorBrush(AppearanceService.TintColor(_settings));
        var accent = new SolidColorBrush(AppearanceService.AccentColor(_settings));

        NavPreview.Background = tint;
        GlassPreview.Background = tint;
        PreviewWorkspace.Background = accent;
    }

    private void OnWindowModeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing || WindowModeBox.SelectedItem is not ComboBoxItem { Tag: string tag })
        {
            return;
        }

        ViewModel.WindowMode = tag;
    }

    private void OnAppStyleChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing || AppStyleBox.SelectedItem is not ComboBoxItem { Tag: string tag })
        {
            return;
        }

        ViewModel.AppStyle = tag;
    }

    private void OnPillModeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing || PillModeBox.SelectedItem is not ComboBoxItem { Tag: string tag })
        {
            return;
        }

        Workspace.PillMode = AppearanceIds.NormalizePillMode(tag);
    }
}
