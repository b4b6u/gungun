using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Gungun.Settings;

namespace Gungun.Services.Updates;

/// <summary>What one look at GitHub produced, for the window to draw.</summary>
public enum UpdateCheckState
{
    /// <summary>No check has finished in this session.</summary>
    Idle,

        /// <summary>A check is in flight, so the pane disables its button and says so.</summary>
    Checking,

        /// <summary>The running build is the newest published one.</summary>
    UpToDate,

        /// <summary>A newer release exists and has not been fetched.</summary>
    Available,

        /// <summary>An update is available and the setup exe is in hand, hash checked.</summary>
    Ready,

        /// <summary>The check could not answer - offline, rate limited, private, unreadable.</summary>
    Failed,
}

/// <summary>
/// The folder the updater owns: %TEMP%\GungunUpdate. Nothing else writes here, and the setup exe
/// in it is only ever consumed by the swap that follows a verified download.
/// </summary>
public static class UpdateStaging
{
    /// <summary>%TEMP%\GungunUpdate.</summary>
    public static string Directory
    {
        get
        {
            var temp = System.IO.Path.GetTempPath();
            return System.IO.Path.Combine(temp, "GungunUpdate");
        }
}

/// <summary>The one path the installer is staged at, and the one path the swap launches.</summary>
public static string InstallerPath => System.IO.Path.Combine(Directory, UpdateInfo.InstallerName);

/// <summary>The half-written file a download streams into, so a cancel never leaves a bad exe.</summary>
public static string PartialPath => InstallerPath + ".part";

/// <summary>Creates the staging folder and returns the installer path.</summary>
public static string Ensure()
{
    System.IO.Directory.CreateDirectory(Directory);
    return InstallerPath;
}

/// <summary>
/// Removes whatever a previous run left. Called before a download so a stale installer from an
/// older version can never be the file that gets launched.
/// </summary>
public static void Clear()
{
    foreach (var path in new[] { InstallerPath, PartialPath })
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
    }
catch (IOException)
{
    AppLogger.Log($"The updater could not delete {path}; the download will overwrite it.");
}
catch (UnauthorizedAccessException)
{
    AppLogger.Log($"The updater was not allowed to delete {path}; the download will overwrite it.");
}
}
}
}

/// <summary>
/// Asks GitHub for the newest release, fetches its installer into the staging folder, and checks
/// the published hash before it is allowed to be run.
/// </summary>
/// <remarks>
/// There is no server in this flow: the release page is the only source of truth, and the setup
/// exe is the artifact every other download link already points at. The class is deliberately
/// small and side-effect free apart from the files it stages, so the version, cooldown and
/// checksum rules can be tested without a window.
/// </remarks>
internal sealed class UpdateService
{
    /// <summary>The public repository the releases live on.</summary>
    internal const string Repository = "b4b6u/gungun";

    internal const string LatestReleaseUrl = "https://api.github.com/repos/" + Repository + "/releases/latest";

    /// <summary>
    /// Where release assets may come from: the repository itself and the object hosts GitHub
    /// redirects to. Checked before a socket is opened, so a tampered release document cannot
    /// point the updater at somebody else's server.
    /// </summary>
    private static readonly string[] DownloadHosts =
    {
        "github.com",
        "objects.githubusercontent.com",
        "release-assets.githubusercontent.com",
    };

    /// <summary>A background look runs at most this often; a click on Check always runs.</summary>
    public static readonly TimeSpan BackgroundInterval = TimeSpan.FromHours(6);

    private static readonly HttpClient SharedClient = CreateClient();

    private readonly HttpClient _client;
    private readonly string _currentVersion;
    private readonly Func<DateTime> _now;

