using Microsoft.Data.Sqlite;
using Gungun.Data;
using Gungun.Services.Backup;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// The encrypted backup is a SQLCipher database re-encrypted with a key derived from the user's
/// passphrase, wrapped in a small header. These tests use the real SQLCipher provider and the same
/// source file the app compiles.
/// </summary>
public sealed class CloudBackupTests : IDisposable
{
    private const string Passphrase = "correct-horse-battery";

    private readonly string _folder;
    private readonly string _databasePath;
    private readonly string _keyPath;
    private readonly string _backupFolder;

    public CloudBackupTests()
    {
        _folder = Path.Combine(Path.GetTempPath(), "gungun-backup-tests-" + Guid.NewGuid().ToString("n"));
        Directory.CreateDirectory(_folder);
        _databasePath = Path.Combine(_folder, "gungun.db");
        _keyPath = Path.Combine(_folder, "db.key");
        _backupFolder = Path.Combine(_folder, "sync");
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (IOException)
        {
            // A pooled handle can outlive the test briefly; the temp folder is disposable.
        }
    }

    [Fact]
    public void Backup_ThenRestore_OnAnotherDeviceKey_KeepsEveryRow()
    {
        var key = CreateEncryptedWorkspace(_databasePath, _keyPath, ("a", "First"), ("b", "Second"));

        var backup = CloudBackup.BackUp(_databasePath, key, _backupFolder, Passphrase);

        Assert.True(backup.Success, backup.Error);
        Assert.True(File.Exists(backup.Path));
        Assert.DoesNotContain("SQLite format 3", System.Text.Encoding.ASCII.GetString(File.ReadAllBytes(backup.Path!)));

        // A new device has its own DPAPI key and its own empty database.
        var newDatabase = Path.Combine(_folder, "device2", "gungun.db");
        var newKeyPath = Path.Combine(_folder, "device2", "db.key");
        Directory.CreateDirectory(Path.GetDirectoryName(newDatabase)!);
        var fresh = DatabaseEncryption.Prepare(newDatabase, newKeyPath);
        Assert.Null(fresh.Error);
        Assert.NotNull(fresh.Key);
        Assert.NotEqual(key, fresh.Key);

        var restore = CloudBackup.Restore(backup.Path!, Passphrase, newDatabase, fresh.Key!);

        Assert.True(restore.Success, restore.Error);
        Assert.Equal(2, CountRows(newDatabase, fresh.Key!));
        Assert.Equal("Second", ReadTitle(newDatabase, fresh.Key!, "b"));
    }

    [Fact]
    public void Backup_IsEncryptedWithThePassphrase_NotTheLocalKey()
    {
        var key = CreateEncryptedWorkspace(_databasePath, _keyPath, ("a", "First"));
        var backup = CloudBackup.BackUp(_databasePath, key, _backupFolder, Passphrase);
        Assert.True(backup.Success, backup.Error);

        // The local key must not open the backup copy: only the passphrase does.
        var payload = File.ReadAllBytes(backup.Path!);
        var wrapped = Path.Combine(_folder, "wrapped.db");
        File.WriteAllBytes(wrapped, payload[32..]);
        Assert.False(DatabaseEncryption.CanOpen(wrapped, key));
    }

    [Fact]
    public void Restore_WithTheWrongPassphrase_Fails_AndLeavesTheLocalDataAlone()
    {
        var key = CreateEncryptedWorkspace(_databasePath, _keyPath, ("a", "First"));
        var backup = CloudBackup.BackUp(_databasePath, key, _backupFolder, Passphrase);
        Assert.True(backup.Success, backup.Error);

        var restore = CloudBackup.Restore(backup.Path!, "not-the-passphrase", _databasePath, key);

        Assert.False(restore.Success);
        Assert.NotNull(restore.Error);
        Assert.Equal(1, CountRows(_databasePath, key));
    }

