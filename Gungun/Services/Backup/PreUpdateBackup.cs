using System;
using System.IO;
using Gungun.Services;

namespace Gungun.Services.Backup;

/// <summary>Outcome of writing or restoring the pre-update backup.</summary>
internal sealed record PreUpdateBackupResult(bool Success, int Files, string? Error)
{
    internal static PreUpdateBackupResult Ok(int files) => new(true, files, null);

    internal static PreUpdateBackupResult Fail(string error) => new(false, 0, error);

    internal static PreUpdateBackupResult Nothing => new(true, 0, null);
}

/// <summary>
/// A copy of the workspace files taken right before the updater hands over to the installer.
/// The first launch after that restores the copy before opening the database, then removes it:
/// an update that crashes or leaves a damaged file therefore falls back to the data the user
/// had when the update started.
/// </summary>
internal static class PreUpdateBackup
{
    internal const string FolderName = "pre-update-backup";
    internal const string ReadyFileName = "ready";
    internal const string DatabaseFileName = "gungun.db";
    internal const string KeyFileName = "db.key";
    internal const string SettingsFileName = "settings.json";

    private static readonly string[] Files = { DatabaseFileName, KeyFileName, SettingsFileName };

    internal static string Folder(string dataRoot) => Path.Combine(dataRoot, FolderName);

    /// <summary>True when a complete backup is waiting to be restored on the next launch.</summary>
    internal static bool HasPendingBackup(string dataRoot) =>
        File.Exists(Path.Combine(Folder(dataRoot), ReadyFileName));

    /// <summary>
    /// Copies the database, its key and the settings into the backup folder. The copy is staged
    /// in a sibling temporary folder and renamed into place only once every file is written, so
    /// an interrupted copy is never mistaken for a complete backup.
    /// </summary>
    internal static PreUpdateBackupResult Create(string dataRoot)
    {
        var folder = Folder(dataRoot);
        var staging = folder + ".tmp";

        try
        {
            TryDeleteDirectory(staging);
            TryDeleteDirectory(folder);
            Directory.CreateDirectory(staging);

            var copied = 0;
            foreach (var name in Files)
            {
                var source = Path.Combine(dataRoot, name);
                if (File.Exists(source))
                {
                    File.Copy(source, Path.Combine(staging, name), overwrite: true);
                    copied++;
                }
            }

            if (copied == 0)
            {
                TryDeleteDirectory(staging);
                return PreUpdateBackupResult.Fail("No Gungun data files were found to back up.");
            }

            File.WriteAllText(Path.Combine(staging, ReadyFileName), DateTime.UtcNow.ToString("O"));
            Directory.Move(staging, folder);
            AppLogger.Log($"Pre-update backup written ({copied} file(s)).");
            return PreUpdateBackupResult.Ok(copied);
        }
        catch (Exception ex)
        {
            TryDeleteDirectory(staging);
            AppLogger.Log("The pre-update backup could not be written", ex);
            return PreUpdateBackupResult.Fail(ex.Message);
        }
    }

    /// <summary>
    /// Restores a complete backup over the live files, then removes the backup. Safe to call on
    /// every launch: with no backup it does nothing. An incomplete backup left by a crash during
    /// <see cref="Create"/> is removed without touching the live files.
    /// </summary>
    internal static PreUpdateBackupResult RecoverIfNeeded(string dataRoot)
    {
        var folder = Folder(dataRoot);
        var staging = folder + ".tmp";

        try
        {
            TryDeleteDirectory(staging);

            if (!Directory.Exists(folder))
            {
                return PreUpdateBackupResult.Nothing;
            }

            if (!File.Exists(Path.Combine(folder, ReadyFileName)))
            {
                // The backup was never finished, so the update never started. Remove the leftovers.
                TryDeleteDirectory(folder);
                return PreUpdateBackupResult.Nothing;
            }

            var restored = 0;
            foreach (var name in Files)
            {
                var saved = Path.Combine(folder, name);
                if (!File.Exists(saved))
                {
                    continue;
                }

                var target = Path.Combine(dataRoot, name);
                if (name == DatabaseFileName)
                {
                    // The old write-ahead log must not replay into the restored database.
                    TryDelete(target + "-wal");
                    TryDelete(target + "-shm");
                    TryDelete(target + "-journal");
                }

                var temporary = target + ".restore.tmp";
                File.Copy(saved, temporary, overwrite: true);
                File.Move(temporary, target, overwrite: true);
                restored++;
            }

            if (restored == 0)
            {
                AppLogger.Log("The pre-update backup is empty and was kept for inspection.");
                return PreUpdateBackupResult.Fail("The pre-update backup contains no files to restore.");
            }

            TryDeleteDirectory(folder);
            AppLogger.Log($"Pre-update backup restored ({restored} file(s)).");
            return PreUpdateBackupResult.Ok(restored);
        }
        catch (Exception ex)
        {
            AppLogger.Log("The pre-update backup could not be restored", ex);
            return PreUpdateBackupResult.Fail(ex.Message);
        }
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
        catch (Exception ex)
        {
            AppLogger.Log($"Could not delete {path}", ex);
        }
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch (Exception ex)
        {
            AppLogger.Log($"Could not delete {path}", ex);
        }
    }
}
