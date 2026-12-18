using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Gungun.Data;
using Microsoft.Data.Sqlite;

namespace Gungun.Services.Backup;

/// <summary>
/// Outcome of a backup, restore or sync: the destination or source file, the reason it failed,
/// or the number of conflicts that need a choice before the shared copy can be written.
/// </summary>
internal sealed record BackupResult(bool Success, string? Path, string? Error, int Conflicts = 0)
{
    internal static BackupResult Ok(string path) => new(true, path, null);

    internal static BackupResult Fail(string error) => new(false, null, error);

    internal static BackupResult ConflictsFound(int conflicts) => new(false, null, null, conflicts);

    internal bool HasConflicts => Conflicts > 0;
}

/// <summary>
/// Encrypted, passphrase-protected snapshots of the local database for a folder the user picks.
///
/// Gungun never uploads anything itself: the snapshot is written into the chosen folder and the
/// user's own folder-sync client (OneDrive, Google Drive for desktop, Dropbox, ...) moves it. The
/// machine-bound DPAPI key is never part of the backup: the copy is re-encrypted with a key derived
/// from the passphrase with PBKDF2, so it opens on another device once the passphrase is typed.
///
/// File layout: 8-byte magic <c>GUNGBK1\n</c>, 4-byte little-endian PBKDF2 iteration count,
/// 16-byte salt, then a SQLCipher database encrypted with the derived key.
/// </summary>
internal static partial class CloudBackup
{
    internal const string FileName = "gungun-backup.gcbackup";

    internal const string DatabaseFileName = "gungun.db";

    internal const int MinPassphraseLength = 8;

    private const int SaltBytes = 16;
    private const int KeyBytes = 32;
    private const int Iterations = 210_000;
    private const int MinIterations = 10_000;
    private const int MaxIterations = 5_000_000;

    private static readonly byte[] Magic = "GUNGBK1\n"u8.ToArray();

    private const int HeaderBytes = 8 + 4 + SaltBytes;

    /// <summary>Folders the user's installed sync clients already own, for one-click selection.</summary>
    internal static IReadOnlyList<(string Provider, string Folder)> SuggestedFolders()
    {
        var found = new List<(string Provider, string Folder)>();

        try
        {
            var oneDrive = Environment.GetEnvironmentVariable("OneDrive");
            if (!string.IsNullOrWhiteSpace(oneDrive) && Directory.Exists(oneDrive))
            {
                found.Add(("OneDrive", oneDrive));
            }
        }
        catch (Exception ex)
        {
            AppLogger.Log("Could not detect the OneDrive folder", ex);
        }

        try
        {
            var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var classic = System.IO.Path.Combine(profile, "Google Drive");
            if (Directory.Exists(classic))
            {
                found.Add(("Google Drive", classic));
            }

            foreach (var drive in DriveInfo.GetDrives())
            {
                try
                {
                    if (drive.IsReady
                        && drive.VolumeLabel.Contains("Google Drive", StringComparison.OrdinalIgnoreCase)
                        && !found.Any(entry => string.Equals(entry.Folder, drive.RootDirectory.FullName, StringComparison.OrdinalIgnoreCase)))
                    {
                        found.Add(("Google Drive", drive.RootDirectory.FullName));
                    }
                }
                catch (Exception)
                {
                    // A drive that vanished mid-scan is not a reason to skip the rest.
                }
            }
        }
        catch (Exception ex)
        {
            AppLogger.Log("Could not detect the Google Drive folder", ex);
        }

        return found;
    }

    /// <summary>
    /// Writes an encrypted snapshot of <paramref name="databasePath"/> into
    /// <paramref name="folder"/>, encrypted with a key derived from <paramref name="passphrase"/>.
    /// </summary>
    internal static BackupResult BackUp(string databasePath, byte[] localKey, string folder, string passphrase)
    {
        if (string.IsNullOrWhiteSpace(folder))
        {
            return BackupResult.Fail("No backup folder was chosen.");
        }

        if (string.IsNullOrWhiteSpace(passphrase) || passphrase.Length < MinPassphraseLength)
        {
            return BackupResult.Fail($"The passphrase must have at least {MinPassphraseLength} characters.");
        }

        if (!File.Exists(databasePath))
        {
            return BackupResult.Fail("The database file does not exist yet.");
        }

        return WriteSnapshot(databasePath, localKey, folder, passphrase);
    }

