using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Gungun.ViewModels;
using Windows.ApplicationModel.DataTransfer;
using Gungun.Localization;

namespace Gungun;

/// <summary>
/// AI access, rendered inside the settings window instead of in a window of its own: the token a
/// client sends and the last few requests it made.
/// </summary>
public sealed partial class McpPage : UserControl
{
    public McpPage(WorkspaceViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
    }

    public WorkspaceViewModel ViewModel { get; }

    private void OnCopyTokenClick(object sender, RoutedEventArgs e)
    {
        var package = new DataPackage();
        package.SetText(ViewModel.McpToken);
        Clipboard.SetContent(package);

        CopyStatus.Text = Loc.T("mcppage.copied", "Copied");
    }

    private void OnRotateTokenClick(object sender, RoutedEventArgs e)
    {
        ViewModel.RotateMcpToken();
        CopyStatus.Text = Loc.T("mcppage.replaced", "Replaced — update your client");
    }
}