    [Fact]
    public void Restore_RejectsAFileThatIsNotAGungunBackup()
    {
        var key = CreateEncryptedWorkspace(_databasePath, _keyPath, ("a", "First"));
        var foreign = Path.Combine(_folder, "not-a-backup.gcbackup");
        File.WriteAllText(foreign, "hello");

        var restore = CloudBackup.Restore(foreign, Passphrase, _databasePath, key);

        Assert.False(restore.Success);
        Assert.Equal(1, CountRows(_databasePath, key));
    }

    [Fact]
    public void Restore_AcceptsAnOlderV1Snapshot()
    {
        var key = CreateEncryptedWorkspace(_databasePath, _keyPath, ("a", "First"));
        var backup = CloudBackup.BackUp(_databasePath, key, _backupFolder, Passphrase);
        Assert.True(backup.Success, backup.Error);

        var payload = File.ReadAllBytes(backup.Path!);
        var v1 = new byte[payload.Length - 8];
        Array.Copy(payload, 0, v1, 0, 28);
        Array.Copy(payload, 36, v1, 28, payload.Length - 36);
        "GUNGBK1\n"u8.ToArray().CopyTo(v1, 0);
        var v1Path = Path.Combine(_folder, "old-v1.gcbackup");
        File.WriteAllBytes(v1Path, v1);

        var newDatabase = Path.Combine(_folder, "v1-device", "gungun.db");
        var newKeyPath = Path.Combine(_folder, "v1-device", "db.key");
        Directory.CreateDirectory(Path.GetDirectoryName(newDatabase)!);
        var fresh = DatabaseEncryption.Prepare(newDatabase, newKeyPath);
        Assert.Null(fresh.Error);
        Assert.NotNull(fresh.Key);

        var restore = CloudBackup.Restore(v1Path, Passphrase, newDatabase, fresh.Key!);

        Assert.True(restore.Success, restore.Error);
        Assert.Equal(1, CountRows(newDatabase, fresh.Key!));
    }

    [Fact]
    public void Backup_RefusesAShortPassphraseOrAMissingFolder()
    {
        var key = CreateEncryptedWorkspace(_databasePath, _keyPath, ("a", "First"));

        Assert.False(CloudBackup.BackUp(_databasePath, key, _backupFolder, "short").Success);
        Assert.False(CloudBackup.BackUp(_databasePath, key, string.Empty, Passphrase).Success);
        Assert.False(File.Exists(Path.Combine(_backupFolder, CloudBackup.ExitBackupFileName)));
    }

    private static byte[] CreateEncryptedWorkspace(
        string databasePath,
        string keyPath,
        params (string Id, string Title)[] rows)
    {
        using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            Pooling = false,
        }.ToString()))
        {
            connection.Open();
            using var create = connection.CreateCommand();
            create.CommandText = "CREATE TABLE Tasks (Id TEXT PRIMARY KEY, Title TEXT NOT NULL);";
            create.ExecuteNonQuery();

            foreach (var (id, title) in rows)
            {
                using var insert = connection.CreateCommand();
                insert.CommandText = "INSERT INTO Tasks (Id, Title) VALUES ($id, $title);";
                insert.Parameters.AddWithValue("$id", id);
                insert.Parameters.AddWithValue("$title", title);
                insert.ExecuteNonQuery();
            }
        }

        var preparation = DatabaseEncryption.Prepare(databasePath, keyPath);
        Assert.Null(preparation.Error);
        Assert.NotNull(preparation.Key);
        return preparation.Key!;
    }

    private static int CountRows(string path, byte[] key)
    {
        using var connection = new SqliteConnection(
            DatabaseEncryption.ConnectionString(path, key, SqliteOpenMode.ReadOnly, pooling: false));
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM Tasks;";
        return Convert.ToInt32(command.ExecuteScalar());
    }

    private static string? ReadTitle(string path, byte[] key, string id)
    {
        using var connection = new SqliteConnection(
            DatabaseEncryption.ConnectionString(path, key, SqliteOpenMode.ReadOnly, pooling: false));
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT Title FROM Tasks WHERE Id = $id;";
        command.Parameters.AddWithValue("$id", id);
        return command.ExecuteScalar() as string;
    }
}