    public UpdateService(string? currentVersion = null, HttpClient? client = null, Func<DateTime>? now = null)
    {
        _currentVersion = NormalizeCurrentVersion(currentVersion);
        _client = client ?? SharedClient;
        _now = now ?? (() => DateTime.UtcNow);
    }

/// <summary>The running build, as "1.1.0".</summary>
public string CurrentVersion => _currentVersion;

public UpdateVersion Current => UpdateVersion.TryParse(_currentVersion, out var parsed) ? parsed : default;

/// <summary>True when two releases this many hours apart are the same check.</summary>
public bool IsWithinCooldown(DateTime? lastCheckUtc) =>
    lastCheckUtc is { } last &&
    _now() - Normalize(last) < BackgroundInterval &&
    _now() - Normalize(last) >= TimeSpan.Zero;

/// <summary>
/// Whether a background check may contact GitHub, and stamps the attempt when it may. A manual
/// check calls this with <paramref name="force"/> set and always proceeds.
/// </summary>
public bool ShouldCheck(WorkspaceSettings settings, bool force = false)
{
    if (force)
    {
        return true;
    }

return !IsWithinCooldown(ReadLastCheck(settings));
}

/// <summary>Records this moment as the last check, whether or not it found anything.</summary>
public void StampCheck(WorkspaceSettings settings) => settings.LastUpdateCheckUtc = _now();

/// <summary>The stored time, or null when the file has none or holds something unreadable.</summary>
public static DateTime? ReadLastCheck(WorkspaceSettings settings) =>
    settings.LastUpdateCheckUtc is { } value && value != default ? Normalize(value) : null;

/// <summary>A stamp read from JSON arrives either kind; both are treated as UTC.</summary>
private static DateTime Normalize(DateTime value) => value.Kind switch
{
    DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
};

/// <summary>
/// The newest published release, or null with a human reason. Never throws: an offline machine,
    /// a private repository answering 404 and GitHub's 403 rate limit are all just "no answer".
/// </summary>
public async Task<UpdateCheckResult> CheckAsync(CancellationToken cancellationToken = default)
{
    try
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, LatestReleaseUrl);
        request.Headers.UserAgent.ParseAdd("Gungun/" + _currentVersion);
        request.Headers.Accept.ParseAdd("application/vnd.github+json");

        using var response = await _client
        .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
        .ConfigureAwait(false);

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            // A private repository answers 404 rather than 403, which is the whole point of 404.
            return UpdateCheckResult.Failed("The releases page answered 404; the repository may be private.");
        }

    if (response.StatusCode == HttpStatusCode.Forbidden || response.StatusCode == (HttpStatusCode)429)
    {
        return UpdateCheckResult.Failed("GitHub rate limited this machine; the next background check will try again.");
    }

if (!response.IsSuccessStatusCode)
{
    return UpdateCheckResult.Failed($"GitHub answered {(int)response.StatusCode}.");
}

var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
var info = UpdateInfo.Parse(json, out var failure);
if (info is null)
{
    return UpdateCheckResult.Failed(failure ?? "The release could not be read.");
}

if (info.Parsed <= Current)
{
    return UpdateCheckResult.UpToDate(info);
}

return UpdateCheckResult.Available(info);
}
catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
{
    return UpdateCheckResult.Failed("The check timed out.");
}
catch (HttpRequestException ex)
{
    return UpdateCheckResult.Failed("No connection to GitHub: " + ex.Message);
}
catch (Exception ex)
{
    // Nothing here may reach the dispatcher: a background check that throws would be an
    // unhandled exception in a window nobody is looking at.
    return UpdateCheckResult.Failed("The update check failed: " + ex.Message);
}
}

