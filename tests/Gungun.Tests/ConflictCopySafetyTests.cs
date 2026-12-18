using Microsoft.Data.Sqlite;
using Gungun.Data;
using Gungun.Services.Backup;
using Xunit;

namespace Gungun.Tests;

public sealed class ConflictCopySafetyTests : IDisposable
{
    private const string Passphrase = "correct-horse-battery";

    private readonly string _root;
    private readonly string _sharedFolder;

    public ConflictCopySafetyTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "gungun-conflict-safety-" + Guid.NewGuid().ToString("n"));
        _sharedFolder = Path.Combine(_root, "shared");
        Directory.CreateDirectory(_root);
        Directory.CreateDirectory(_sharedFolder);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public void Sync_DoesNotDeleteUnrelatedUserBackup()
    {
        var a = CreateDevice("a");
        InsertTask(a.Path, a.Key, "a1", "From A");
        Assert.True(CloudBackup.Sync(a.Path, a.Key, _sharedFolder, Passphrase).Success);

        var unrelated = Path.Combine(_sharedFolder, "gungun-backup-old.gcbackup");
        File.WriteAllText(unrelated, "user data");

        Assert.True(CloudBackup.Sync(a.Path, a.Key, _sharedFolder, Passphrase).Success);
        Assert.True(File.Exists(unrelated));
    }

    private sealed record Device(string Path, byte[] Key);

    private Device CreateDevice(string name)
    {
        var directory = Path.Combine(_root, "device-" + name);
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "gungun.db");
        var keyPath = Path.Combine(directory, "db.key");

        using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString()))
        {
            connection.Open();
            using var create = connection.CreateCommand();
            create.CommandText = "CREATE TABLE Tasks (Id TEXT NOT NULL PRIMARY KEY, Title TEXT NOT NULL, IsCompleted INTEGER NOT NULL, CreatedAt TEXT NOT NULL, Priority INTEGER NOT NULL DEFAULT 0);"
                + SyncLog.CreateTableSql + ";"
                + SyncLog.CreatePreferencesTableSql + ";";
            create.ExecuteNonQuery();
        }

        var preparation = DatabaseEncryption.Prepare(path, keyPath);
        Assert.Null(preparation.Error);
        Assert.NotNull(preparation.Key);
        return new Device(path, preparation.Key!);
    }

    private static void InsertTask(string path, byte[] key, string id, string title)
    {
        using var connection = new SqliteConnection(DatabaseEncryption.ConnectionString(path, key, SqliteOpenMode.ReadWrite, pooling: false));
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = $"INSERT INTO Tasks (Id, Title, IsCompleted, CreatedAt, Priority) VALUES ('{id}', '{title}', 0, '2026-01-01 10:00:00', 0);"
            + $"INSERT INTO SyncLog (Entity, EntityId, UpdatedAt, Deleted) VALUES ('task', '{id}', 1000, 0);";
        command.ExecuteNonQuery();
    }
}
