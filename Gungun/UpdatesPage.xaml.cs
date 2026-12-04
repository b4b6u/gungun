using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Gungun.Localization;
using Gungun.Services;
using Gungun.Services.Updates;
using Gungun.Settings;
using Gungun.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.System;

namespace Gungun;

/// <summary>
/// The Updates pane: the build you are on, the one choice that decides how updates arrive, and the
/// state of a pending release. It owns no timer of its own - the window runs the delayed startup
/// check at launch, and this class draws whatever <see cref="UpdateService.Shared"/> reports.
/// </summary>
/// <remarks>
/// Every label is built through <see cref="Loc"/>, and the ones a language switch can reach are
/// re-rendered from <see cref="Render"/>, so the pane is redrawn by the same method that draws it
/// first. Nothing here talks to the network directly: one service instance, one state, drawn once.
/// </remarks>
public sealed partial class UpdatesPage : UserControl
{
    private readonly WorkspaceViewModel _viewModel;
    private readonly UpdateService _service;
    private bool _busy;
    private bool _settingMode;

    public UpdatesPage(WorkspaceViewModel viewModel)
    {
        InitializeComponent();

        _viewModel = viewModel;
        _service = UpdateService.Shared;
        _service.Changed += OnServiceChanged;

        // A language switch does not rebuild this pane - it is not part of the rail - so the
        // labels that carry a version, a time or a status are drawn again here.
        LocalizationService.Instance.LanguageChanged += OnLanguageChanged;
        Unloaded += OnUnloaded;

        VersionText.Text = Loc.T("updatespage.version-value", "Gungun v{version}", new { version = _service.CurrentVersion });

        Render();
    }

/// <summary>
/// Draws the pane from the service's current state. Called on every change the service raises,
    /// on a language switch, and under the lock that serialises the two.
/// </summary>
internal void Render()
{
    var state = _service.State;
    var release = _service.Pending;

    CheckButton.IsEnabled = !_busy && state != UpdateCheckState.Checking;
    CheckButton.Content = state == UpdateCheckState.Checking
    ? Loc.T("updatespage.checking", "Checking…")
    : Loc.T("updatespage.check-for-updates", "Check for updates");

    var stamp = UpdateService.ReadLastCheck(_viewModel.Settings);
    LastCheckedText.Text = stamp is { } last
    ? Loc.T(
        "updatespage.last-checked-at",
        "Last checked {time}",
        new { time = Dates.When(DateShape.Time, last.ToLocalTime()) })
    : Loc.T("updatespage.last-checked-never", "Not checked yet.");

    var note = state switch
    {
        UpdateCheckState.Failed => Loc.T("updatespage.check-failed", "Gungun could not reach the release page just now. It will try again later."),
            UpdateCheckState.UpToDate => Loc.T("updatespage.up-to-date", "Gungun is up to date."),
            _ => null,
    };

// The failure text from the service is a diagnostic for the log, not a sentence for the
// pane: what the pane says is the translated one-liner above.
CheckNote.Text = note ?? string.Empty;
CheckNote.Visibility = note is null ? Visibility.Collapsed : Visibility.Visible;

_settingMode = true;
AutomaticChoice.IsChecked = UpdateModes.IsAutomatic(_viewModel.Settings.UpdateMode);
ManualChoice.IsChecked = !AutomaticChoice.IsChecked.GetValueOrDefault();
_settingMode = false;

UpdateCard.Visibility = release is null || state is UpdateCheckState.Idle or UpdateCheckState.UpToDate
? Visibility.Collapsed
: Visibility.Visible;

if (UpdateCard.Visibility != Visibility.Visible || release is null)
{
    return;
}

UpdateHeadline.Text = Loc.T(
    "updatespage.available-title",
    "Gungun v{version} is available",
    new { version = release.Version });

UpdateStatus.Text = state switch
{
    UpdateCheckState.Ready => Loc.T("updatespage.ready-to-restart", "Downloaded and checked. Gungun restarts into the new version."),
        _ when _service.Progress > 0 => Loc.T(
        "updatespage.downloading",
        "Downloading… {percent}%",
        new { percent = ((int)(_service.Progress * 100)).ToString(CultureInfo.CurrentCulture) }),
        _ => Loc.T(
        "updatespage.available-body",
        "A newer build has been published. It installs over this one; your tasks, notes and settings stay where they are."),
};

var downloading = _service.Progress > 0 && state != UpdateCheckState.Ready;
UpdateProgress.Visibility = downloading ? Visibility.Visible : Visibility.Collapsed;
UpdateProgress.Value = Math.Clamp(_service.Progress, 0, 1);

var notes = NotesPreview(release.Notes, 4);
NotesExpander.Visibility = notes.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
NotesText.Text = notes;

PrimaryButton.Content = state == UpdateCheckState.Ready
? Loc.T("updatespage.restart-to-update", "Restart to update")
: Loc.T("updatespage.download-and-install", "Download & install");
PrimaryButton.IsEnabled = !_busy && !downloading;

var failure = _busy ? null : _service.Failure;

// A check failure is already said under the version card; only a download failure
// belongs beside the button that started it.
FailureText.Text = failure is { Length: > 0 } ? Loc.T("updatespage.download-failed", "The update could not be downloaded. Check your connection and try again.") : string.Empty;
FailureText.Visibility = failure is { Length: > 0 } ? Visibility.Visible : Visibility.Collapsed;
}

/// <summary>
/// The first few lines of a release body, with the markdown headings roughly intact. Shared
/// with the offer dialog in Settings so the pane and the pop-up cannot show different notes.
/// </summary>
internal static string NotesPreview(string body, int count)
{
    if (string.IsNullOrWhiteSpace(body))
    {
        return string.Empty;
    }

var lines = body
.Split('\n')
.Select(line => line.TrimEnd())
.Where(line => line.Length > 0)
.Select(line => line.StartsWith("#", StringComparison.Ordinal) ? line.TrimStart('#', ' ') : line)
.Take(count)
.ToArray();

return string.Join(Environment.NewLine, lines);
}

private void OnServiceChanged(object? sender, EventArgs e) =>
    DispatcherQueue.TryEnqueue(Render);

private void OnLanguageChanged(object? sender, EventArgs e) =>
    DispatcherQueue.TryEnqueue(Render);

private void OnUnloaded(object sender, RoutedEventArgs e)
{
    _service.Changed -= OnServiceChanged;
    LocalizationService.Instance.LanguageChanged -= OnLanguageChanged;
}

private async void OnCheckClick(object sender, RoutedEventArgs e) => await CheckAsync();

private async void OnPrimaryClick(object sender, RoutedEventArgs e) => await InstallAsync();

private void OnModeChecked(object sender, RoutedEventArgs e)
{
    if (_settingMode)
    {
        return;
    }

_viewModel.UpdateAutomatic = AutomaticChoice.IsChecked == true;
Render();
}

/// <summary>A manual look: always asks GitHub, whatever the cooldown says.</summary>
internal async Task CheckAsync()
{
    if (_busy)
    {
        return;
    }

_busy = true;
Render();

try
{
    await _service.RefreshAsync(_viewModel.Settings, force: true);
}
finally
{
    _busy = false;
    Render();
}
}

/// <summary>
/// Download, verify and hand over to the installer. A ready file skips straight to the swap,
    /// which is what makes the Automatic mode's button a restart rather than a second download.
/// </summary>
internal async Task InstallAsync()
{
    if (_busy)
    {
        return;
    }

_busy = true;
Render();

try
{
    if (!_service.IsReady && !await _service.DownloadPendingAsync())
    {
        return;
    }

App.Shared?.RestartForUpdate();
}
finally
{
    _busy = false;
    Render();
}
}

/// <summary>Opens the release page for a person who wants the notes in full.</summary>
internal async Task OpenReleasePageAsync()
{
    if (_service.Pending?.HtmlUrl is not { Length: > 0 } url)
    {
        return;
    }

try
{
    await Launcher.LaunchUriAsync(new Uri(url));
}
catch (Exception ex)
{
    AppLogger.Log("The release page could not be opened", ex);
}
}
}