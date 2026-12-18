using System.Globalization;
using Gungun.Localization;
using Gungun.Settings;

namespace Gungun.Services.Backup;

/// <summary>The result of checking the new passphrase and its confirmation field.</summary>
internal enum PassphraseCheck
{
    Ok,
    Missing,
    Mismatch,
}

/// <summary>
/// The decisions behind the automatic backup paths: sync when Gungun starts, an encrypted backup
/// when it closes, and the passphrase confirmation on Sync now. Kept out of the window classes so
/// the stored settings, the snapshot calls and the failure notices can be tested without WinUI.
/// </summary>
internal static class BackupAutomation
{
    /// <summary>
    /// Shared by the background timer sync and a manual "Sync now" so the two cannot run at
    /// the same time against the same database.
    /// </summary>
    internal static readonly System.Threading.SemaphoreSlim SyncLock = new(1, 1);

    /// <summary>
    /// Whether a reload may replace the in-memory note with the database copy. While the user is
    /// typing (a dirty note) the typed text wins and is re-saved instead.
    /// </summary>
    internal static bool ShouldOverwriteNoteOnInitialize(bool noteDirty) => !noteDirty;

    /// <summary>Whether saving only sync status may change the synced-preference timestamp.</summary>
    internal static bool ShouldBumpPreferencesUpdatedAt(bool preferencesChanged) => preferencesChanged;
    /// <summary>The notice shown when a sync leaves conflicts for the user to resolve.</summary>
    internal static string ConflictNotice(int count) =>
        count == 1
            ? Strings.Get(
                "settingswindow.sync-conflicts-found-one",
                "Sync found 1 conflict. Open Cloud Sync to resolve it.")
            : Strings.Get(
                "settingswindow.sync-conflicts-found",
                "Sync found {count} conflicts. Open Cloud Sync to resolve them.",
                ("count", count.ToString(CultureInfo.InvariantCulture)));

    /// <summary>Checks the typed passphrase before a sync runs.</summary>
    internal static PassphraseCheck CheckPassphrase(string? passphrase, string? confirmation)
    {
        if (string.IsNullOrWhiteSpace(passphrase) || passphrase.Length < CloudBackup.MinPassphraseLength)
        {
            return PassphraseCheck.Missing;
        }

        return string.Equals(confirmation, passphrase, StringComparison.Ordinal)
            ? PassphraseCheck.Ok
            : PassphraseCheck.Mismatch;
    }

    /// <summary>
    /// Shared-folder sync on start. Does nothing unless the switch is on, a passphrase is saved on
    /// this PC, a backup folder is set and the local database key could be read. A successful sync
    /// updates <see cref="WorkspaceSettings.LastSyncUtc"/> and
    /// <see cref="WorkspaceSettings.LastBackupUtc"/>; a failed one leaves both times alone and
    /// records <see cref="WorkspaceSettings.LastSyncError"/>.
    /// </summary>
    internal static BackupResult? SyncOnStart(
        WorkspaceSettings settings,
        string? rememberedPassphrase,
        byte[]? key,
        string databasePath) =>
        SyncInBackground(settings, rememberedPassphrase, key, databasePath);

    /// <summary>
    /// Shared-folder sync while Gungun stays open. It uses the same switch and remembered
    /// passphrase as the startup sync, so it does nothing when auto-sync is off or setup is
    /// incomplete.
    /// </summary>
    internal static BackupResult? SyncInBackground(
        WorkspaceSettings settings,
        string? rememberedPassphrase,
        byte[]? key,
        string databasePath)
    {
        if (!settings.AutoSyncOnStart
            || string.IsNullOrWhiteSpace(rememberedPassphrase)
            || key is null
            || string.IsNullOrWhiteSpace(settings.BackupFolder))
        {
            return null;
        }

        var result = CloudBackup.Sync(databasePath, key, settings.BackupFolder, rememberedPassphrase);
        RecordSyncResult(settings, result);
        return result;
    }

    /// <summary>
    /// Stores the visible result of a sync. A success moves the last-sync time and clears the
    /// error. A conflict leaves the time alone and clears the error because the conflict list is
    /// where the user acts. A failure keeps the last good time and stores the reason.
    /// </summary>
    internal static void RecordSyncResult(WorkspaceSettings settings, BackupResult result, DateTime? now = null)
    {
        if (result.Success)
        {
            var stamp = now ?? DateTime.UtcNow;
            settings.LastSyncUtc = stamp;
            settings.LastSyncError = string.Empty;
            settings.LastBackupUtc = stamp;
            return;
        }

        if (result.HasConflicts)
        {
            settings.LastSyncError = string.Empty;
            return;
        }

        settings.LastSyncError = string.IsNullOrWhiteSpace(result.Error)
            ? "The shared folder could not be synced."
            : result.Error;
        if (settings.LastSyncError.Length > 300)
        {
            settings.LastSyncError = settings.LastSyncError[..300];
        }
    }

