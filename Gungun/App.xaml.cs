using Microsoft.UI.Xaml;
using Gungun.Data;
using Gungun.Interop;
using Gungun.Services;
using Gungun.Services.Updates;
using Gungun.Settings;
using Gungun.ViewModels;

namespace Gungun;

/// <summary>
/// Application entry point. Gungun is a background agent: the overlay window is created,
/// primed (hotkeys + mouse hook attach to its HWND) and immediately hidden.
/// </summary>
public partial class App : Application
{
        private const string SingleInstanceMutexName = @"Local\Gungun.SingleInstance";
    private const string SingleInstanceEventName = @"Local\Gungun.ShowInstance";

    private static Mutex? _singleInstance;
    private static EventWaitHandle? _showInstanceEvent;

    private MainWindow? _window;

    /// <summary>The overlay, for windows that need to hand focus back to it (the week board does).</summary>
    internal static MainWindow? Shared { get; private set; }

    public App()
    {
        InitializeComponent();

        // Three nets, because WinUI only reports the first one. The UI handler catches dispatch
        // exceptions; the AppDomain handler catches background threads, finalizers and anything
        // thrown during shutdown; TaskScheduler catches faults nobody awaited.
        UnhandledException += OnUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        // Runs before the repository, settings store or logger touch the disk.
        MigrateLegacyWorkspace();

        if (!TryClaimSingleInstance())
        {
            // A second copy would double-register Alt+N and the mouse hook.
            Exit();
            return;
        }

        // Tripwire for the offline promise: any HttpClient call to something other than a
        // calendar provider is written to gungun.log instead of happening silently.
        NetworkGuard.Start();

        // Packaged builds get a desktop shortcut on first launch (MSIX has no install scripts);
        // the portable build has no package identity, so this is a no-op there.
        DesktopShortcut.Ensure();

        try
        {
            // A backup written before the updater started must come back before anything opens
            // the database or reads the settings: if the update failed, damaged a file or was
            // interrupted, this launch starts from the workspace the user had before it.
            if (!AppData.IsDemo)
            {
                Gungun.Services.Backup.PreUpdateBackup.RecoverIfNeeded(AppData.Root);
            }

            // The typeface is part of style parsing, so it is chosen before the first window
            // exists; every other appearance setting is applied once the window is built.
            var startup = new SettingsStore().Load();
            var showOnboarding = false;
            var runningVersion = UpdateService.Shared.CurrentVersion;
            string? updatedFrom = null;
            AppearanceService.ApplyStartupFont(startup);

            // The language is settled before the window is built too, so the first frame is already
            // in the right one: a person whose Windows is Japanese should never see Gungun flash
            // English on the way in. "auto" resolves against the OS here, once, and the resolved tag
            // is what the picker reports afterwards.
            Localization.LocalizationService.Instance.Initialize(startup.Language);

            if (AppData.IsDemo)
            {
                // Said once, loudly, in the log the demo's screenshots are taken beside: this run
                // cannot see the real database, and nothing it does survives into it.
                AppLogger.Log($"Demo mode: using {AppData.Root} and invented content.");

                // Seeds before the window exists. Doing it while the shell was binding its task list
                // crashed the process outright, and a demo is not a good place to find out what a
                // half-built view model does with rows arriving mid-layout.
                DemoWorkspace.SeedAsync(new WorkspaceRepository()).GetAwaiter().GetResult();
            }
            else
            {
                // A brand-new profile opens on a welcome rather than four empty cards. Written
                // before the window exists for the same reason the demo is: rows arriving while the
                // shell binds its list are a crash, and first launch is the worst place to test that.
                showOnboarding = SeedFirstRunWorkspace(startup);

                // Remember which build runs on this profile. A clean settings file has no record
                // yet, so an existing profile is not told it updated when the record is new. A
                // later launch whose running build is newer shows the short "What's new" note.
                updatedFrom = UpdateNotice.PreviousVersion(startup.LastRunVersion, runningVersion);
                if (!string.Equals(startup.LastRunVersion, runningVersion, StringComparison.Ordinal))
                {
                    startup.LastRunVersion = runningVersion;
                    if (!new SettingsStore().TrySave(startup))
                    {
                        AppLogger.Log("The running version could not be recorded in settings.json.");
                    }
                }
            }

                        _window = new MainWindow();
            Shared = _window;

            // A second launch of the app must wake this one rather than start a duplicate process.
            StartSingleInstanceListener(_window);

            // The saved look is painted before the first frame, so the overlay never flashes Paper.
            _window.ViewModel.ApplySavedTheme();

            // Activate once so the XAML/composition tree is live, then hide immediately:
            // Gungun must not present a primary window on launch.
            _window.Activate();
            _window.HideToBackground();

            // A brand-new profile gets the tour before anything else; the pill appears when the
            // tour closes. Other launches paint the pill only when "Always" asked for it.
            if (showOnboarding)
            {
                _window.ShowOnboarding();
            }
            else if (updatedFrom is not null)
            {
                _window.ShowWhatsNew(updatedFrom, runningVersion);
            }
            else if (_window.ViewModel.Settings.PillAlways && _window.ViewModel.Settings.ShowPill)
            {
                _window.ShowPillNow();
            }

            // The update check is deliberately last and deliberately quiet: twenty seconds
            // after the notch is up, never in the demo, and never anything a person has to
            // dismiss. A download in Automatic mode happens in the background; the swap
            // waits for a clean exit.
            if (!AppData.IsDemo)
            {
                _ = CheckForUpdatesQuietlyAsync(_window.ViewModel);
            }
        }
        catch (Exception ex)
        {
            AppLogger.Log("Gungun failed to start", ex);
            Exit();
        }
    }

