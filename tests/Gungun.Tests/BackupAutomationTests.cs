using Microsoft.Data.Sqlite;
using Gungun.Data;
using Gungun.Services.Backup;
using Gungun.Settings;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// The automatic backup paths that used to live only in the window code: sync on start, encrypted
/// backup on exit, and the passphrase confirmation before a manual sync. The tests use the real
/// encrypted database and the same source files the app compiles.
/// </summary>
public sealed class BackupAutomationTests : IDisposable
{
    private const string Passphrase = "correct-horse-battery";

    private readonly string _root;
    private readonly string _sharedFolder;

    public BackupAutomationTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "gungun-automation-tests-" + Guid.NewGuid().ToString("n"));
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

    [Theory]
    [InlineData(null, null)]
    [InlineData("", "")]
    [InlineData("short", "short")]
    [InlineData("1234567", "1234567")]
    [InlineData("        ", "        ")]
    public void CheckPassphrase_RejectsAMissingOrShortPassphrase(string? passphrase, string? confirmation)
    {
        Assert.Equal(PassphraseCheck.Missing, BackupAutomation.CheckPassphrase(passphrase, confirmation));
    }

    [Fact]
    public void CheckPassphrase_RejectsADifferentConfirmation()
    {
        Assert.Equal(
            PassphraseCheck.Mismatch,
            BackupAutomation.CheckPassphrase(Passphrase, "correct-horse-batterY"));
        Assert.Equal(
            PassphraseCheck.Mismatch,
            BackupAutomation.CheckPassphrase(Passphrase, string.Empty));
    }

    [Fact]
    public void CheckPassphrase_AcceptsAnExactMatch()
    {
        Assert.Equal(PassphraseCheck.Ok, BackupAutomation.CheckPassphrase(Passphrase, Passphrase));
    }

    [Fact]
    public void SyncOnStart_DoesNothingWhenSwitchedOff()
    {
        var device = CreateDevice("a");
        InsertTask(device.Path, device.Key, "a1", "From A");
        var settings = new WorkspaceSettings { AutoSyncOnStart = false, BackupFolder = _sharedFolder };

        var result = BackupAutomation.SyncOnStart(settings, Passphrase, device.Key, device.Path);

        Assert.Null(result);
        Assert.Null(settings.LastBackupUtc);
        Assert.False(File.Exists(Path.Combine(_sharedFolder, CloudBackup.FileName)));
    }

    [Fact]
    public void SyncOnStart_NeedsARememberedPassphrase()
    {
        var device = CreateDevice("a");
        InsertTask(device.Path, device.Key, "a1", "From A");
        var settings = new WorkspaceSettings { AutoSyncOnStart = true, BackupFolder = _sharedFolder };

        Assert.Null(BackupAutomation.SyncOnStart(settings, null, device.Key, device.Path));
        Assert.Null(BackupAutomation.SyncOnStart(settings, string.Empty, device.Key, device.Path));
        Assert.Null(settings.LastBackupUtc);
        Assert.False(File.Exists(Path.Combine(_sharedFolder, CloudBackup.FileName)));
    }

    [Fact]
    public void SyncOnStart_NeedsAFolderAndAKey()
    {
        var device = CreateDevice("a");
        InsertTask(device.Path, device.Key, "a1", "From A");

        var noFolder = new WorkspaceSettings { AutoSyncOnStart = true };
        Assert.Null(BackupAutomation.SyncOnStart(noFolder, Passphrase, device.Key, device.Path));

        var noKey = new WorkspaceSettings { AutoSyncOnStart = true, BackupFolder = _sharedFolder };
        Assert.Null(BackupAutomation.SyncOnStart(noKey, Passphrase, null, device.Path));

        Assert.Null(noFolder.LastBackupUtc);
        Assert.Null(noKey.LastBackupUtc);
        Assert.False(File.Exists(Path.Combine(_sharedFolder, CloudBackup.FileName)));
    }

    [Fact]
    public void SyncOnStart_WritesTheSnapshotAndUpdatesTheTime()
    {
        var device = CreateDevice("a");
        InsertTask(device.Path, device.Key, "a1", "From A");
        var settings = new WorkspaceSettings { AutoSyncOnStart = true, BackupFolder = _sharedFolder };
        var before = DateTime.UtcNow;

        var result = BackupAutomation.SyncOnStart(settings, Passphrase, device.Key, device.Path);

        Assert.NotNull(result);
        Assert.True(result!.Success, result.Error);
        Assert.True(File.Exists(Path.Combine(_sharedFolder, CloudBackup.FileName)));
        Assert.NotNull(settings.LastBackupUtc);
        Assert.True(settings.LastBackupUtc >= before);
        Assert.NotNull(settings.LastSyncUtc);
        Assert.Equal(string.Empty, settings.LastSyncError);
    }

    [Fact]
    public void SyncOnStart_MergesTheOtherDeviceBeforeWritingBack()
    {
        var a = CreateDevice("a");
        InsertTask(a.Path, a.Key, "a1", "From A");
        Assert.True(CloudBackup.Sync(a.Path, a.Key, _sharedFolder, Passphrase).Success);

        var b = CreateDevice("b");
        InsertTask(b.Path, b.Key, "b1", "From B");
        var settings = new WorkspaceSettings { AutoSyncOnStart = true, BackupFolder = _sharedFolder };

        var result = BackupAutomation.SyncOnStart(settings, Passphrase, b.Key, b.Path);

        Assert.True(result?.Success, result?.Error);
        Assert.Equal("From A", ReadTitle(b.Path, b.Key, "a1"));
        Assert.Equal("From B", ReadTitle(b.Path, b.Key, "b1"));
        Assert.NotNull(settings.LastBackupUtc);
    }

    [Fact]
    public void SyncOnStart_WithTheWrongPassphrase_ReportsTheErrorAndKeepsTheOldTime()
    {
        var a = CreateDevice("a");
        InsertTask(a.Path, a.Key, "a1", "From A");
        Assert.True(CloudBackup.Sync(a.Path, a.Key, _sharedFolder, Passphrase).Success);

        var b = CreateDevice("b");
        InsertTask(b.Path, b.Key, "b1", "From B");
        var settings = new WorkspaceSettings
        {
            AutoSyncOnStart = true,
            BackupFolder = _sharedFolder,
            LastBackupUtc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
        };

        var result = BackupAutomation.SyncOnStart(settings, "not-the-passphrase", b.Key, b.Path);

        Assert.NotNull(result);
        Assert.False(result!.Success);
        Assert.NotNull(result.Error);
        Assert.Equal(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), settings.LastBackupUtc);
        Assert.Null(settings.LastSyncUtc);
        Assert.False(string.IsNullOrWhiteSpace(settings.LastSyncError));
    }

    [Fact]
    public void SyncOnStart_WithAConflict_DoesNotUpdateTheTime()
    {
        var a = CreateDevice("a");
        InsertTask(a.Path, a.Key, "t1", "Old");
        Assert.True(CloudBackup.Sync(a.Path, a.Key, _sharedFolder, Passphrase).Success);

        var b = CreateDevice("b");
        Assert.True(CloudBackup.Sync(b.Path, b.Key, _sharedFolder, Passphrase).Success);

        UpdateTask(a.Path, a.Key, "t1", "From A", 4_000);
        Assert.True(CloudBackup.Sync(a.Path, a.Key, _sharedFolder, Passphrase).Success);
        UpdateTask(b.Path, b.Key, "t1", "From B", 3_000);

        var oldTime = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var settings = new WorkspaceSettings
        {
            AutoSyncOnStart = true,
            BackupFolder = _sharedFolder,
            LastBackupUtc = oldTime,
        };

        var result = BackupAutomation.SyncOnStart(settings, Passphrase, b.Key, b.Path);

        Assert.NotNull(result);
        Assert.True(result!.HasConflicts);
        Assert.Equal(oldTime, settings.LastBackupUtc);
    }

    [Fact]
    public void SyncInBackground_UpdatesLastSyncAndClearsAnOlderError()
    {
        var device = CreateDevice("a");
        InsertTask(device.Path, device.Key, "a1", "From A");
        var settings = new WorkspaceSettings
        {
            AutoSyncOnStart = true,
            BackupFolder = _sharedFolder,
            LastSyncError = "old failure",
        };
        var before = DateTime.UtcNow;

        var result = BackupAutomation.SyncInBackground(settings, Passphrase, device.Key, device.Path);

        Assert.NotNull(result);
        Assert.True(result!.Success, result.Error);
        Assert.NotNull(settings.LastSyncUtc);
        Assert.True(settings.LastSyncUtc >= before);
        Assert.Equal(string.Empty, settings.LastSyncError);
    }

    [Fact]
    public void RecordSyncResult_ConflictClearsTheErrorAndKeepsTheTimes()
    {
        var syncTime = new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc);
        var backupTime = new DateTime(2026, 1, 3, 0, 0, 0, DateTimeKind.Utc);
        var settings = new WorkspaceSettings
        {
            LastSyncUtc = syncTime,
            LastBackupUtc = backupTime,
            LastSyncError = "old failure",
        };

        BackupAutomation.RecordSyncResult(settings, BackupResult.ConflictsFound(2));

        Assert.Equal(syncTime, settings.LastSyncUtc);
        Assert.Equal(backupTime, settings.LastBackupUtc);
        Assert.Equal(string.Empty, settings.LastSyncError);
    }

    [Fact]
    public void RecordSyncResult_FailureStoresTheReasonAndKeepsTheLastSuccessTime()
    {
        var syncTime = new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc);
        var settings = new WorkspaceSettings { LastSyncUtc = syncTime };

        BackupAutomation.RecordSyncResult(settings, BackupResult.Fail("disk full"));

        Assert.Equal(syncTime, settings.LastSyncUtc);
        Assert.Equal("disk full", settings.LastSyncError);
    }

    [Fact]
    public void CanBackUpOnExit_NeedsAFolderAndAPassphrase()
    {
        var settings = new WorkspaceSettings { BackupFolder = _sharedFolder };

        Assert.False(BackupAutomation.CanBackUpOnExit(settings, null));
        Assert.False(BackupAutomation.CanBackUpOnExit(new WorkspaceSettings(), Passphrase));
        Assert.True(BackupAutomation.CanBackUpOnExit(settings, Passphrase));
    }

    [Fact]
    public void ExitNoticeMessage_DescribesTheStoredProblem()
    {
        var settings = new WorkspaceSettings { BackupExitNotice = WorkspaceSettings.BackupExitNoPassphrase };
        var message = BackupAutomation.ExitNoticeMessage(settings, (_, english, _) => english);
        Assert.Contains("passphrase", message, StringComparison.OrdinalIgnoreCase);

        settings.BackupExitNotice = WorkspaceSettings.BackupExitFailed;
        settings.BackupExitError = "disk full";
        message = BackupAutomation.ExitNoticeMessage(
            settings,
            (_, english, _) => english.Replace("{reason}", settings.BackupExitError));
        Assert.Contains("disk full", message);
    }

    [Fact]
    public void ExitNotice_IsShownOnceOnNextLaunch()
    {
        var settings = new WorkspaceSettings { BackupExitNotice = WorkspaceSettings.BackupExitNoPassphrase };

        var first = BackupAutomation.ConsumeExitNotice(settings, (_, english, _) => english);
        Assert.False(string.IsNullOrWhiteSpace(first));
        Assert.Equal(string.Empty, settings.BackupExitNotice);
        Assert.Equal(string.Empty, settings.BackupExitError);

        var second = BackupAutomation.ConsumeExitNotice(settings, (_, english, _) => english);
        Assert.Equal(string.Empty, second);
    }

    [Fact]
    public void ExitNotice_WithNoNotice_ReturnsEmpty()
    {
        var settings = new WorkspaceSettings();

        Assert.Equal(string.Empty, BackupAutomation.ConsumeExitNotice(settings, (_, english, _) => english));
    }

    [Fact]
    public void SyncedPreferences_RoundTripKeepsTheSyncedValues()
    {
        var source = new WorkspaceSettings
        {
            DefaultFocusMinutes = 45,
            Theme = ThemeIds.Midnight,
            Language = Localization.LocaleRegistry.AutoCode,
            Cards = new List<CardPreference>
            {
                new() { Id = WorkspaceSettings.TasksCard, Visible = true },
                new() { Id = WorkspaceSettings.TimerCard, Visible = false },
            },
        };

        var target = new WorkspaceSettings();
        target.ApplySyncedPreferences(source.CreateSyncedPreferences());

        Assert.Equal(45, target.DefaultFocusMinutes);
        Assert.Equal(ThemeIds.Midnight, target.Theme);
        Assert.Equal(Localization.LocaleRegistry.AutoCode, target.Language);
        Assert.False(target.Cards.Single(card => card.Id == WorkspaceSettings.TimerCard).Visible);
    }

    [Fact]
    public void BackUpOnExit_DoesNothingWhenSwitchedOff()
    {
        var device = CreateDevice("a");
        InsertTask(device.Path, device.Key, "a1", "From A");
        var settings = new WorkspaceSettings { AutoBackupOnExit = false, BackupFolder = _sharedFolder };

        var result = BackupAutomation.BackUpOnExit(settings, Passphrase, device.Key, device.Path);

        Assert.Null(result);
        Assert.Equal(string.Empty, settings.BackupExitNotice);
        Assert.Null(settings.LastBackupUtc);
        Assert.False(File.Exists(Path.Combine(_sharedFolder, CloudBackup.ExitBackupFileName)));
    }

    [Fact]
    public void BackUpOnExit_WithNoFolder_StoresTheNoFolderNotice()
    {
        var device = CreateDevice("a");
        InsertTask(device.Path, device.Key, "a1", "From A");
        var settings = new WorkspaceSettings { AutoBackupOnExit = true };

        var result = BackupAutomation.BackUpOnExit(settings, Passphrase, device.Key, device.Path);

        Assert.Null(result);
        Assert.Equal(WorkspaceSettings.BackupExitNoFolder, settings.BackupExitNotice);
        Assert.Equal(string.Empty, settings.BackupExitError);
        Assert.Null(settings.LastBackupUtc);
    }

    [Fact]
    public void BackUpOnExit_WithNoSavedPassphrase_StoresTheNoPassphraseNotice()
    {
        var device = CreateDevice("a");
        InsertTask(device.Path, device.Key, "a1", "From A");
        var settings = new WorkspaceSettings { AutoBackupOnExit = true, BackupFolder = _sharedFolder };

        Assert.Null(BackupAutomation.BackUpOnExit(settings, null, device.Key, device.Path));
        Assert.Equal(WorkspaceSettings.BackupExitNoPassphrase, settings.BackupExitNotice);

        settings.BackupExitNotice = string.Empty;
        Assert.Null(BackupAutomation.BackUpOnExit(settings, string.Empty, device.Key, device.Path));
        Assert.Equal(WorkspaceSettings.BackupExitNoPassphrase, settings.BackupExitNotice);
        Assert.False(File.Exists(Path.Combine(_sharedFolder, CloudBackup.ExitBackupFileName)));
    }

    [Fact]
    public void BackUpOnExit_WithNoKey_StoresTheNoKeyNotice()
    {
        var device = CreateDevice("a");
        InsertTask(device.Path, device.Key, "a1", "From A");
        var settings = new WorkspaceSettings { AutoBackupOnExit = true, BackupFolder = _sharedFolder };

        var result = BackupAutomation.BackUpOnExit(settings, Passphrase, null, device.Path);

        Assert.Null(result);
        Assert.Equal(WorkspaceSettings.BackupExitNoKey, settings.BackupExitNotice);
        Assert.Null(settings.LastBackupUtc);
        Assert.False(File.Exists(Path.Combine(_sharedFolder, CloudBackup.ExitBackupFileName)));
    }

    [Fact]
    public void BackUpOnExit_WritesTheBackupAndClearsAnOlderNotice()
    {
        var device = CreateDevice("a");
        InsertTask(device.Path, device.Key, "a1", "From A");
        var settings = new WorkspaceSettings
        {
            AutoBackupOnExit = true,
            BackupFolder = _sharedFolder,
            BackupExitNotice = WorkspaceSettings.BackupExitFailed,
            BackupExitError = "old failure",
        };
        var before = DateTime.UtcNow;

        var result = BackupAutomation.BackUpOnExit(settings, Passphrase, device.Key, device.Path);

        Assert.NotNull(result);
        Assert.True(result!.Success, result.Error);
        Assert.True(File.Exists(Path.Combine(_sharedFolder, CloudBackup.ExitBackupFileName)));
        Assert.Equal(string.Empty, settings.BackupExitNotice);
        Assert.Equal(string.Empty, settings.BackupExitError);
        Assert.NotNull(settings.LastBackupUtc);
        Assert.True(settings.LastBackupUtc >= before);
    }

    [Fact]
    public void BackUpOnExit_DoesNotOverwriteTheSharedSyncFile()
    {
        var a = CreateDevice("a");
        InsertTask(a.Path, a.Key, "a1", "From A");
        Assert.True(CloudBackup.Sync(a.Path, a.Key, _sharedFolder, Passphrase).Success);
        var sharedPath = Path.Combine(_sharedFolder, CloudBackup.FileName);
        var before = File.ReadAllBytes(sharedPath);

        var b = CreateDevice("b");
        InsertTask(b.Path, b.Key, "b1", "From B");
        var settings = new WorkspaceSettings { AutoBackupOnExit = true, BackupFolder = _sharedFolder };

        var result = BackupAutomation.BackUpOnExit(settings, Passphrase, b.Key, b.Path);

        Assert.NotNull(result);
        Assert.True(result!.Success, result.Error);
        Assert.True(File.Exists(Path.Combine(_sharedFolder, CloudBackup.ExitBackupFileName)));
        Assert.Equal(before, File.ReadAllBytes(sharedPath));
    }

    [Fact]
    public void BackUpOnExit_WhenTheBackupFails_StoresTheFailureAndItsError()
    {
        var device = CreateDevice("a");
        var missingDatabase = Path.Combine(_root, "missing.db");
        var settings = new WorkspaceSettings { AutoBackupOnExit = true, BackupFolder = _sharedFolder };

        var result = BackupAutomation.BackUpOnExit(settings, Passphrase, device.Key, missingDatabase);

        Assert.NotNull(result);
        Assert.False(result!.Success);
        Assert.Equal(WorkspaceSettings.BackupExitFailed, settings.BackupExitNotice);
        Assert.False(string.IsNullOrWhiteSpace(settings.BackupExitError));
        Assert.Null(settings.LastBackupUtc);
    }

    [Theory]
    [InlineData(WorkspaceSettings.BackupExitNoFolder)]
    [InlineData(WorkspaceSettings.BackupExitNoPassphrase)]
    [InlineData(WorkspaceSettings.BackupExitNoKey)]
    public void BackUpOnExit_SkippedBackup_SavesAReason(string expectedNotice)
    {
        var device = CreateDevice("a");
        InsertTask(device.Path, device.Key, "a1", "From A");
        var settings = new WorkspaceSettings
        {
            AutoBackupOnExit = true,
            BackupFolder = expectedNotice == WorkspaceSettings.BackupExitNoFolder ? string.Empty : _sharedFolder,
        };
        var passphrase = expectedNotice == WorkspaceSettings.BackupExitNoPassphrase ? null : Passphrase;
        var key = expectedNotice == WorkspaceSettings.BackupExitNoKey ? null : device.Key;

        var result = BackupAutomation.BackUpOnExit(settings, passphrase, key, device.Path);

        Assert.Null(result);
        Assert.Equal(expectedNotice, settings.BackupExitNotice);
        var message = BackupAutomation.ExitNoticeMessage(settings, (_, english, _) => english);
        Assert.False(string.IsNullOrWhiteSpace(message));
    }

    [Fact]
    public void BackUpOnExit_FailedBackup_SavesTheErrorAsTheReason()
    {
        var device = CreateDevice("a");
        var missingDatabase = Path.Combine(_root, "missing.db");
        var settings = new WorkspaceSettings { AutoBackupOnExit = true, BackupFolder = _sharedFolder };

        var result = BackupAutomation.BackUpOnExit(settings, Passphrase, device.Key, missingDatabase);

        Assert.NotNull(result);
        Assert.False(result!.Success);
        Assert.Equal(WorkspaceSettings.BackupExitFailed, settings.BackupExitNotice);
        Assert.False(string.IsNullOrWhiteSpace(settings.BackupExitError));
        var message = BackupAutomation.ExitNoticeMessage(
            settings,
            (_, english, _) => english.Replace("{reason}", settings.BackupExitError));
        Assert.Contains(settings.BackupExitError, message);
    }

    [Fact]
    public void BackUpOnExit_Success_ClearsTheNoticeAndReason()
    {
        var device = CreateDevice("a");
        InsertTask(device.Path, device.Key, "a1", "From A");
        var settings = new WorkspaceSettings
        {
            AutoBackupOnExit = true,
            BackupFolder = _sharedFolder,
            BackupExitNotice = WorkspaceSettings.BackupExitFailed,
            BackupExitError = "old failure",
        };

        var result = BackupAutomation.BackUpOnExit(settings, Passphrase, device.Key, device.Path);

        Assert.NotNull(result);
        Assert.True(result!.Success, result.Error);
        Assert.Equal(string.Empty, settings.BackupExitNotice);
        Assert.Equal(string.Empty, settings.BackupExitError);
        Assert.Equal(string.Empty, BackupAutomation.ExitNoticeMessage(settings, (_, english, _) => english));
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
        SyncLog.CreateTableSql + ";";

    private static void InsertTask(string path, byte[] key, string id, string title)
    {
        using var connection = new SqliteConnection(
            DatabaseEncryption.ConnectionString(path, key, SqliteOpenMode.ReadWrite, pooling: false));
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            "INSERT INTO Tasks (Id, Title, IsCompleted, CreatedAt, Priority) VALUES ($id, $title, 0, '2026-01-01 10:00:00', 0);" +
            "INSERT INTO SyncLog (Entity, EntityId, UpdatedAt, Deleted) VALUES ('task', $id, 1000, 0);";
        command.Parameters.AddWithValue("$id", id);
        command.Parameters.AddWithValue("$title", title);
        command.ExecuteNonQuery();
    }

    private static void UpdateTask(string path, byte[] key, string id, string title, long logTicks)
    {
        using var connection = new SqliteConnection(
            DatabaseEncryption.ConnectionString(path, key, SqliteOpenMode.ReadWrite, pooling: false));
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            "UPDATE Tasks SET Title = $title WHERE Id = $id;" +
            "UPDATE SyncLog SET UpdatedAt = $ticks, Deleted = 0 WHERE Entity = 'task' AND EntityId = $id;";
        command.Parameters.AddWithValue("$id", id);
        command.Parameters.AddWithValue("$title", title);
        command.Parameters.AddWithValue("$ticks", logTicks);
        command.ExecuteNonQuery();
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