    /// <summary>
    /// Automatic encrypted backup on exit. Does nothing unless the switch is on. When a guard
    /// stops the backup, the problem code is stored on the settings and shown on the next launch.
    /// A written backup clears an older notice and updates <see cref="WorkspaceSettings.LastBackupUtc"/>.
    /// </summary>
    internal static BackupResult? BackUpOnExit(
        WorkspaceSettings settings,
        string? savedPassphrase,
        byte[]? key,
        string databasePath)
    {
        if (!settings.AutoBackupOnExit)
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(settings.BackupFolder))
        {
            MarkExitProblem(settings, WorkspaceSettings.BackupExitNoFolder);
            return null;
        }

        if (string.IsNullOrWhiteSpace(savedPassphrase))
        {
            MarkExitProblem(settings, WorkspaceSettings.BackupExitNoPassphrase);
            return null;
        }

        if (key is null)
        {
            MarkExitProblem(settings, WorkspaceSettings.BackupExitNoKey);
            return null;
        }

        var result = CloudBackup.BackUp(databasePath, key, settings.BackupFolder, savedPassphrase);
        if (!result.Success)
        {
            MarkExitProblem(settings, WorkspaceSettings.BackupExitFailed, result.Error ?? string.Empty);
            return result;
        }

        settings.BackupExitNotice = string.Empty;
        settings.BackupExitError = string.Empty;
        settings.LastBackupUtc = DateTime.UtcNow;
        return result;
    }

    /// <summary>True when automatic backup on exit has the folder and remembered passphrase it needs.</summary>
    internal static bool CanBackUpOnExit(WorkspaceSettings settings, string? savedPassphrase) =>
        !string.IsNullOrWhiteSpace(settings.BackupFolder)
        && !string.IsNullOrWhiteSpace(savedPassphrase);

    /// <summary>
    /// Turns a stored exit-backup notice into the sentence shown on the next launch and in
    /// Settings. The caller supplies the localization function so this class stays testable.
    /// </summary>
    internal static string ExitNoticeMessage(
        WorkspaceSettings settings,
        Func<string, string, object?, string> localize)
    {
        var notice = settings.BackupExitNotice;
        if (string.IsNullOrEmpty(notice))
        {
            return string.Empty;
        }

        var reason = settings.BackupExitError;
        return notice switch
        {
            WorkspaceSettings.BackupExitNoFolder => localize(
                "mainwindow.backup-exit-no-folder",
                "The automatic backup on exit did not run: no backup folder is set.",
                null),
            WorkspaceSettings.BackupExitNoPassphrase => localize(
                "mainwindow.backup-exit-no-passphrase",
                "The automatic backup on exit did not run: the passphrase is not saved on this PC.",
                null),
            WorkspaceSettings.BackupExitNoKey => localize(
                "mainwindow.backup-exit-no-key",
                "The automatic backup on exit did not run: Gungun could not read its local database key.",
                null),
            WorkspaceSettings.BackupExitFailed when !string.IsNullOrWhiteSpace(reason) => localize(
                "mainwindow.backup-exit-failed",
                "The automatic backup on exit did not run: {reason}",
                new { reason }),
            _ => localize(
                "mainwindow.backup-exit-failed-generic",
                "The automatic backup on exit did not run.",
                null),
        };
    }

    /// <summary>
    /// Reads the stored exit-backup notice for the next launch and clears it, so the note is shown
    /// once. Returns an empty string when there is nothing to show.
    /// </summary>
    internal static string ConsumeExitNotice(
        WorkspaceSettings settings,
        Func<string, string, object?, string> localize)
    {
        var message = ExitNoticeMessage(settings, localize);
        if (string.IsNullOrEmpty(message))
        {
            return string.Empty;
        }

        settings.BackupExitNotice = string.Empty;
        settings.BackupExitError = string.Empty;
        return message;
    }

    private static void MarkExitProblem(WorkspaceSettings settings, string notice, string error = "")
    {
        settings.BackupExitNotice = notice;
        settings.BackupExitError = error;
    }
}
