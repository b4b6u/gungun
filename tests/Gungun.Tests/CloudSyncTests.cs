using Microsoft.Data.Sqlite;
using Gungun.Data;
using Gungun.Services.Backup;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// Shared-folder sync merges the encrypted snapshot into the local workspace and writes the
/// merged copy back. Rows touched later win, deletes leave tombstones, and a wrong passphrase
/// leaves local data alone.
/// </summary>
public sealed class CloudSyncTests : IDisposable
{
    private const string Passphrase = "correct-horse-battery";

    private const string NewPassphrase = "new-correct-horse-battery";

    private readonly string _root;
    private readonly string _sharedFolder;

    public CloudSyncTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "gungun-sync-tests-" + Guid.NewGuid().ToString("n"));
        _sharedFolder = Path.Combine(_root, "shared");
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A pooled handle can outlive the test briefly; the temp folder is disposable.
        }
    }

    [Fact]
    public void Sync_FirstDevice_ThenSecondDevice_MergesBothSides()
    {
        var a = CreateDevice("a");
        InsertTask(a.Path, a.Key, "a1", "From A", 1_000);
        var push = CloudBackup.Sync(a.Path, a.Key, _sharedFolder, Passphrase);
        Assert.True(push.Success, push.Error);

        var b = CreateDevice("b");
        InsertTask(b.Path, b.Key, "b1", "From B", 2_000);
        var pullPush = CloudBackup.Sync(b.Path, b.Key, _sharedFolder, Passphrase);
        Assert.True(pullPush.Success, pullPush.Error);

        Assert.Equal("From A", ReadTitle(b.Path, b.Key, "a1"));
        Assert.Equal("From B", ReadTitle(b.Path, b.Key, "b1"));

        var second = CloudBackup.Sync(a.Path, a.Key, _sharedFolder, Passphrase);
        Assert.True(second.Success, second.Error);
        Assert.Equal("From A", ReadTitle(a.Path, a.Key, "a1"));
        Assert.Equal("From B", ReadTitle(a.Path, a.Key, "b1"));
    }

    [Fact]
    public void Sync_BothSidesChanged_RecordsAConflictAndKeepsTheLocalCopy()
    {
        var a = CreateDevice("a");
        InsertTask(a.Path, a.Key, "t1", "Old", 1_000);
        Assert.True(CloudBackup.Sync(a.Path, a.Key, _sharedFolder, Passphrase).Success);

        var b = CreateDevice("b");
        Assert.True(CloudBackup.Sync(b.Path, b.Key, _sharedFolder, Passphrase).Success);
        Assert.Equal("Old", ReadTitle(b.Path, b.Key, "t1"));

        // The same row is edited on both devices. B's clock is behind, but the older timestamp
        // must not decide the winner: the row waits for the user's choice.
        UpdateTask(a.Path, a.Key, "t1", "From A, newer", 4_000);
        Assert.True(CloudBackup.Sync(a.Path, a.Key, _sharedFolder, Passphrase).Success);
        UpdateTask(b.Path, b.Key, "t1", "From B, older", 3_000);

        var conflicted = CloudBackup.Sync(b.Path, b.Key, _sharedFolder, Passphrase);
        Assert.False(conflicted.Success);
        Assert.True(conflicted.HasConflicts);
        Assert.Equal(1, conflicted.Conflicts);
        Assert.Equal("From B, older", ReadTitle(b.Path, b.Key, "t1"));

        var conflicts = CloudBackup.GetConflicts(b.Path, b.Key);
        Assert.Single(conflicts);
        Assert.Equal(SyncLog.Task, conflicts[0].Entity);
        Assert.Equal("Title: From B, older", conflicts[0].LocalSummary);
        Assert.Equal("Title: From A, newer", conflicts[0].RemoteSummary);

        // The shared snapshot still holds A's copy until the conflict is resolved.
        var c = CreateDevice("c");
        Assert.True(CloudBackup.Sync(c.Path, c.Key, _sharedFolder, Passphrase).Success);
        Assert.Equal("From A, newer", ReadTitle(c.Path, c.Key, "t1"));

        Assert.True(CloudBackup.ResolveConflict(b.Path, b.Key, conflicts[0].Id, keepLocal: true));
        Assert.Empty(CloudBackup.GetConflicts(b.Path, b.Key));
        Assert.True(CloudBackup.Sync(b.Path, b.Key, _sharedFolder, Passphrase).Success);
        Assert.Equal("From B, older", ReadTitle(b.Path, b.Key, "t1"));

        Assert.True(CloudBackup.Sync(a.Path, a.Key, _sharedFolder, Passphrase).Success);
        Assert.Equal("From B, older", ReadTitle(a.Path, a.Key, "t1"));
    }

    [Fact]
    public void Sync_ConflictCanUseTheOtherDeviceCopy()
    {
        var a = CreateDevice("a");
        InsertTask(a.Path, a.Key, "t1", "Old", 1_000);
        Assert.True(CloudBackup.Sync(a.Path, a.Key, _sharedFolder, Passphrase).Success);

        var b = CreateDevice("b");
        Assert.True(CloudBackup.Sync(b.Path, b.Key, _sharedFolder, Passphrase).Success);

        UpdateTask(a.Path, a.Key, "t1", "From A", 4_000);
        Assert.True(CloudBackup.Sync(a.Path, a.Key, _sharedFolder, Passphrase).Success);
        UpdateTask(b.Path, b.Key, "t1", "From B", 3_000);
        var conflicted = CloudBackup.Sync(b.Path, b.Key, _sharedFolder, Passphrase);
        Assert.True(conflicted.HasConflicts);

        var conflict = Assert.Single(CloudBackup.GetConflicts(b.Path, b.Key));
        Assert.True(CloudBackup.ResolveConflict(b.Path, b.Key, conflict.Id, keepLocal: false));
        Assert.Equal("From A", ReadTitle(b.Path, b.Key, "t1"));
        Assert.True(CloudBackup.Sync(b.Path, b.Key, _sharedFolder, Passphrase).Success);
        Assert.Equal("From A", ReadTitle(b.Path, b.Key, "t1"));
    }

    [Fact]
    public void Sync_PropagatesADelete_AndDoesNotResurrectOlderCopies()
    {
        var a = CreateDevice("a");
        InsertTask(a.Path, a.Key, "t1", "Keep me", 1_000);
        Assert.True(CloudBackup.Sync(a.Path, a.Key, _sharedFolder, Passphrase).Success);

        var b = CreateDevice("b");
        Assert.True(CloudBackup.Sync(b.Path, b.Key, _sharedFolder, Passphrase).Success);
        Assert.Equal("Keep me", ReadTitle(b.Path, b.Key, "t1"));

        // A deletes the task; the tombstone is newer than B's copy.
        DeleteTask(a.Path, a.Key, "t1", 5_000);
        Assert.True(CloudBackup.Sync(a.Path, a.Key, _sharedFolder, Passphrase).Success);

        Assert.True(CloudBackup.Sync(b.Path, b.Key, _sharedFolder, Passphrase).Success);
        Assert.Null(ReadTitle(b.Path, b.Key, "t1"));
        Assert.Equal(0, CountTasks(b.Path, b.Key));
    }

    [Fact]
    public void Sync_RowChangedAfterALocalDelete_IsAConflictAndCanComeBack()
    {
        var a = CreateDevice("a");
        InsertTask(a.Path, a.Key, "t1", "Alive", 6_000);
        Assert.True(CloudBackup.Sync(a.Path, a.Key, _sharedFolder, Passphrase).Success);

        var b = CreateDevice("b");
        DeleteTaskSeed(b.Path, b.Key, "t1", 5_000);
        var conflicted = CloudBackup.Sync(b.Path, b.Key, _sharedFolder, Passphrase);
        Assert.True(conflicted.HasConflicts);
        Assert.Null(ReadTitle(b.Path, b.Key, "t1"));

        var conflict = Assert.Single(CloudBackup.GetConflicts(b.Path, b.Key));
        Assert.True(conflict.LocalDeleted);
        Assert.False(conflict.RemoteDeleted);
        Assert.True(CloudBackup.ResolveConflict(b.Path, b.Key, conflict.Id, keepLocal: false));
        Assert.Equal("Alive", ReadTitle(b.Path, b.Key, "t1"));
        Assert.True(CloudBackup.Sync(b.Path, b.Key, _sharedFolder, Passphrase).Success);
        Assert.Equal("Alive", ReadTitle(b.Path, b.Key, "t1"));
    }

    [Fact]
    public void Sync_MergesJournalNoteCategoryFocusAndLayout()
    {
        var a = CreateDevice("a");
        Exec(a.Path, a.Key,
            "INSERT INTO Categories (Id, Name, Colour, Glyph, CreatedAt) VALUES ('c1', 'Old name', 1, 'x', '2026-01-01 10:00:00');" +
            "INSERT INTO SyncLog (Entity, EntityId, UpdatedAt, Deleted) VALUES ('category', 'c1', 1000, 0);" +
            "INSERT INTO Notes (Id, Content, LastEdited) VALUES ('note1', 'A note', '2026-01-01 10:00:00');" +
            "INSERT INTO SyncLog (Entity, EntityId, UpdatedAt, Deleted) VALUES ('note', 'note1', 1000, 0);" +
            "INSERT INTO Journal (Day, Text, SavedAt) VALUES ('2026-01-01', 'A day', '2026-01-01 10:00:00');" +
            "INSERT INTO SyncLog (Entity, EntityId, UpdatedAt, Deleted) VALUES ('journal', '2026-01-01', 1000, 0);" +
            "INSERT INTO FocusSessions (Id, DurationMinutes, CompletedAt) VALUES ('f1', 25, '2026-01-01 10:00:00');" +
            "INSERT INTO SyncLog (Entity, EntityId, UpdatedAt, Deleted) VALUES ('focus', 'f1', 1000, 0);" +
            "INSERT INTO CardLayouts (Id, Height, Width, UpdatedAt) VALUES ('tasks', 300, 2, '2026-01-01 10:00:00');" +
            "INSERT INTO SyncLog (Entity, EntityId, UpdatedAt, Deleted) VALUES ('layout', 'tasks', 1000, 0);");
        Assert.True(CloudBackup.Sync(a.Path, a.Key, _sharedFolder, Passphrase).Success);

        var b = CreateDevice("b");
        Assert.True(CloudBackup.Sync(b.Path, b.Key, _sharedFolder, Passphrase).Success);
        Assert.Equal("Old name", Scalar(b.Path, b.Key, "SELECT Name FROM Categories WHERE Id = 'c1';"));
        Assert.Equal("A note", Scalar(b.Path, b.Key, "SELECT Content FROM Notes WHERE Id = 'note1';"));
        Assert.Equal("A day", Scalar(b.Path, b.Key, "SELECT Text FROM Journal WHERE Day = '2026-01-01';"));
        Assert.Equal(25L, Convert.ToInt64(Scalar(b.Path, b.Key, "SELECT DurationMinutes FROM FocusSessions WHERE Id = 'f1';")));
        Assert.Equal(300.0, Convert.ToDouble(Scalar(b.Path, b.Key, "SELECT Height FROM CardLayouts WHERE Id = 'tasks';")));

        // Both devices edit the category and the note after the first sync; both are conflicts now.
        Exec(a.Path, a.Key,
            "UPDATE Categories SET Name = 'A name' WHERE Id = 'c1';" +
            "UPDATE SyncLog SET UpdatedAt = 2000 WHERE Entity = 'category' AND EntityId = 'c1';" +
            "UPDATE Notes SET Content = 'A note 2' WHERE Id = 'note1';" +
            "UPDATE SyncLog SET UpdatedAt = 2000 WHERE Entity = 'note' AND EntityId = 'note1';");
        Assert.True(CloudBackup.Sync(a.Path, a.Key, _sharedFolder, Passphrase).Success);

        Exec(b.Path, b.Key,
            "UPDATE Categories SET Name = 'New name' WHERE Id = 'c1';" +
            "UPDATE SyncLog SET UpdatedAt = 2000 WHERE Entity = 'category' AND EntityId = 'c1';" +
            "UPDATE Notes SET Content = 'Older B note' WHERE Id = 'note1';" +
            "UPDATE SyncLog SET UpdatedAt = 900 WHERE Entity = 'note' AND EntityId = 'note1';");
        var conflicted = CloudBackup.Sync(b.Path, b.Key, _sharedFolder, Passphrase);
        Assert.True(conflicted.HasConflicts);
        Assert.Equal(2, conflicted.Conflicts);
        Assert.Equal("New name", Scalar(b.Path, b.Key, "SELECT Name FROM Categories WHERE Id = 'c1';"));
        Assert.Equal("Older B note", Scalar(b.Path, b.Key, "SELECT Content FROM Notes WHERE Id = 'note1';"));

        foreach (var conflict in CloudBackup.GetConflicts(b.Path, b.Key))
        {
            Assert.True(CloudBackup.ResolveConflict(b.Path, b.Key, conflict.Id, keepLocal: true));
        }

        Assert.True(CloudBackup.Sync(b.Path, b.Key, _sharedFolder, Passphrase).Success);
        Assert.True(CloudBackup.Sync(a.Path, a.Key, _sharedFolder, Passphrase).Success);
        Assert.Equal("New name", Scalar(a.Path, a.Key, "SELECT Name FROM Categories WHERE Id = 'c1';"));
        Assert.Equal("Older B note", Scalar(a.Path, a.Key, "SELECT Content FROM Notes WHERE Id = 'note1';"));
        Assert.Equal("A day", Scalar(a.Path, a.Key, "SELECT Text FROM Journal WHERE Day = '2026-01-01';"));
        Assert.Equal(25L, Convert.ToInt64(Scalar(a.Path, a.Key, "SELECT DurationMinutes FROM FocusSessions WHERE Id = 'f1';")));
        Assert.Equal(300.0, Convert.ToDouble(Scalar(a.Path, a.Key, "SELECT Height FROM CardLayouts WHERE Id = 'tasks';")));
    }

    [Fact]
    public void Sync_EditsToDifferentTaskFields_MergeWithoutConflict()
    {
        var a = CreateDevice("a");
        InsertTask(a.Path, a.Key, "t1", "Old title", 1_000);
        Assert.True(CloudBackup.Sync(a.Path, a.Key, _sharedFolder, Passphrase).Success);

        var b = CreateDevice("b");
        Assert.True(CloudBackup.Sync(b.Path, b.Key, _sharedFolder, Passphrase).Success);

        Exec(a.Path, a.Key,
            "UPDATE Tasks SET Title = 'From A' WHERE Id = 't1';" +
            "UPDATE SyncLog SET UpdatedAt = 3000 WHERE Entity = 'task' AND EntityId = 't1';");
        Assert.True(CloudBackup.Sync(a.Path, a.Key, _sharedFolder, Passphrase).Success);

        Exec(b.Path, b.Key,
            "UPDATE Tasks SET Deadline = '2026-02-01 09:00:00' WHERE Id = 't1';" +
            "UPDATE SyncLog SET UpdatedAt = 2000 WHERE Entity = 'task' AND EntityId = 't1';");
        var result = CloudBackup.Sync(b.Path, b.Key, _sharedFolder, Passphrase);

        Assert.True(result.Success, result.Error);
        Assert.Equal("From A", ReadTitle(b.Path, b.Key, "t1"));
        Assert.Equal("2026-02-01 09:00:00", Scalar(b.Path, b.Key, "SELECT Deadline FROM Tasks WHERE Id = 't1';") as string);

        Assert.True(CloudBackup.Sync(a.Path, a.Key, _sharedFolder, Passphrase).Success);
        Assert.Equal("From A", ReadTitle(a.Path, a.Key, "t1"));
        Assert.Equal("2026-02-01 09:00:00", Scalar(a.Path, a.Key, "SELECT Deadline FROM Tasks WHERE Id = 't1';") as string);
    }

    [Fact]
    public void Sync_EditsToDifferentNoteFields_MergeWithoutConflict()
    {
        var a = CreateDevice("a");
        Exec(a.Path, a.Key,
            "INSERT INTO Notes (Id, Content, LastEdited) VALUES ('note1', 'Old note', '2026-01-01 10:00:00');" +
            "INSERT INTO SyncLog (Entity, EntityId, UpdatedAt, Deleted) VALUES ('note', 'note1', 1000, 0);");
        Assert.True(CloudBackup.Sync(a.Path, a.Key, _sharedFolder, Passphrase).Success);

        var b = CreateDevice("b");
        Assert.True(CloudBackup.Sync(b.Path, b.Key, _sharedFolder, Passphrase).Success);

        Exec(a.Path, a.Key,
            "UPDATE Notes SET Content = 'From A' WHERE Id = 'note1';" +
            "UPDATE SyncLog SET UpdatedAt = 3000 WHERE Entity = 'note' AND EntityId = 'note1';");
        Assert.True(CloudBackup.Sync(a.Path, a.Key, _sharedFolder, Passphrase).Success);

        Exec(b.Path, b.Key,
            "UPDATE Notes SET LastEdited = '2026-01-02 10:00:00' WHERE Id = 'note1';" +
            "UPDATE SyncLog SET UpdatedAt = 2000 WHERE Entity = 'note' AND EntityId = 'note1';");
        var result = CloudBackup.Sync(b.Path, b.Key, _sharedFolder, Passphrase);

        Assert.True(result.Success, result.Error);
        Assert.Equal("From A", Scalar(b.Path, b.Key, "SELECT Content FROM Notes WHERE Id = 'note1';") as string);
        Assert.Equal("2026-01-02 10:00:00", Scalar(b.Path, b.Key, "SELECT LastEdited FROM Notes WHERE Id = 'note1';") as string);

        Assert.True(CloudBackup.Sync(a.Path, a.Key, _sharedFolder, Passphrase).Success);
        Assert.Equal("From A", Scalar(a.Path, a.Key, "SELECT Content FROM Notes WHERE Id = 'note1';") as string);
        Assert.Equal("2026-01-02 10:00:00", Scalar(a.Path, a.Key, "SELECT LastEdited FROM Notes WHERE Id = 'note1';") as string);
    }

    [Fact]
    public void Sync_EditsToDifferentJournalFields_MergeWithoutConflict()
    {
        var a = CreateDevice("a");
        Exec(a.Path, a.Key,
            "INSERT INTO Journal (Day, Text, SavedAt) VALUES ('2026-01-01', 'Old day', '2026-01-01 10:00:00');" +
            "INSERT INTO SyncLog (Entity, EntityId, UpdatedAt, Deleted) VALUES ('journal', '2026-01-01', 1000, 0);");
        Assert.True(CloudBackup.Sync(a.Path, a.Key, _sharedFolder, Passphrase).Success);

        var b = CreateDevice("b");
        Assert.True(CloudBackup.Sync(b.Path, b.Key, _sharedFolder, Passphrase).Success);

        Exec(a.Path, a.Key,
            "UPDATE Journal SET Text = 'From A' WHERE Day = '2026-01-01';" +
            "UPDATE SyncLog SET UpdatedAt = 3000 WHERE Entity = 'journal' AND EntityId = '2026-01-01';");
        Assert.True(CloudBackup.Sync(a.Path, a.Key, _sharedFolder, Passphrase).Success);

        Exec(b.Path, b.Key,
            "UPDATE Journal SET SavedAt = '2026-01-02 10:00:00' WHERE Day = '2026-01-01';" +
            "UPDATE SyncLog SET UpdatedAt = 2000 WHERE Entity = 'journal' AND EntityId = '2026-01-01';");
        var result = CloudBackup.Sync(b.Path, b.Key, _sharedFolder, Passphrase);

        Assert.True(result.Success, result.Error);
        Assert.Equal("From A", Scalar(b.Path, b.Key, "SELECT Text FROM Journal WHERE Day = '2026-01-01';") as string);
        Assert.Equal("2026-01-02 10:00:00", Scalar(b.Path, b.Key, "SELECT SavedAt FROM Journal WHERE Day = '2026-01-01';") as string);

        Assert.True(CloudBackup.Sync(a.Path, a.Key, _sharedFolder, Passphrase).Success);
        Assert.Equal("From A", Scalar(a.Path, a.Key, "SELECT Text FROM Journal WHERE Day = '2026-01-01';") as string);
        Assert.Equal("2026-01-02 10:00:00", Scalar(a.Path, a.Key, "SELECT SavedAt FROM Journal WHERE Day = '2026-01-01';") as string);
    }

    [Fact]
    public void Sync_ColumnConflictKeepsMergedNonConflictingColumns()
    {
        var a = CreateDevice("a");
        InsertTask(a.Path, a.Key, "t1", "Old title", 1_000);
        Assert.True(CloudBackup.Sync(a.Path, a.Key, _sharedFolder, Passphrase).Success);

        var b = CreateDevice("b");
        Assert.True(CloudBackup.Sync(b.Path, b.Key, _sharedFolder, Passphrase).Success);

        Exec(a.Path, a.Key,
            "UPDATE Tasks SET Title = 'A title', Deadline = '2026-02-01 09:00:00' WHERE Id = 't1';" +
            "UPDATE SyncLog SET UpdatedAt = 4000 WHERE Entity = 'task' AND EntityId = 't1';");
        Assert.True(CloudBackup.Sync(a.Path, a.Key, _sharedFolder, Passphrase).Success);

        Exec(b.Path, b.Key,
            "UPDATE Tasks SET Title = 'B title', Priority = 2 WHERE Id = 't1';" +
            "UPDATE SyncLog SET UpdatedAt = 3000 WHERE Entity = 'task' AND EntityId = 't1';");
        var conflicted = CloudBackup.Sync(b.Path, b.Key, _sharedFolder, Passphrase);

        Assert.True(conflicted.HasConflicts);
        Assert.Equal(1, conflicted.Conflicts);
        Assert.Equal("B title", ReadTitle(b.Path, b.Key, "t1"));
        Assert.Equal("2026-02-01 09:00:00", Scalar(b.Path, b.Key, "SELECT Deadline FROM Tasks WHERE Id = 't1';") as string);
        Assert.Equal(2L, Convert.ToInt64(Scalar(b.Path, b.Key, "SELECT Priority FROM Tasks WHERE Id = 't1';")));

        var conflict = Assert.Single(CloudBackup.GetConflicts(b.Path, b.Key));
        Assert.Equal("Title: B title", conflict.LocalSummary);
        Assert.Equal("Title: A title", conflict.RemoteSummary);

        Assert.True(CloudBackup.ResolveConflict(b.Path, b.Key, conflict.Id, keepLocal: true));
        Assert.True(CloudBackup.Sync(b.Path, b.Key, _sharedFolder, Passphrase).Success);

        Assert.True(CloudBackup.Sync(a.Path, a.Key, _sharedFolder, Passphrase).Success);
        Assert.Equal("B title", ReadTitle(a.Path, a.Key, "t1"));
        Assert.Equal("2026-02-01 09:00:00", Scalar(a.Path, a.Key, "SELECT Deadline FROM Tasks WHERE Id = 't1';") as string);
        Assert.Equal(2L, Convert.ToInt64(Scalar(a.Path, a.Key, "SELECT Priority FROM Tasks WHERE Id = 't1';")));
    }

    [Fact]
    public void Sync_ColumnConflict_UseOtherDevice_KeepsNonConflictingLocalFields()
    {
        var a = CreateDevice("a");
        InsertTask(a.Path, a.Key, "t1", "Old title", 1_000);
        Assert.True(CloudBackup.Sync(a.Path, a.Key, _sharedFolder, Passphrase).Success);

        var b = CreateDevice("b");
        Assert.True(CloudBackup.Sync(b.Path, b.Key, _sharedFolder, Passphrase).Success);

        Exec(a.Path, a.Key,
            "UPDATE Tasks SET Title = 'A title', Deadline = '2026-02-01 09:00:00' WHERE Id = 't1';" +
            "UPDATE SyncLog SET UpdatedAt = 4000 WHERE Entity = 'task' AND EntityId = 't1';");
        Assert.True(CloudBackup.Sync(a.Path, a.Key, _sharedFolder, Passphrase).Success);

        Exec(b.Path, b.Key,
            "UPDATE Tasks SET Title = 'B title', Priority = 2 WHERE Id = 't1';" +
            "UPDATE SyncLog SET UpdatedAt = 3000 WHERE Entity = 'task' AND EntityId = 't1';");
        var conflicted = CloudBackup.Sync(b.Path, b.Key, _sharedFolder, Passphrase);
        Assert.True(conflicted.HasConflicts);

        var conflict = Assert.Single(CloudBackup.GetConflicts(b.Path, b.Key));
        Assert.Equal("Title: B title", conflict.LocalSummary);
        Assert.Equal("Title: A title", conflict.RemoteSummary);

        Assert.True(CloudBackup.ResolveConflict(b.Path, b.Key, conflict.Id, keepLocal: false));
        Assert.Empty(CloudBackup.GetConflicts(b.Path, b.Key));
        Assert.Equal("A title", ReadTitle(b.Path, b.Key, "t1"));
        Assert.Equal("2026-02-01 09:00:00", Scalar(b.Path, b.Key, "SELECT Deadline FROM Tasks WHERE Id = 't1';") as string);
        Assert.Equal(2L, Convert.ToInt64(Scalar(b.Path, b.Key, "SELECT Priority FROM Tasks WHERE Id = 't1';")));

        Assert.True(CloudBackup.Sync(b.Path, b.Key, _sharedFolder, Passphrase).Success);
        Assert.True(CloudBackup.Sync(a.Path, a.Key, _sharedFolder, Passphrase).Success);
        Assert.Equal("A title", ReadTitle(a.Path, a.Key, "t1"));
        Assert.Equal("2026-02-01 09:00:00", Scalar(a.Path, a.Key, "SELECT Deadline FROM Tasks WHERE Id = 't1';") as string);
        Assert.Equal(2L, Convert.ToInt64(Scalar(a.Path, a.Key, "SELECT Priority FROM Tasks WHERE Id = 't1';")));
    }

    [Fact]
    public void Sync_OldBaseWithoutBaseRows_FallsBackToWholeRowMerge()
    {
        var a = CreateDevice("a");
        InsertTask(a.Path, a.Key, "t1", "Old title", 1_000);
        Assert.True(CloudBackup.Sync(a.Path, a.Key, _sharedFolder, Passphrase).Success);

        var b = CreateDevice("b");
        Assert.True(CloudBackup.Sync(b.Path, b.Key, _sharedFolder, Passphrase).Success);

        // Simulate an older database that has SyncBase hashes but no SyncBaseRows.
        Exec(b.Path, b.Key, "DELETE FROM SyncBaseRows;");

        Exec(a.Path, a.Key,
            "UPDATE Tasks SET Title = 'From A' WHERE Id = 't1';" +
            "UPDATE SyncLog SET UpdatedAt = 3000 WHERE Entity = 'task' AND EntityId = 't1';");
        Assert.True(CloudBackup.Sync(a.Path, a.Key, _sharedFolder, Passphrase).Success);

        var result = CloudBackup.Sync(b.Path, b.Key, _sharedFolder, Passphrase);

        Assert.True(result.Success, result.Error);
        Assert.Equal("From A", ReadTitle(b.Path, b.Key, "t1"));
    }

    [Fact]
    public void Sync_PreferencesTravelBetweenDevices()
    {
        var a = CreateDevice("a");
        Exec(a.Path, a.Key,
            "INSERT INTO Preferences (Id, Json, UpdatedAt) VALUES ('workspace', '{\"Theme\":\"dark\"}', 1000);" +
            "INSERT INTO SyncLog (Entity, EntityId, UpdatedAt, Deleted) VALUES ('preference', 'workspace', 1000, 0);");
        Assert.True(CloudBackup.Sync(a.Path, a.Key, _sharedFolder, Passphrase).Success);

        var b = CreateDevice("b");
        Assert.True(CloudBackup.Sync(b.Path, b.Key, _sharedFolder, Passphrase).Success);
        Assert.Equal("{\"Theme\":\"dark\"}", Scalar(b.Path, b.Key, "SELECT Json FROM Preferences WHERE Id = 'workspace';"));

        Exec(b.Path, b.Key,
            "UPDATE Preferences SET Json = '{\"Theme\":\"light\"}', UpdatedAt = 2000 WHERE Id = 'workspace';" +
            "UPDATE SyncLog SET UpdatedAt = 2000 WHERE Entity = 'preference' AND EntityId = 'workspace';");
        Assert.True(CloudBackup.Sync(b.Path, b.Key, _sharedFolder, Passphrase).Success);

        Assert.True(CloudBackup.Sync(a.Path, a.Key, _sharedFolder, Passphrase).Success);
        Assert.Equal("{\"Theme\":\"light\"}", Scalar(a.Path, a.Key, "SELECT Json FROM Preferences WHERE Id = 'workspace';"));
    }

    [Fact]
    public void Sync_IncrementsTheGenerationNumber()
    {
        var a = CreateDevice("a");
        InsertTask(a.Path, a.Key, "a1", "From A", 1_000);
        Assert.True(CloudBackup.Sync(a.Path, a.Key, _sharedFolder, Passphrase).Success);
        var sharedPath = Path.Combine(_sharedFolder, CloudBackup.FileName);
        Assert.Equal(1, CloudBackup.ReadGeneration(sharedPath));

        Assert.True(CloudBackup.Sync(a.Path, a.Key, _sharedFolder, Passphrase).Success);
        Assert.Equal(2, CloudBackup.ReadGeneration(sharedPath));
    }

    [Fact]
    public void Sync_MergesAndRemovesAConflictCopy()
    {
        var a = CreateDevice("a");
        InsertTask(a.Path, a.Key, "a1", "From A", 1_000);
        Assert.True(CloudBackup.Sync(a.Path, a.Key, _sharedFolder, Passphrase).Success);

        var b = CreateDevice("b");
        Assert.True(CloudBackup.Sync(b.Path, b.Key, _sharedFolder, Passphrase).Success);

        // C writes a snapshot with a row that is not in the shared file yet.
        var c = CreateDevice("c");
        InsertTask(c.Path, c.Key, "c1", "From C", 2_000);
        var otherFolder = Path.Combine(_root, "other");
        Assert.True(CloudBackup.Sync(c.Path, c.Key, otherFolder, Passphrase).Success);
        var conflictCopy = Path.Combine(_sharedFolder, "gungun-backup (conflicted copy).gcbackup");
        File.Copy(Path.Combine(otherFolder, CloudBackup.FileName), conflictCopy);

        var result = CloudBackup.Sync(b.Path, b.Key, _sharedFolder, Passphrase);

        Assert.True(result.Success, result.Error);
        Assert.Equal("From C", ReadTitle(b.Path, b.Key, "c1"));
        Assert.False(File.Exists(conflictCopy));
        Assert.True(CloudBackup.Sync(a.Path, a.Key, _sharedFolder, Passphrase).Success);
        Assert.Equal("From C", ReadTitle(a.Path, a.Key, "c1"));
    }

    [Fact]
    public void ChangePassphrase_ReencryptsTheSharedFileAndConflictCopies()
    {
        var a = CreateDevice("a");
        InsertTask(a.Path, a.Key, "a1", "From A", 1_000);
        Assert.True(CloudBackup.Sync(a.Path, a.Key, _sharedFolder, Passphrase).Success);
        var sharedPath = Path.Combine(_sharedFolder, CloudBackup.FileName);
        var before = CloudBackup.ReadGeneration(sharedPath);

        var c = CreateDevice("c");
        InsertTask(c.Path, c.Key, "c1", "From C", 2_000);
        var otherFolder = Path.Combine(_root, "other");
        Assert.True(CloudBackup.Sync(c.Path, c.Key, otherFolder, Passphrase).Success);
        var conflictCopy = Path.Combine(_sharedFolder, "gungun-backup (conflicted copy).gcbackup");
        File.Copy(Path.Combine(otherFolder, CloudBackup.FileName), conflictCopy);

        var changed = CloudBackup.ChangePassphrase(_sharedFolder, Passphrase, NewPassphrase);

        Assert.True(changed.Success, changed.Error);
        Assert.Equal(before + 1, CloudBackup.ReadGeneration(sharedPath));
        Assert.False(CloudBackup.Sync(a.Path, a.Key, _sharedFolder, Passphrase).Success);

        var b = CreateDevice("b");
        var synced = CloudBackup.Sync(b.Path, b.Key, _sharedFolder, NewPassphrase);
        Assert.True(synced.Success, synced.Error);
        Assert.Equal("From A", ReadTitle(b.Path, b.Key, "a1"));
        Assert.Equal("From C", ReadTitle(b.Path, b.Key, "c1"));
        Assert.False(File.Exists(conflictCopy));
    }

    [Fact]
    public void ChangePassphrase_WithWrongOldPassphrase_LeavesSharedFileAlone()
    {
        var a = CreateDevice("a");
        InsertTask(a.Path, a.Key, "a1", "From A", 1_000);
        Assert.True(CloudBackup.Sync(a.Path, a.Key, _sharedFolder, Passphrase).Success);
        var sharedPath = Path.Combine(_sharedFolder, CloudBackup.FileName);
        var before = File.ReadAllBytes(sharedPath);

        var changed = CloudBackup.ChangePassphrase(_sharedFolder, "not-the-passphrase", NewPassphrase);

        Assert.False(changed.Success);
        Assert.Equal(before, File.ReadAllBytes(sharedPath));
        Assert.True(CloudBackup.Sync(a.Path, a.Key, _sharedFolder, Passphrase).Success);
    }

    [Fact]
    public void ChangePassphrase_CanBeRetriedAfterItAlreadyChanged()
    {
        var a = CreateDevice("a");
        InsertTask(a.Path, a.Key, "a1", "From A", 1_000);
        Assert.True(CloudBackup.Sync(a.Path, a.Key, _sharedFolder, Passphrase).Success);

        Assert.True(CloudBackup.ChangePassphrase(_sharedFolder, Passphrase, NewPassphrase).Success);
        var second = CloudBackup.ChangePassphrase(_sharedFolder, Passphrase, NewPassphrase);

        Assert.True(second.Success, second.Error);
        Assert.True(CloudBackup.Sync(a.Path, a.Key, _sharedFolder, NewPassphrase).Success);
    }

    [Fact]
    public void ChangePassphrase_WithoutASharedFile_Fails()
    {
        var result = CloudBackup.ChangePassphrase(_sharedFolder, Passphrase, NewPassphrase);

        Assert.False(result.Success);
    }

    [Fact]
    public void PruneSyncLog_RemovesOnlyOldTombstones()
    {
        var a = CreateDevice("a");
        InsertTask(a.Path, a.Key, "old", "Old", 1_000);
        InsertTask(a.Path, a.Key, "recent", "Recent", 1_000);
        InsertTask(a.Path, a.Key, "live", "Live", 1_000);
        var oldTicks = DateTime.UtcNow.AddDays(-(CloudBackup.TombstoneRetentionDays + 1)).Ticks;
        var recentTicks = DateTime.UtcNow.AddDays(-1).Ticks;
        Exec(a.Path, a.Key,
            "DELETE FROM Tasks WHERE Id = 'old';" +
            $"UPDATE SyncLog SET UpdatedAt = {oldTicks}, Deleted = 1 WHERE Entity = 'task' AND EntityId = 'old';" +
            "DELETE FROM Tasks WHERE Id = 'recent';" +
            $"UPDATE SyncLog SET UpdatedAt = {recentTicks}, Deleted = 1 WHERE Entity = 'task' AND EntityId = 'recent';");

        var removed = CloudBackup.PruneSyncLog(a.Path, a.Key);

        Assert.Equal(1, removed);
        Assert.Equal(0L, Convert.ToInt64(Scalar(a.Path, a.Key, "SELECT COUNT(*) FROM SyncLog WHERE Entity = 'task' AND EntityId = 'old';")));
        Assert.Equal(1L, Convert.ToInt64(Scalar(a.Path, a.Key, "SELECT COUNT(*) FROM SyncLog WHERE Entity = 'task' AND EntityId = 'recent';")));
        Assert.Equal(1L, Convert.ToInt64(Scalar(a.Path, a.Key, "SELECT COUNT(*) FROM SyncLog WHERE Entity = 'task' AND EntityId = 'live';")));
    }

    [Fact]
    public void Sync_PrunesOldTombstonesAfterWriting()
    {
        var a = CreateDevice("a");
        InsertTask(a.Path, a.Key, "old", "Old", 1_000);
        InsertTask(a.Path, a.Key, "live", "Live", 1_000);
        var oldTicks = DateTime.UtcNow.AddDays(-(CloudBackup.TombstoneRetentionDays + 1)).Ticks;
        Exec(a.Path, a.Key,
            "DELETE FROM Tasks WHERE Id = 'old';" +
            $"UPDATE SyncLog SET UpdatedAt = {oldTicks}, Deleted = 1 WHERE Entity = 'task' AND EntityId = 'old';");

        Assert.True(CloudBackup.Sync(a.Path, a.Key, _sharedFolder, Passphrase).Success);

        Assert.Equal(0L, Convert.ToInt64(Scalar(a.Path, a.Key, "SELECT COUNT(*) FROM SyncLog WHERE Entity = 'task' AND EntityId = 'old' AND Deleted = 1;")));
        Assert.Equal("Live", ReadTitle(a.Path, a.Key, "live"));
    }

    [Fact]
    public void Sync_WithWrongPassphrase_FailsAndLeavesLocalDataAlone()
    {
        var a = CreateDevice("a");
        InsertTask(a.Path, a.Key, "a1", "From A", 1_000);
        Assert.True(CloudBackup.Sync(a.Path, a.Key, _sharedFolder, Passphrase).Success);

        var b = CreateDevice("b");
        InsertTask(b.Path, b.Key, "b1", "From B", 2_000);
        var result = CloudBackup.Sync(b.Path, b.Key, _sharedFolder, "not-the-passphrase");

        Assert.False(result.Success);
        Assert.NotNull(result.Error);
        Assert.Null(ReadTitle(b.Path, b.Key, "a1"));
        Assert.Equal("From B", ReadTitle(b.Path, b.Key, "b1"));
    }

    private sealed record Device(string Path, byte[] Key);

    private Device CreateDevice(string name)
    {
        var directory = Path.Combine(_root, "device-" + name);
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "gungun.db");
        var keyPath = Path.Combine(directory, "db.key");

        using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Pooling = false,
        }.ToString()))
        {
            connection.Open();
            using var create = connection.CreateCommand();
            create.CommandText = Schema;
            create.ExecuteNonQuery();
        }

        var preparation = DatabaseEncryption.Prepare(path, keyPath);
        Assert.Null(preparation.Error);
        Assert.NotNull(preparation.Key);
        return new Device(path, preparation.Key!);
    }

    private const string Schema =
        "CREATE TABLE Tasks (Id TEXT NOT NULL PRIMARY KEY, Title TEXT NOT NULL, IsCompleted INTEGER NOT NULL, " +
        "CreatedAt TEXT NOT NULL, CompletedAt TEXT NULL, Deadline TEXT NULL, FocusMinutes INTEGER NULL, " +
        "FocusMinutesDone INTEGER NOT NULL DEFAULT 0, ReminderAt TEXT NULL, RRule TEXT NULL, " +
        "SpawnedTaskId TEXT NULL, CategoryId TEXT NULL, Priority INTEGER NOT NULL DEFAULT 0);" +
        "CREATE TABLE Categories (Id TEXT NOT NULL PRIMARY KEY, Name TEXT NOT NULL, Colour INTEGER NOT NULL, " +
        "Glyph TEXT NULL, CreatedAt TEXT NOT NULL);" +
        "CREATE TABLE FocusSessions (Id TEXT NOT NULL PRIMARY KEY, DurationMinutes INTEGER NOT NULL, CompletedAt TEXT NOT NULL);" +
        "CREATE TABLE Journal (Day TEXT NOT NULL PRIMARY KEY, Text TEXT NOT NULL, SavedAt TEXT NOT NULL);" +
        "CREATE TABLE Notes (Id TEXT NOT NULL PRIMARY KEY, Content TEXT NOT NULL, LastEdited TEXT NOT NULL);" +
        "CREATE TABLE CardLayouts (Id TEXT NOT NULL PRIMARY KEY, Height REAL NOT NULL, Width REAL NULL, UpdatedAt TEXT NOT NULL);" +
        SyncLog.CreateTableSql + ";" +
        SyncLog.CreatePreferencesTableSql + ";";

    private static void InsertTask(string path, byte[] key, string id, string title, long logTicks) =>
        Exec(path, key,
            $"INSERT INTO Tasks (Id, Title, IsCompleted, CreatedAt, Priority) VALUES ('{id}', '{title}', 0, '2026-01-01 10:00:00', 0);" +
            $"INSERT INTO SyncLog (Entity, EntityId, UpdatedAt, Deleted) VALUES ('task', '{id}', {logTicks}, 0);");

    private static void UpdateTask(string path, byte[] key, string id, string title, long logTicks) =>
        Exec(path, key,
            $"UPDATE Tasks SET Title = '{title}' WHERE Id = '{id}';" +
            $"UPDATE SyncLog SET UpdatedAt = {logTicks}, Deleted = 0 WHERE Entity = 'task' AND EntityId = '{id}';");

    private static void DeleteTask(string path, byte[] key, string id, long logTicks) =>
        Exec(path, key,
            $"DELETE FROM Tasks WHERE Id = '{id}';" +
            $"UPDATE SyncLog SET UpdatedAt = {logTicks}, Deleted = 1 WHERE Entity = 'task' AND EntityId = '{id}';");

    private static void DeleteTaskSeed(string path, byte[] key, string id, long logTicks) =>
        Exec(path, key,
            $"INSERT INTO SyncLog (Entity, EntityId, UpdatedAt, Deleted) VALUES ('task', '{id}', {logTicks}, 1);");

    private static void Exec(string path, byte[] key, string sql)
    {
        using var connection = new SqliteConnection(
            DatabaseEncryption.ConnectionString(path, key, SqliteOpenMode.ReadWrite, pooling: false));
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static string? ReadTitle(string path, byte[] key, string id) =>
        Scalar(path, key, $"SELECT Title FROM Tasks WHERE Id = '{id}';") as string;

    private static int CountTasks(string path, byte[] key) =>
        Convert.ToInt32(Scalar(path, key, "SELECT COUNT(*) FROM Tasks;"));

    private static object? Scalar(string path, byte[] key, string sql)
    {
        using var connection = new SqliteConnection(
            DatabaseEncryption.ConnectionString(path, key, SqliteOpenMode.ReadOnly, pooling: false));
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        var value = command.ExecuteScalar();
        return value is DBNull ? null : value;
    }
}