    /// <summary>
    /// Writes the starter tasks and note for a profile that has never had them, and records that
    /// the decision was made so it is not made again. Nothing here may throw: a seed that fails is
    /// a log line, and the workspace simply opens empty as it used to.
    /// </summary>
    private static bool SeedFirstRunWorkspace(WorkspaceSettings settings)
    {
        try
        {
            var wasSeeded = settings.FirstRunSeeded;
            var result = FirstRunSeed
                .ApplyAsync(new WorkspaceFirstRunStore(new WorkspaceRepository()), settings.FirstRunSeeded)
                .GetAwaiter()
                .GetResult();

            if (result.Seeded)
            {
                AppLogger.Log("Seeded the first-run workspace: two starter tasks and the starter note.");
            }

            var changed = false;
            if (result.MarkSeeded)
            {
                settings.FirstRunSeeded = true;
                changed = true;
            }

            // The tour belongs to a profile born on this launch. A settings file that predates the
            // tour (null) is an upgrade, and so is one that already had tasks: both are marked done
            // so an existing user is not greeted as a new install. If the database could not be
            // opened, both flags stay as they were and the next launch tries again.
            if (settings.OnboardingDone is null && (wasSeeded || result.MarkSeeded))
            {
                settings.OnboardingDone = !result.Seeded;
                changed = true;
            }

            if (changed && !new SettingsStore().TrySave(settings))
            {
                AppLogger.Log("The first-run seed could not be recorded in settings.json.");
            }

            return settings.OnboardingDone == false;
        }
        catch (Exception ex)
        {
            AppLogger.Log("The first-run workspace could not be seeded", ex);
            return false;
        }
    }