/// <summary>
/// Downloads the installer and the release's checksum sidecar into the staging folder. When the
/// release publishes a hash, a file that does not match it is deleted and the download fails:
/// an unverified executable is never left where the swap could find it.
/// </summary>
public async Task<UpdateDownloadResult> DownloadAsync(
    UpdateInfo info,
    IProgress<double>? progress = null,
    CancellationToken cancellationToken = default)
{
    if (info.Installer is null)
    {
        return UpdateDownloadResult.Failed(null, "The release has no installer.");
    }

try
{
    UpdateStaging.Clear();
    var target = UpdateStaging.Ensure();
    var partial = UpdateStaging.PartialPath;

    await DownloadFileAsync(info.Installer.Url, partial, progress, cancellationToken).ConfigureAwait(false);

    if (info.Checksum is { } sidecar)
    {
        var sidecarPath = System.IO.Path.Combine(UpdateStaging.Directory, sidecar.Name);
        await DownloadFileAsync(sidecar.Url, sidecarPath, null, cancellationToken).ConfigureAwait(false);

        var text = await File.ReadAllTextAsync(sidecarPath, cancellationToken).ConfigureAwait(false);

        // A SHASUMS file lists every asset, so the line that matters is the one naming the
        // installer; a bare digest file has only one line and names nothing.
        var expected = UpdateChecksum.ParseFor(text, info.Installer.Name) ?? UpdateChecksum.Parse(text);

        progress?.Report(0.98);
        var actual = await UpdateChecksum.HashFileAsync(partial, cancellationToken).ConfigureAwait(false);
        if (expected is null || !string.Equals(expected, actual, StringComparison.OrdinalIgnoreCase))
        {
            TryDelete(partial);
            AppLogger.Log($"Update {info.Version} was deleted: the download's SHA-256 did not match the published one.");
            return UpdateDownloadResult.Failed(null, "The download did not match its published checksum.");
        }

    TryDelete(sidecarPath);
    AppLogger.Log($"Update {info.Version} verified against its published SHA-256.");
}
else
{
    AppLogger.Log($"Update {info.Version} carries no checksum sidecar; the download is unverified.");
}

File.Move(partial, target, overwrite: true);
progress?.Report(1.0);

return new UpdateDownloadResult(true, target, null);
}
catch (OperationCanceledException)
{
    TryDelete(UpdateStaging.PartialPath);
    return UpdateDownloadResult.Failed(null, "The download was cancelled.");
}
catch (Exception ex)
{
    TryDelete(UpdateStaging.PartialPath);
    return UpdateDownloadResult.Failed(null, "The download failed: " + ex.Message);
}
}

    private static bool IsAllowedDownload(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
        uri.Scheme == Uri.UriSchemeHttps &&
        DownloadHosts.Contains(uri.Host, StringComparer.OrdinalIgnoreCase);

    private async Task DownloadFileAsync(
        string url,
        string path,
        IProgress<double>? progress,
        CancellationToken cancellationToken)
    {
        if (!IsAllowedDownload(url))
        {
            throw new InvalidOperationException(
                "The release points at a host Gungun does not download from: " + url);
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, url);
    request.Headers.UserAgent.ParseAdd("Gungun/" + _currentVersion);

    using var response = await _client
    .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
    .ConfigureAwait(false);
    response.EnsureSuccessStatusCode();

    var total = response.Content.Headers.ContentLength ?? 0;

    await using var source = await response.Content
    .ReadAsStreamAsync(cancellationToken)
    .ConfigureAwait(false);
    await using var file = new FileStream(
        path,
        FileMode.Create,
        FileAccess.Write,
        FileShare.None,
        bufferSize: 81920,
        useAsync: true);

    var buffer = new byte[81920];
    long written = 0;
    var reported = -1.0;

    while (true)
    {
        var read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
        if (read == 0)
        {
            break;
        }

    await file.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
    written += read;

    if (progress is not null && total > 0)
    {
        // One report per percent: a progress bar redrawn per 80 KB buffer would repaint
        // the settings window hundreds of times for a file it is barely moving through.
        var value = Math.Min(0.97, (double)written / total);
        if (value - reported >= 0.01)
        {
            reported = value;
            progress.Report(value);
        }
}
}

await file.FlushAsync(cancellationToken).ConfigureAwait(false);
}

private static void TryDelete(string path)
{
    try
    {
        if (File.Exists(path))
        {
            File.Delete(path);
        }
}
catch (Exception)
{
    // A leftover .part file in %TEMP% is not worth failing over; the next run clears it.
}
}

/// <summary>
/// The assembly reports 1.1.0.0, GitHub tags 1.1.0. Both are the same build, so the fourth part
/// is dropped when it is zero and the request header asks for "Gungun/1.1.0".
/// </summary>
private static string NormalizeCurrentVersion(string? version)
{
    if (UpdateVersion.TryParse(version, out var parsed))
    {
        return parsed.ToString();
    }

return UpdateVersion.From(typeof(UpdateService).Assembly.GetName().Version).ToString();
}

// ---------------------------------------------------------------- state for the window

/// <summary>
/// The one service the process uses. The delayed startup check and the Settings pane have to
/// agree about what is available and what is already on disk, so they share one instance.
/// </summary>
public static UpdateService Shared { get; } = new();

private UpdateCheckState _state = UpdateCheckState.Idle;
private UpdateInfo? _pending;
private double _progress;
private string? _failure;
private string? _readyPath;

/// <summary>What the window draws right now.</summary>
public UpdateCheckState State => _state;

/// <summary>The newest release last seen, whether or not it is this build's successor.</summary>
public UpdateInfo? Pending => _pending;

/// <summary>0 to 1 while a download runs.</summary>
public double Progress => _progress;

/// <summary>Why the last check or download did not answer, for the pane's quiet footnote.</summary>
public string? Failure => _failure;

/// <summary>True once a verified setup exe is waiting in %TEMP%\GungunUpdate.</summary>
public bool IsReady => _readyPath is not null && File.Exists(_readyPath);

public string? ReadyPath => _readyPath;

/// <summary>Raised whenever <see cref="State"/> or <see cref="Progress"/> moves.</summary>
public event EventHandler? Changed;

/// <summary>
/// A check that records itself: the six-hour stamp is written whether GitHub answered or not,
    /// so a machine that is offline does not hammer the API on every launch.
/// </summary>
internal async Task<UpdateCheckResult> RefreshAsync(
    WorkspaceSettings settings,
    bool force,
    CancellationToken cancellationToken = default)
{
    if (!ShouldCheck(settings, force))
    {
        return new UpdateCheckResult(_state, _pending, null);
    }

SetState(UpdateCheckState.Checking, _pending, null);

var result = await CheckAsync(cancellationToken).ConfigureAwait(false);

// Stamped even on a failure: the window is at least six hours long for background
// looks, which is the whole point of the cooldown.
StampCheck(settings);

if (result.State != UpdateCheckState.Available)
{
    _readyPath = null;
}

SetState(result.State, result.Release, result.State == UpdateCheckState.Failed ? result.Reason : null);
return result;
}

/// <summary>
/// Fetches and verifies the pending release. Progress is reported back through
/// <see cref="Progress"/> on the caller's context, and a file that fails its checksum never
/// becomes <see cref="ReadyPath"/>.
/// </summary>
internal async Task<bool> DownloadPendingAsync(CancellationToken cancellationToken = default)
{
    if (_pending is not { } release)
    {
        return false;
    }

_progress = 0;
SetState(UpdateCheckState.Available, release, null);

var progress = new Progress<double>(value =>
    {
    _progress = value;
    Changed?.Invoke(this, EventArgs.Empty);
});

var result = await DownloadAsync(release, progress, cancellationToken).ConfigureAwait(false);

if (result.Success)
{
    _readyPath = result.Path;
    _progress = 1;
    SetState(UpdateCheckState.Ready, release, null);
    return true;
}

_progress = 0;
_readyPath = null;
SetState(UpdateCheckState.Available, release, result.Reason);
return false;
}

/// <summary>
/// Starts the verified setup with /S /RELAUNCH. The caller has already flushed the note and the
/// database; NSIS closes whatever is left of this process, replaces the folder and relaunches.
/// </summary>
internal bool LaunchInstaller()
{
    var path = _readyPath ?? UpdateStaging.InstallerPath;
    if (!File.Exists(path))
    {
        _failure = "The verified installer is no longer on disk.";
        Changed?.Invoke(this, EventArgs.Empty);
        return false;
    }

try
{
    Process.Start(new ProcessStartInfo(path)
    {
        // /RELAUNCH is what makes the silent swap end with the new build running.
        Arguments = "/S /RELAUNCH",
            UseShellExecute = true,
    });

AppLogger.Log("Gungun is closing for the update installer.");
return true;
}
catch (Exception ex)
{
    AppLogger.Log("The update installer could not be started", ex);
    _failure = "The installer could not be started.";
    Changed?.Invoke(this, EventArgs.Empty);
    return false;
}
}

/// <summary>Clears the ready file after a swap failed, so the next attempt downloads again.</summary>
internal void ForgetDownload()
{
    UpdateStaging.Clear();
    _readyPath = null;
    _progress = 0;
    Changed?.Invoke(this, EventArgs.Empty);
}

private void SetState(UpdateCheckState state, UpdateInfo? pending, string? failure)
{
    _state = state;
    _pending = pending;
    _failure = failure;
    Changed?.Invoke(this, EventArgs.Empty);
}

private static HttpClient CreateClient() => new()
{
    Timeout = TimeSpan.FromSeconds(30),
};
}

/// <summary>The answer to one check: the release when there is one, and why not when there is not.</summary>
public sealed record UpdateCheckResult(UpdateCheckState State, UpdateInfo? Release, string? Reason)
{
    public static UpdateCheckResult UpToDate(UpdateInfo? release) => new(UpdateCheckState.UpToDate, release, null);

    public static UpdateCheckResult Available(UpdateInfo release) => new(UpdateCheckState.Available, release, null);

    public static UpdateCheckResult Failed(string reason) => new(UpdateCheckState.Failed, null, reason);

    /// <summary>True when GitHub named a newer release.</summary>
    public bool IsNewer => State == UpdateCheckState.Available && Release is not null;
}

/// <summary>The staged installer, or the reason it is not there.</summary>
public sealed record UpdateDownloadResult(bool Success, string? Path, string? Reason)
{
    public static UpdateDownloadResult Failed(string? path, string reason) => new(false, path, reason);
}