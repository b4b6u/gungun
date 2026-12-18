using System;
using System.IO;
using Gungun.Services.Backup;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// The pre-update backup: what is copied, what a restore puts back, and that a half-written
/// backup is never treated as complete. Every test uses its own temporary data folder.
/// </summary>
public sealed class PreUpdateBackupTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(), "gungun-preupdate-tests-" + Guid.NewGuid().ToString("n"));

    public PreUpdateBackupTests()
    {
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, recursive: true);
            }
        }
        catch (Exception)
        {
            // A leftover temp folder is not worth failing a test over.
        }
    }

    [Fact]
    public void CreateCopiesTheDatabaseKeyAndSettings()
    {
        Write("gungun.db", "old database");
        Write("db.key", "old key");
        Write("settings.json", "{\"a\":1}");

        var result = PreUpdateBackup.Create(_root);

        Assert.True(result.Success);
        Assert.Equal(3, result.Files);
        Assert.True(PreUpdateBackup.HasPendingBackup(_root));
        Assert.Equal("old database", File.ReadAllText(Path.Combine(PreUpdateBackup.Folder(_root), "gungun.db")));
        Assert.Equal("old key", File.ReadAllText(Path.Combine(PreUpdateBackup.Folder(_root), "db.key")));
        Assert.Equal("{\"a\":1}", File.ReadAllText(Path.Combine(PreUpdateBackup.Folder(_root), "settings.json")));
    }

    [Fact]
    public void RecoverPutsTheBackupBackAndRemovesIt()
    {
        Write("gungun.db", "old database");
        Write("db.key", "old key");
        Write("settings.json", "{\"a\":1}");
        Assert.True(PreUpdateBackup.Create(_root).Success);

        // Simulate a failed update that damaged the live files.
        Write("gungun.db", "damaged");
        Write("db.key", "wrong key");
        Write("settings.json", "{}");

        var result = PreUpdateBackup.RecoverIfNeeded(_root);

        Assert.True(result.Success);
        Assert.Equal(3, result.Files);
        Assert.Equal("old database", File.ReadAllText(Path.Combine(_root, "gungun.db")));
        Assert.Equal("old key", File.ReadAllText(Path.Combine(_root, "db.key")));
        Assert.Equal("{\"a\":1}", File.ReadAllText(Path.Combine(_root, "settings.json")));
        Assert.False(PreUpdateBackup.HasPendingBackup(_root));
        Assert.False(Directory.Exists(PreUpdateBackup.Folder(_root)));
    }

    [Fact]
    public void RecoverRemovesTheOldWriteAheadLogBeforeRestoringTheDatabase()
    {
        Write("gungun.db", "old database");
        Assert.True(PreUpdateBackup.Create(_root).Success);
        Write("gungun.db-wal", "stale wal");
        Write("gungun.db-shm", "stale shm");

        Assert.True(PreUpdateBackup.RecoverIfNeeded(_root).Success);

        Assert.Equal("old database", File.ReadAllText(Path.Combine(_root, "gungun.db")));
        Assert.False(File.Exists(Path.Combine(_root, "gungun.db-wal")));
        Assert.False(File.Exists(Path.Combine(_root, "gungun.db-shm")));
    }

    [Fact]
    public void NoBackupMeansNothingHappens()
    {
        Write("gungun.db", "live database");

        var result = PreUpdateBackup.RecoverIfNeeded(_root);

        Assert.True(result.Success);
        Assert.Equal(0, result.Files);
        Assert.Equal("live database", File.ReadAllText(Path.Combine(_root, "gungun.db")));
    }

    [Fact]
    public void AnIncompleteBackupIsRemovedWithoutTouchingTheLiveFiles()
    {
        Write("gungun.db", "live database");
        var folder = PreUpdateBackup.Folder(_root);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "gungun.db"), "half a backup");

        var result = PreUpdateBackup.RecoverIfNeeded(_root);

        Assert.True(result.Success);
        Assert.Equal(0, result.Files);
        Assert.False(Directory.Exists(folder));
        Assert.Equal("live database", File.ReadAllText(Path.Combine(_root, "gungun.db")));
    }

    [Fact]
    public void CreateWithNoDataFilesFailsAndLeavesNoBackup()
    {
        var result = PreUpdateBackup.Create(_root);

        Assert.False(result.Success);
        Assert.False(PreUpdateBackup.HasPendingBackup(_root));
        Assert.False(Directory.Exists(PreUpdateBackup.Folder(_root)));
    }

    private void Write(string name, string text) =>
        File.WriteAllText(Path.Combine(_root, name), text);
}