    /// <summary>
    /// The delayed startup check. It respects the six-hour stamp, records every attempt so an
    /// offline machine does not retry on each launch, and reports nothing: a failure is a log
    /// line, never a dialog, a toast or a notch banner.
    /// </summary>
    private static async Task CheckForUpdatesQuietlyAsync(WorkspaceViewModel viewModel)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(20));

            var service = UpdateService.Shared;
            var settings = viewModel.Settings;
            if (!service.ShouldCheck(settings))
            {
                return;
            }

            var result = await service.RefreshAsync(settings, force: false);
            viewModel.SaveSettings();

            if (result.State == UpdateCheckState.Available && UpdateModes.IsAutomatic(settings.UpdateMode))
            {
                await service.DownloadPendingAsync();
            }
        }
        catch (Exception ex)
        {
            AppLogger.Log("The background update check failed", ex);
        }
    }
    /// <summary>
    /// One-time move of the folder the app used under an older name - %LOCALAPPDATA%\Nectar, and
    /// %LOCALAPPDATA%\TopSpace before that - into the Gungun folder, renaming the database, its
    /// SQLite companions and the log with it. Best effort: a failure leaves the old files
    /// untouched rather than starting from an empty workspace.
    /// </summary>
    private static void MigrateLegacyWorkspace()
    {
        // A demo run must not move anything, in either direction.
        if (AppData.IsDemo)
        {
            return;
        }

        try
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var legacy = WorkspaceMigration.FolderToAdopt(
                name => Directory.Exists(Path.Combine(local, name)));

            if (legacy is null)
            {
                // The folder may already have been adopted by an earlier run, taken before the
                // app knew to repoint the paths it had saved into it.
                RetargetStoredPaths(local);
                return;
            }

            var current = Path.Combine(local, WorkspaceMigration.CurrentFolder);
            Directory.Move(Path.Combine(local, legacy), current);

            var names = new List<string>();
            foreach (var file in new DirectoryInfo(current).GetFiles())
            {
                names.Add(file.Name);
            }

            foreach (var (from, to) in WorkspaceMigration.Renames(names))
            {
                var source = Path.Combine(current, from);
                var target = Path.Combine(current, to);
                if (File.Exists(source) && !File.Exists(target))
                {
                    File.Move(source, target);
                }
            }

            RetargetStoredPaths(local);
        }
        catch (Exception ex)
        {
            AppLogger.Log("Workspace migration from the legacy folder failed", ex);
        }
    }

    /// <summary>
    /// A settings file names files by full path, and those paths outlive the folder rename - the
    /// profile photograph and a custom font would stop loading. Repointed in place, once, and
    /// only towards a legacy folder that is no longer on disk, so an untouched older copy is
    /// never made to stand in for the workspace in use.
    /// </summary>
    private static void RetargetStoredPaths(string local)
    {
        var current = Path.Combine(local, WorkspaceMigration.CurrentFolder);
        var settingsPath = Path.Combine(current, "settings.json");
        if (!File.Exists(settingsPath))
        {
            return;
        }

        var text = File.ReadAllText(settingsPath);
        var updated = text;
        foreach (var name in WorkspaceMigration.LegacyFolders)
        {
            var legacyRoot = Path.Combine(local, name);
            if (!Directory.Exists(legacyRoot))
            {
                updated = WorkspaceMigration.RetargetPaths(updated, legacyRoot, current);
            }
        }

        if (!string.Equals(updated, text, StringComparison.Ordinal))
        {
            AtomicFile.WriteAllText(settingsPath, updated);
            AppLogger.Log("Stored paths now point into the Gungun folder.");
        }
    }

    /// <summary>
    /// Listens for a second launch of the app and brings the running window forward instead of
    /// letting a duplicate process start. Runs on a background thread for the life of the process.
    /// </summary>
    private void StartSingleInstanceListener(MainWindow window)
    {
        var dispatcher = window.DispatcherQueue;
        _ = Task.Run(() =>
        {
            while (true)
            {
                try
                {
                    if (_showInstanceEvent is null)
                    {
                        break;
                    }

                    _showInstanceEvent.WaitOne();
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch (Exception)
                {
                    break;
                }

                dispatcher.TryEnqueue(() =>
                {
                    try
                    {
                        window.ShowPillNow();
                        window.Activate();
                        NativeMethods.SetForegroundWindow(WinRT.Interop.WindowNative.GetWindowHandle(window));
                    }
                    catch (Exception ex)
                    {
                        AppLogger.Log("Bring to front on second launch failed", ex);
                    }
                });
            }
        });
    }

    private static bool TryClaimSingleInstance()
    {
        try
        {
            _singleInstance = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out var createdNew);
            if (createdNew)
            {
                _showInstanceEvent = new EventWaitHandle(false, EventResetMode.AutoReset, SingleInstanceEventName);
                return true;
            }

            // Another copy is running: wake it instead of starting a second process.
            try
            {
                using var existing = EventWaitHandle.OpenExisting(SingleInstanceEventName);
                existing.Set();
            }
            catch (Exception ex)
            {
                AppLogger.Log("Could not signal the running instance", ex);
            }

            return false;
        }
        catch (Exception ex)
        {
            // If the mutex cannot be created we still start; duplicates are the lesser evil.
            AppLogger.Log("Single-instance check failed", ex);
            return true;
        }
    }

    /// <summary>
    /// Exceptions raised on the XAML dispatcher. Handled is set so a single bad frame does not take
    /// the overlay down; the cost is that a genuinely corrupt UI state survives. A burst of faults is
    /// the signal that it is no longer one bad frame: after a handful inside a few seconds the
    /// exception is left unhandled, so the process exits with a crash record instead of looping on a
    /// broken window that never recovers.
    /// </summary>
    private void OnUnhandledException(object sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e)
    {
        CrashReporter.Write("Unhandled UI exception (dispatcher)", e.Exception);
        AppLogger.Log("Unhandled UI exception", e.Exception);

        if (!ShouldStopHandling(DateTime.UtcNow))
        {
            e.Handled = true;
            return;
        }

        AppLogger.Log("Repeated UI exceptions; leaving this one unhandled so the process restarts cleanly.");
        e.Handled = false;
    }

    private const int FaultLimit = 5;

    private static readonly TimeSpan FaultWindow = TimeSpan.FromSeconds(10);

    private static readonly object FaultGate = new();

    private static readonly Queue<DateTime> RecentFaults = new();

    /// <summary>
    /// True when the window already holds the maximum faults; each call records one and forgets the
    /// ones that have aged out, so the limit is a rate rather than a lifetime total.
    /// </summary>
    private static bool ShouldStopHandling(DateTime now)
    {
        lock (FaultGate)
        {
            RecentFaults.Enqueue(now);
            while (RecentFaults.Count > 0 && now - RecentFaults.Peek() > FaultWindow)
            {
                RecentFaults.Dequeue();
            }

            return RecentFaults.Count > FaultLimit;
        }
    }

    /// <summary>
    /// Fatal exceptions from non-UI threads. Nothing can prevent termination here, so the only job
    /// is to leave a record and give the log a chance to flush.
    /// </summary>
    private static void OnDomainUnhandledException(object sender, System.UnhandledExceptionEventArgs e)
    {
        var exception = e.ExceptionObject as Exception;
        var verdict = e.IsTerminating ? "terminating" : "non-terminating";

        CrashReporter.Write($"AppDomain unhandled exception ({verdict})", exception);
        if (exception is not null)
        {
            AppLogger.Log($"AppDomain unhandled exception ({verdict})", exception);
        }
        else
        {
            AppLogger.Log($"AppDomain unhandled exception ({verdict}): {e.ExceptionObject}");
        }
    }

    /// <summary>
    /// Faulted tasks that were never awaited. Without SetObserved these are rethrown on the
    /// finalizer thread and take the process down long after the failure was recoverable.
    /// </summary>
    private static void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        CrashReporter.Write("Unobserved task exception", e.Exception);
        AppLogger.Log("Unobserved task exception", e.Exception);

        e.SetObserved();
    }
}
