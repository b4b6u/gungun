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
    /// updates <see cref="WorkspaceSettings.LastBackupUtc"/>; a failed one leaves it alone.
    /// </summary>
    internal static BackupResult? SyncOnStart(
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
        if (result.Success)
        {
            settings.LastBackupUtc = DateTime.UtcNow;
        }

        return result;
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

    private static void MarkExitProblem(WorkspaceSettings settings, string notice, string error = "")
    {
        settings.BackupExitNotice = notice;
        settings.BackupExitError = error;
    }
}