    /// <summary>
    /// Exports the local database under a fresh passphrase key, wraps it in the backup header,
    /// and moves it into place atomically. Shared by backup and shared-folder sync.
    /// </summary>
    private static BackupResult WriteSnapshot(string databasePath, byte[] localKey, string folder, string passphrase)
    {
        var staged = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"gungun-backup-{Guid.NewGuid():n}.db");

        try
        {
            var salt = RandomNumberGenerator.GetBytes(SaltBytes);
            var derived = DeriveKey(passphrase, salt, Iterations);
            var derivedPassphrase = DatabaseEncryption.Passphrase(derived);

            Export(databasePath, localKey, staged, derivedPassphrase);

            if (!OpensAsWorkspace(staged, derivedPassphrase))
            {
                return BackupResult.Fail("The encrypted copy did not pass verification.");
            }

            var databaseBytes = File.ReadAllBytes(staged);
            var payload = new byte[HeaderBytes + databaseBytes.Length];
            Magic.CopyTo(payload, 0);
            BinaryPrimitives.WriteInt32LittleEndian(payload.AsSpan(Magic.Length, 4), Iterations);
            salt.CopyTo(payload.AsSpan(Magic.Length + 4, SaltBytes));
            databaseBytes.CopyTo(payload, HeaderBytes);

            Directory.CreateDirectory(folder);
            var target = System.IO.Path.Combine(folder, FileName);
            AtomicFile.WriteAllBytes(target, payload);
            AppLogger.Log("Encrypted backup written.");
            return BackupResult.Ok(target);
        }
        catch (Exception ex)
        {
            AppLogger.Log("Encrypted backup failed", ex);
            return BackupResult.Fail(ex.Message);
        }
        finally
        {
            DeleteSidecars(staged);
        }
    }

    /// <summary>
    /// Restores <paramref name="backupPath"/> after decrypting it with <paramref name="passphrase"/>,
    /// re-encrypts it with the local machine key, and swaps it in place of
    /// <paramref name="databasePath"/>. The previous database is kept beside it as
    /// <c>.before-restore</c> until the next successful start.
    /// </summary>
    internal static BackupResult Restore(
        string backupPath,
        string passphrase,
        string databasePath,
        byte[] localKey)
    {
        if (string.IsNullOrWhiteSpace(backupPath) || !File.Exists(backupPath))
        {
            return BackupResult.Fail("The backup file was not found.");
        }

        if (string.IsNullOrWhiteSpace(passphrase))
        {
            return BackupResult.Fail("Type the passphrase for this backup.");
        }

        var restored = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"gungun-restore-{Guid.NewGuid():n}.db");
        var local = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"gungun-restore-{Guid.NewGuid():n}.local.db");

        try
        {
            var payload = File.ReadAllBytes(backupPath);
            if (payload.Length <= HeaderBytes || !payload.AsSpan(0, Magic.Length).SequenceEqual(Magic))
            {
                return BackupResult.Fail("That file is not a Gungun encrypted backup.");
            }

            var iterations = BinaryPrimitives.ReadInt32LittleEndian(payload.AsSpan(Magic.Length, 4));
            if (iterations < MinIterations || iterations > MaxIterations)
            {
                return BackupResult.Fail("The backup header is not valid.");
            }

            var salt = payload.AsSpan(Magic.Length + 4, SaltBytes).ToArray();
            var derived = DeriveKey(passphrase, salt, iterations);
            var derivedPassphrase = DatabaseEncryption.Passphrase(derived);

            File.WriteAllBytes(restored, payload.AsSpan(HeaderBytes).ToArray());

            if (!OpensAsWorkspace(restored, derivedPassphrase))
            {
                return BackupResult.Fail("The passphrase is wrong, or the backup file is damaged.");
            }

            ExportWithPassword(restored, derivedPassphrase, local, DatabaseEncryption.Passphrase(localKey));

            if (!DatabaseEncryption.CanOpen(local, localKey))
            {
                return BackupResult.Fail("The restored copy could not be re-encrypted for this PC.");
            }

            Swap(databasePath, local);
            AppLogger.Log("Encrypted backup restored.");
            return BackupResult.Ok(backupPath);
        }
        catch (Exception ex)
        {
            AppLogger.Log("Backup restore failed", ex);
            return BackupResult.Fail(ex.Message);
        }
        finally
        {
            DeleteSidecars(restored);
            DeleteSidecars(local);
        }
    }

    private static byte[] DeriveKey(string passphrase, byte[] salt, int iterations) =>
        Rfc2898DeriveBytes.Pbkdf2(
            Encoding.UTF8.GetBytes(passphrase),
            salt,
            iterations,
            HashAlgorithmName.SHA256,
            KeyBytes);

    /// <summary>Copies the source database into a new SQLCipher file with another passphrase.</summary>
    private static void Export(string sourcePath, byte[] sourceKey, string targetPath, string targetPassphrase)
    {
        // ReadWriteCreate is required: ATTACH inherits the connection's open flags, so a ReadWrite
        // source cannot create the target file and fails with SQLITE_CANTOPEN (14).
        var connectionString = DatabaseEncryption.ConnectionString(
            sourcePath, sourceKey, SqliteOpenMode.ReadWriteCreate, pooling: false);
        ExportCore(connectionString, targetPath, targetPassphrase);
    }

    /// <summary>The same copy when the source key is already a SQLCipher passphrase string.</summary>
    private static void ExportWithPassword(
        string sourcePath,
        string sourcePassphrase,
        string targetPath,
        string targetPassphrase)
    {
        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = sourcePath,
            Password = sourcePassphrase,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false,
            DefaultTimeout = 5,
        }.ToString();
        ExportCore(connectionString, targetPath, targetPassphrase);
    }

    private static void ExportCore(string connectionString, string targetPath, string targetPassphrase)
    {
        using var source = new SqliteConnection(connectionString);
        source.Open();

        // Fold the WAL into the main file so the export reads one consistent snapshot.
        using (var checkpoint = source.CreateCommand())
        {
            checkpoint.CommandText = "PRAGMA wal_checkpoint(TRUNCATE);";
            try
            {
                checkpoint.ExecuteNonQuery();
            }
            catch (SqliteException ex)
            {
                AppLogger.Log("Backup WAL checkpoint failed; continuing", ex);
            }
        }

        using var export = source.CreateCommand();
        export.CommandText =
            $"ATTACH DATABASE '{Escape(targetPath)}' AS backup KEY '{Escape(targetPassphrase)}';" +
            "BEGIN;" +
            "SELECT sqlcipher_export('backup');" +
            "COMMIT;" +
            "DETACH DATABASE backup;";
        export.ExecuteNonQuery();
    }

    /// <summary>True when the file opens with the passphrase and looks like a Gungun workspace.</summary>
    private static bool OpensAsWorkspace(string path, string passphrase)
    {
        try
        {
            using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = path,
                Password = passphrase,
                Mode = SqliteOpenMode.ReadWrite,
                Pooling = false,
                DefaultTimeout = 5,
            }.ToString());
            connection.Open();

            using var check = connection.CreateCommand();
            check.CommandText = "PRAGMA quick_check;";
            if (check.ExecuteScalar() is not string result
                || !result.Equals("ok", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            using var tables = connection.CreateCommand();
            tables.CommandText =
                "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name IN ('Tasks', 'Notes');";
            return Convert.ToInt32(tables.ExecuteScalar()) > 0;
        }
        catch (SqliteException ex)
        {
            AppLogger.Log("Encrypted backup verification failed", ex);
            return false;
        }
    }

    private static void Swap(string databasePath, string replacementPath)
    {
        // Pooled connections keep the old file open; drop them so the replace can succeed.
        SqliteConnection.ClearAllPools();

        var previous = databasePath + ".before-restore";
        DeleteSidecars(databasePath);

        if (File.Exists(databasePath))
        {
            File.Move(databasePath, previous, overwrite: true);
        }

        try
        {
            File.Move(replacementPath, databasePath, overwrite: true);
        }
        catch
        {
            if (File.Exists(previous) && !File.Exists(databasePath))
            {
                File.Move(previous, databasePath, overwrite: true);
            }

            throw;
        }
    }

    private static string Escape(string value) => value.Replace("'", "''");

    private static void DeleteSidecars(string path)
    {
        TryDelete(path);
        TryDelete(path + "-wal");
        TryDelete(path + "-shm");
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
            AppLogger.Log($"Could not delete {System.IO.Path.GetFileName(path)}", ex);
        }
    }
}
