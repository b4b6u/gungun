using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Gungun.Data;
using Gungun.Localization;
using Microsoft.Data.Sqlite;

namespace Gungun.Services.Backup;

internal static partial class CloudBackup
{
    /// <summary>
    /// Shared-folder sync. When the shared snapshot exists, its rows are merged into the local
    /// database and then the merged database is written back, so changes made on two devices meet
    /// in one encrypted file. With no shared snapshot yet this is a first backup.
    ///
    /// Conflicts are detected against the last synced copy in <c>SyncBase</c>, not by comparing
    /// device clocks. If both sides changed the same row, the row is left alone and recorded in
    /// <c>SyncConflicts</c> for the user to resolve in Settings. No snapshot is written while a
    /// conflict is open, so the other device's copy is not overwritten.
    /// </summary>
    internal static BackupResult Sync(string databasePath, byte[] localKey, string folder, string passphrase)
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

        var target = System.IO.Path.Combine(folder, FileName);
        var remotePath = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"gungun-sync-{Guid.NewGuid():n}.db");

        try
        {
            for (var attempt = 0; attempt < 3; attempt++)
            {
                var hadRemote = File.Exists(target);
                long remoteGeneration = 0;
                var conflicts = 0;

                if (hadRemote)
                {
                    var payload = File.ReadAllBytes(target);
                    if (!TryReadHeader(payload, out var header))
                    {
                        return BackupResult.Fail("That file is not a Gungun encrypted backup.");
                    }

                    remoteGeneration = header.Generation;
                    var derived = DeriveKey(passphrase, header.Salt, header.Iterations);
                    var derivedPassphrase = DatabaseEncryption.Passphrase(derived);
                    File.WriteAllBytes(remotePath, payload.AsSpan(header.HeaderBytes).ToArray());

                    if (!OpensAsWorkspace(remotePath, derivedPassphrase))
                    {
                        return BackupResult.Fail("The passphrase is wrong, or the backup file is damaged.");
                    }

                    conflicts += Merge(remotePath, derivedPassphrase, databasePath, localKey);
                    DeleteSidecars(remotePath);
                    AppLogger.Log("Shared-folder sync merged the shared snapshot.");
                }

                // Cloud clients leave conflict copies beside the shared file. Merge each one into
                // the local database and remove it so it cannot be merged twice.
                var conflictCopies = FindConflictCopies(folder).ToList();
                foreach (var copy in conflictCopies)
                {
                    var copyResult = MergeConflictCopy(copy, passphrase, databasePath, localKey, remotePath);
                    if (!copyResult.Success)
                    {
                        return copyResult;
                    }

                    conflicts += copyResult.Conflicts;
                    TryDelete(copy);
                }

                if (conflicts > 0)
                {
                    AppLogger.Log($"Shared-folder sync found {conflicts} conflict(s); waiting for the user to choose.");
                    return BackupResult.ConflictsFound(conflicts);
                }

                // Check the shared file did not change while this device was merging. A newer
                // generation means another device wrote first, so merge again before writing.
                if (File.Exists(target))
                {
                    if (!hadRemote)
                    {
                        continue;
                    }

                    var currentPayload = File.ReadAllBytes(target);
                    if (!TryReadHeader(currentPayload, out var currentHeader))
                    {
                        continue;
                    }

                    if (currentHeader.Generation != remoteGeneration)
                    {
                        AppLogger.Log("The shared snapshot changed during sync; retrying.");
                        continue;
                    }
                }
                else if (hadRemote)
                {
                    continue;
                }

                var written = WriteSnapshot(
                    databasePath,
                    localKey,
                    folder,
                    passphrase,
                    FileName,
                    remoteGeneration + 1);
                if (written.Success)
                {
                    SeedBaseFromLocal(databasePath, localKey);
                    PruneSyncLog(databasePath, localKey);
                }

                return written;
            }

            return BackupResult.Fail("The shared backup changed during sync. Run Sync now again.");
        }
        catch (Exception ex)
        {
            AppLogger.Log("Shared-folder sync failed", ex);
            return BackupResult.Fail(ex.Message);
        }
        finally
        {
            DeleteSidecars(remotePath);
        }
    }

    /// <summary>Tombstones older than this many days are dropped from SyncLog after a successful sync.</summary>
    internal const int TombstoneRetentionDays = 30;

    /// <summary>
    /// Removes old delete tombstones from the local change log. Called after a successful snapshot
    /// write, so the shared file still carried the tombstones one more time. A device that has not
    /// synced for longer than the retention period can bring a very old deleted row back; the
    /// working set stays small and the log no longer grows without bound.
    /// </summary>
    internal static int PruneSyncLog(string databasePath, byte[] localKey)
    {
        try
        {
            using var local = new SqliteConnection(DatabaseEncryption.ConnectionString(
                databasePath, localKey, SqliteOpenMode.ReadWriteCreate, pooling: false));
            local.Open();
            EnsureSyncTables(local);

            var cutoff = DateTime.UtcNow.AddDays(-TombstoneRetentionDays).Ticks;
            using var command = local.CreateCommand();
            command.CommandText = "DELETE FROM SyncLog WHERE Deleted = 1 AND UpdatedAt < $cutoff;";
            command.Parameters.AddWithValue("$cutoff", cutoff);
            var removed = command.ExecuteNonQuery();
            if (removed > 0)
            {
                AppLogger.Log($"Pruned {removed} old sync tombstone(s).");
            }

            return removed;
        }
        catch (Exception ex)
        {
            AppLogger.Log("Could not prune old sync tombstones", ex);
            return 0;
        }
    }

    /// <summary>Finds cloud conflict copies beside the shared snapshot, such as "gungun-backup (conflicted copy).gcbackup".</summary>
    private static IEnumerable<string> FindConflictCopies(string folder)
    {
        if (!System.IO.Directory.Exists(folder))
        {
            yield break;
        }

        foreach (var path in System.IO.Directory.EnumerateFiles(folder, "gungun-backup*.gcbackup"))
        {
            var name = System.IO.Path.GetFileName(path);
            if (string.Equals(name, FileName, StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, ExitBackupFileName, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            // Only cloud conflict copies carry a parenthesised suffix, such as
            // "gungun-backup (conflicted copy).gcbackup". Other files that merely
            // start with "gungun-backup" (for example a user's own backup) are left
            // alone.
            if (name.IndexOf('(') < 0 || name.IndexOf(')') < 0)
            {
                continue;
            }

            yield return path;
        }
    }

    /// <summary>Decrypts one conflict copy, merges its rows, and leaves the file in place on failure.</summary>
    private static BackupResult MergeConflictCopy(
        string copyPath,
        string passphrase,
        string databasePath,
        byte[] localKey,
        string tempPath)
    {
        try
        {
            var payload = File.ReadAllBytes(copyPath);
            if (!TryReadHeader(payload, out var header))
            {
                return BackupResult.Fail(
                    $"The conflict copy {System.IO.Path.GetFileName(copyPath)} is not a Gungun encrypted backup.");
            }

            var derived = DeriveKey(passphrase, header.Salt, header.Iterations);
            var derivedPassphrase = DatabaseEncryption.Passphrase(derived);
            File.WriteAllBytes(tempPath, payload.AsSpan(header.HeaderBytes).ToArray());
            if (!OpensAsWorkspace(tempPath, derivedPassphrase))
            {
                return BackupResult.Fail(
                    $"The conflict copy {System.IO.Path.GetFileName(copyPath)} could not be opened.");
            }

            var conflicts = Merge(tempPath, derivedPassphrase, databasePath, localKey);
            AppLogger.Log($"Shared-folder sync merged conflict copy {System.IO.Path.GetFileName(copyPath)}.");
            return new BackupResult(true, copyPath, null, conflicts);
        }
        catch (Exception ex)
        {
            AppLogger.Log(
                $"Shared-folder sync could not merge conflict copy {System.IO.Path.GetFileName(copyPath)}",
                ex);
            return BackupResult.Fail(ex.Message);
        }
        finally
        {
            DeleteSidecars(tempPath);
        }
    }

    /// <summary>One table's merge recipe: identity, its columns, and the fallback time columns.</summary>
    private sealed record MergeSpec(
        string Entity,
        string Table,
        string KeyColumn,
        string[] Columns,
        string[] TimeColumns,
        string[]? HashColumns = null,
        string? SummaryColumn = null,
        bool ColumnMerge = false);

    private static readonly MergeSpec[] MergeTables =
    {
        new(
            SyncLog.Task,
            "Tasks",
            "Id",
            new[]
            {
                "Id", "Title", "IsCompleted", "CreatedAt", "CompletedAt", "Deadline", "FocusMinutes",
                "FocusMinutesDone", "ReminderAt", "RRule", "SpawnedTaskId", "CategoryId", "Priority",
            },
            new[] { "CreatedAt", "CompletedAt" },
            SummaryColumn: "Title",
            ColumnMerge: true),
        new(
            SyncLog.Category,
            "Categories",
            "Id",
            new[] { "Id", "Name", "Colour", "Glyph", "CreatedAt" },
            new[] { "CreatedAt" },
            SummaryColumn: "Name"),
        new(
            SyncLog.Focus,
            "FocusSessions",
            "Id",
            new[] { "Id", "DurationMinutes", "CompletedAt" },
            new[] { "CompletedAt" },
            SummaryColumn: "DurationMinutes"),
        new(
            SyncLog.Journal,
            "Journal",
            "Day",
            new[] { "Day", "Text", "SavedAt" },
            new[] { "SavedAt" },
            SummaryColumn: "Text",
            ColumnMerge: true),
        new(
            SyncLog.Note,
            "Notes",
            "Id",
            new[] { "Id", "Content", "LastEdited" },
            new[] { "LastEdited" },
            SummaryColumn: "Content",
            ColumnMerge: true),
        new(
            SyncLog.Layout,
            "CardLayouts",
            "Id",
            new[] { "Id", "Height", "Width", "UpdatedAt" },
            new[] { "UpdatedAt" },
            SummaryColumn: "Id"),
        new(
            SyncLog.Preference,
            "Preferences",
            "Id",
            new[] { "Id", "Json", "UpdatedAt" },
            new[] { "UpdatedAt" },
            HashColumns: new[] { "Id", "Json" }),
    };

    /// <summary>
    /// Folds every table of the decrypted shared snapshot into the local database in one
    /// transaction. A row changed on only one side is taken from that side. A row changed on both
    /// sides is recorded as a conflict and left as the local copy.
    /// </summary>
    private static int Merge(string remotePath, string remotePassphrase, string localPath, byte[] localKey)
    {
        using var local = new SqliteConnection(DatabaseEncryption.ConnectionString(
            localPath, localKey, SqliteOpenMode.ReadWriteCreate, pooling: false));
        local.Open();

        EnsureSyncTables(local);

        using var remote = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = remotePath,
            Password = remotePassphrase,
            Mode = SqliteOpenMode.ReadWrite,
            Pooling = false,
            DefaultTimeout = 5,
        }.ToString());
        remote.Open();

        using var transaction = local.BeginTransaction();
        var conflicts = 0;
        foreach (var spec in MergeTables)
        {
            conflicts += MergeTable(local, remote, transaction, spec);
        }

        transaction.Commit();
        return conflicts;
    }

    private static void EnsureSyncTables(SqliteConnection connection)
    {
        using var ensure = connection.CreateCommand();
        ensure.CommandText =
            SyncLog.CreateTableSql + ";" +
            SyncLog.CreatePreferencesTableSql + ";" +
            SyncLog.CreateSyncBaseTableSql + ";" +
            SyncLog.CreateSyncBaseRowsTableSql + ";" +
            SyncLog.CreateSyncConflictsTableSql + ";";
        ensure.ExecuteNonQuery();
    }

    private static int MergeTable(
        SqliteConnection local,
        SqliteConnection remote,
        SqliteTransaction transaction,
        MergeSpec spec)
    {
        var localColumns = GetColumns(local, spec.Table, transaction);
        var remoteColumns = GetColumns(remote, spec.Table, null);
        if (localColumns.Count == 0 || remoteColumns.Count == 0)
        {
            return 0;
        }

        var columns = spec.Columns
            .Where(column => localColumns.Contains(column) && remoteColumns.Contains(column))
            .ToList();
        if (!columns.Contains(spec.KeyColumn))
        {
            return 0;
        }

        // The merge keys on the first column; the specs keep the key first.
        var keyIndex = columns.IndexOf(spec.KeyColumn);
        if (keyIndex != 0)
        {
            (columns[0], columns[keyIndex]) = (columns[keyIndex], columns[0]);
        }

        var hashColumns = spec.HashColumns?.Where(columns.Contains).ToList() ?? columns;
        var localRows = ReadRows(local, spec.Table, columns, transaction);
        var remoteRows = ReadRows(remote, spec.Table, columns, null);
        var localLog = ReadLog(local, spec.Entity, transaction);
        var remoteLog = ReadLog(remote, spec.Entity, null);
        var baseHashes = ReadBase(local, spec.Entity, transaction);
        if (spec.ColumnMerge)
        {
            return MergeColumnTable(
                local,
                transaction,
                spec,
                columns,
                hashColumns,
                localRows,
                remoteRows,
                localLog,
                remoteLog,
                baseHashes,
                ReadBaseRows(local, spec.Entity, transaction));
        }

        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        ids.UnionWith(localRows.Keys);
        ids.UnionWith(remoteRows.Keys);
        ids.UnionWith(localLog.Keys);
        ids.UnionWith(remoteLog.Keys);
        ids.UnionWith(baseHashes.Keys);

        var conflicts = 0;
        foreach (var id in ids.OrderBy(value => value, StringComparer.Ordinal))
        {
            var localState = StateFor(spec, columns, hashColumns, localRows, localLog, baseHashes, id);
            var remoteState = StateFor(spec, columns, hashColumns, remoteRows, remoteLog, baseHashes, id);

            if (localState.Absent && remoteState.Absent)
            {
                continue;
            }

            if (string.Equals(localState.Hash, remoteState.Hash, StringComparison.Ordinal))
            {
                continue;
            }

            var hasBase = baseHashes.TryGetValue(id, out var baseHash);
            if (hasBase && string.Equals(localState.Hash, baseHash, StringComparison.Ordinal))
            {
                // Only the remote side changed since the last sync.
                ApplyRemote(local, transaction, spec, columns, id, remoteState, remoteLog);
                continue;
            }

            if (hasBase && string.Equals(remoteState.Hash, baseHash, StringComparison.Ordinal))
            {
                // Only the local side changed; the snapshot write at the end carries it.
                continue;
            }

            if (!hasBase)
            {
                if (localState.Absent)
                {
                    ApplyRemote(local, transaction, spec, columns, id, remoteState, remoteLog);
                    continue;
                }

                if (remoteState.Absent)
                {
                    continue;
                }
            }

            // Both sides changed the same row, or both have different copies with no common base.
            RecordConflict(local, transaction, spec, columns, id, localState, remoteState);
            conflicts++;
        }

        return conflicts;
    }

    /// <summary>
    /// Merges a row one column at a time for tables where two devices often edit different fields.
    /// A column changed on only one side is taken from that side. A column changed on both sides
    /// keeps the local value and records a conflict for the row. Deletes still use the row-level
    /// rules so a delete and an edit wait for the user.
    /// </summary>
    private static int MergeColumnTable(
        SqliteConnection local,
        SqliteTransaction transaction,
        MergeSpec spec,
        List<string> columns,
        List<string> hashColumns,
        Dictionary<string, object?[]> localRows,
        Dictionary<string, object?[]> remoteRows,
        Dictionary<string, (long UpdatedAt, bool Deleted)> localLog,
        Dictionary<string, (long UpdatedAt, bool Deleted)> remoteLog,
        Dictionary<string, string> baseHashes,
        Dictionary<string, string> baseRows)
    {
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        ids.UnionWith(localRows.Keys);
        ids.UnionWith(remoteRows.Keys);
        ids.UnionWith(localLog.Keys);
        ids.UnionWith(remoteLog.Keys);
        ids.UnionWith(baseHashes.Keys);
        ids.UnionWith(baseRows.Keys);

        var conflicts = 0;
        foreach (var id in ids.OrderBy(value => value, StringComparer.Ordinal))
        {
            var localState = StateFor(spec, columns, hashColumns, localRows, localLog, baseHashes, id);
            var remoteState = StateFor(spec, columns, hashColumns, remoteRows, remoteLog, baseHashes, id);

            if (localState.Absent && remoteState.Absent)
            {
                continue;
            }

            if (string.Equals(localState.Hash, remoteState.Hash, StringComparison.Ordinal))
            {
                continue;
            }

            if (localState.Absent)
            {
                ApplyRemote(local, transaction, spec, columns, id, remoteState, remoteLog);
                continue;
            }

            if (remoteState.Absent)
            {
                continue;
            }

            if (localState.Deleted || remoteState.Deleted)
            {
                var hasBase = baseHashes.TryGetValue(id, out var baseHash);
                if (hasBase && string.Equals(localState.Hash, baseHash, StringComparison.Ordinal))
                {
                    ApplyRemote(local, transaction, spec, columns, id, remoteState, remoteLog);
                    continue;
                }

                if (hasBase && string.Equals(remoteState.Hash, baseHash, StringComparison.Ordinal))
                {
                    continue;
                }

                RecordConflict(local, transaction, spec, columns, id, localState, remoteState);
                conflicts++;
                continue;
            }

            // Without a stored base row (an older database), fall back to the whole-row rules so
            // the first sync after an upgrade cannot invent a conflict.
            if (!baseRows.TryGetValue(id, out var baseJson))
            {
                var hasBase = baseHashes.TryGetValue(id, out var baseHash);
                if (hasBase && string.Equals(localState.Hash, baseHash, StringComparison.Ordinal))
                {
                    ApplyRemote(local, transaction, spec, columns, id, remoteState, remoteLog);
                    continue;
                }

                if (hasBase && string.Equals(remoteState.Hash, baseHash, StringComparison.Ordinal))
                {
                    continue;
                }

                RecordConflict(local, transaction, spec, columns, id, localState, remoteState);
                conflicts++;
                continue;
            }

            var localRow = localState.Row!;
            var remoteRow = remoteState.Row!;
            var baseRow = DeserializeRow(columns, baseJson);
            var merged = (object?[])localRow.Clone();
            var changed = false;
            var columnConflicts = new List<string>();

            for (var i = 1; i < columns.Count; i++)
            {
                var localValue = localRow[i];
                var remoteValue = remoteRow[i];
                if (ValuesEqual(localValue, remoteValue))
                {
                    continue;
                }

                var baseValue = i < baseRow.Length ? baseRow[i] : null;
                if (ValuesEqual(localValue, baseValue))
                {
                    merged[i] = remoteValue;
                    changed = true;
                }
                else if (ValuesEqual(remoteValue, baseValue))
                {
                    // Only the local side changed this column.
                }
                else
                {
                    columnConflicts.Add(columns[i]);
                }
            }

            if (columnConflicts.Count > 0)
            {
                if (changed)
                {
                    UpdateRow(local, transaction, spec.Table, columns, spec.KeyColumn, localRow[0], merged);
                    UpsertLog(local, transaction, spec.Entity, id, DateTime.UtcNow.Ticks, deleted: false);
                }

                var mergedState = new RowState(
                    false,
                    false,
                    HashRow(spec, columns, hashColumns, merged),
                    merged,
                    SummaryFor(spec, columns, merged));
                RecordConflict(
                    local,
                    transaction,
                    spec,
                    columns,
                    id,
                    mergedState,
                    remoteState,
                    ColumnSummary(columns, merged, columnConflicts),
                    ColumnSummary(columns, remoteRow, columnConflicts));
                conflicts++;
                continue;
            }

            if (changed)
            {
                UpdateRow(local, transaction, spec.Table, columns, spec.KeyColumn, localRow[0], merged);
                UpsertLog(local, transaction, spec.Entity, id, DateTime.UtcNow.Ticks, deleted: false);
            }
        }

        return conflicts;
    }

    private static bool ValuesEqual(object? left, object? right)
    {
        if (left is null && right is null)
        {
            return true;
        }

        if (left is null || right is null)
        {
            return false;
        }

        if (left is byte[] leftBytes && right is byte[] rightBytes)
        {
            return leftBytes.AsSpan().SequenceEqual(rightBytes);
        }

        if (IsNumber(left) && IsNumber(right))
        {
            return Convert.ToDouble(left, CultureInfo.InvariantCulture)
                == Convert.ToDouble(right, CultureInfo.InvariantCulture);
        }

        return string.Equals(
            Convert.ToString(left, CultureInfo.InvariantCulture),
            Convert.ToString(right, CultureInfo.InvariantCulture),
            StringComparison.Ordinal);
    }

    private static bool IsNumber(object value) =>
        value is byte or sbyte or short or ushort or int or uint or long or ulong or float or double or decimal;

    private static readonly Dictionary<string, (string Key, string English)> ColumnLabels = new(StringComparer.Ordinal)
    {
        ["Title"] = ("settingswindow.sync-column-title", "Title"),
        ["IsCompleted"] = ("settingswindow.sync-column-is-completed", "Completed"),
        ["CreatedAt"] = ("settingswindow.sync-column-created-at", "Created"),
        ["CompletedAt"] = ("settingswindow.sync-column-completed-at", "Completed at"),
        ["Deadline"] = ("settingswindow.sync-column-deadline", "Deadline"),
        ["FocusMinutes"] = ("settingswindow.sync-column-focus-minutes", "Focus minutes"),
        ["FocusMinutesDone"] = ("settingswindow.sync-column-focus-minutes-done", "Focus minutes done"),
        ["ReminderAt"] = ("settingswindow.sync-column-reminder-at", "Reminder"),
        ["RRule"] = ("settingswindow.sync-column-rrule", "Repeat"),
        ["SpawnedTaskId"] = ("settingswindow.sync-column-spawned-task-id", "Spawned task"),
        ["CategoryId"] = ("settingswindow.sync-column-category-id", "Category"),
        ["Priority"] = ("settingswindow.sync-column-priority", "Priority"),
        ["Text"] = ("settingswindow.sync-column-text", "Text"),
        ["SavedAt"] = ("settingswindow.sync-column-saved-at", "Saved"),
        ["Content"] = ("settingswindow.sync-column-content", "Content"),
        ["LastEdited"] = ("settingswindow.sync-column-last-edited", "Last edited"),
    };

    /// <summary>
    /// Replaces the raw column names in a stored conflict summary with the active language's
    /// labels. The stored summary stays language-neutral so an older conflict also follows a
    /// language change.
    /// </summary>
    internal static string LocalizeColumnSummary(string summary)
    {
        if (string.IsNullOrEmpty(summary))
        {
            return summary;
        }

        var parts = summary.Split(" · ");
        for (var i = 0; i < parts.Length; i++)
        {
            var separator = parts[i].IndexOf(": ", StringComparison.Ordinal);
            if (separator <= 0)
            {
                continue;
            }

            var column = parts[i][..separator];
            if (ColumnLabels.TryGetValue(column, out var label))
            {
                parts[i] = $"{Strings.Get(label.Key, label.English)}{parts[i][separator..]}";
            }
        }

        return string.Join(" · ", parts);
    }

    private static string ColumnSummary(List<string> columns, object?[] row, List<string> conflictColumns)
    {
        var parts = new List<string>();
        foreach (var column in conflictColumns)
        {
            var index = columns.IndexOf(column);
            var value = index >= 0 && index < row.Length ? row[index] : null;
            var text = value is null ? "—" : Convert.ToString(value, CultureInfo.InvariantCulture) ?? "—";
            text = text.Replace('\r', ' ').Replace('\n', ' ').Trim();
            if (text.Length > 40)
            {
                text = text[..39] + "…";
            }

            parts.Add($"{column}: {text}");
        }

        var summary = string.Join(" · ", parts);
        return summary.Length <= 120 ? summary : summary[..119] + "…";
    }

    private sealed record RowState(
        bool Absent,
        bool Deleted,
        string Hash,
        object?[]? Row,
        string Summary);

    private static RowState StateFor(
        MergeSpec spec,
        List<string> columns,
        List<string> hashColumns,
        Dictionary<string, object?[]> rows,
        Dictionary<string, (long UpdatedAt, bool Deleted)> log,
        Dictionary<string, string> baseHashes,
        string id)
    {
        if (rows.TryGetValue(id, out var row))
        {
            return new RowState(
                false,
                false,
                HashRow(spec, columns, hashColumns, row),
                row,
                SummaryFor(spec, columns, row));
        }

        if (log.TryGetValue(id, out var stamp) && stamp.Deleted)
        {
            return new RowState(false, true, HashDeleted(spec.Entity, id), null, string.Empty);
        }

        if (baseHashes.ContainsKey(id))
        {
            return new RowState(false, true, HashDeleted(spec.Entity, id), null, string.Empty);
        }

        return new RowState(true, false, string.Empty, null, string.Empty);
    }

    private static void ApplyRemote(
        SqliteConnection local,
        SqliteTransaction transaction,
        MergeSpec spec,
        List<string> columns,
        string id,
        RowState remoteState,
        Dictionary<string, (long UpdatedAt, bool Deleted)> remoteLog)
    {
        var remoteTime = remoteLog.TryGetValue(id, out var stamp)
            ? stamp.UpdatedAt
            : DateTime.UtcNow.Ticks;

        if (remoteState.Deleted)
        {
            DeleteRowByKey(local, transaction, spec.Table, spec.KeyColumn, id);
            UpsertLog(local, transaction, spec.Entity, id, remoteTime, deleted: true);
            return;
        }

        if (remoteState.Row is null)
        {
            return;
        }

        var existing = ReadRowByKey(local, transaction, spec.Table, columns, spec.KeyColumn, id);
        if (existing is null)
        {
            InsertRow(local, transaction, spec.Table, columns, remoteState.Row);
        }
        else
        {
            UpdateRow(local, transaction, spec.Table, columns, spec.KeyColumn, existing[0], remoteState.Row);
        }

        UpsertLog(local, transaction, spec.Entity, id, remoteTime, deleted: false);
    }

    private static void RecordConflict(
        SqliteConnection local,
        SqliteTransaction transaction,
        MergeSpec spec,
        List<string> columns,
        string id,
        RowState localState,
        RowState remoteState,
        string? localSummary = null,
        string? remoteSummary = null)
    {
        var localJson = localState.Deleted ? "{\"deleted\":true}" : SerializeRow(columns, localState.Row);
        var remoteJson = remoteState.Deleted ? "{\"deleted\":true}" : SerializeRow(columns, remoteState.Row);

        using var command = local.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            "INSERT INTO SyncConflicts (Entity, EntityId, LocalSummary, RemoteSummary, LocalDeleted, RemoteDeleted, " +
            "LocalJson, RemoteJson, RemoteHash, CreatedAt) " +
            "VALUES ($entity, $id, $localSummary, $remoteSummary, $localDeleted, $remoteDeleted, " +
            "$localJson, $remoteJson, $remoteHash, $created) " +
            "ON CONFLICT(Entity, EntityId) DO UPDATE SET " +
            "LocalSummary = excluded.LocalSummary, RemoteSummary = excluded.RemoteSummary, " +
            "LocalDeleted = excluded.LocalDeleted, RemoteDeleted = excluded.RemoteDeleted, " +
            "LocalJson = excluded.LocalJson, RemoteJson = excluded.RemoteJson, " +
            "RemoteHash = excluded.RemoteHash, CreatedAt = excluded.CreatedAt;";
        command.Parameters.AddWithValue("$entity", spec.Entity);
        command.Parameters.AddWithValue("$id", id.ToLowerInvariant());
        command.Parameters.AddWithValue("$localSummary", localSummary ?? localState.Summary);
        command.Parameters.AddWithValue("$remoteSummary", remoteSummary ?? remoteState.Summary);
        command.Parameters.AddWithValue("$localDeleted", localState.Deleted ? 1 : 0);
        command.Parameters.AddWithValue("$remoteDeleted", remoteState.Deleted ? 1 : 0);
        command.Parameters.AddWithValue("$localJson", localJson);
        command.Parameters.AddWithValue("$remoteJson", remoteJson);
        command.Parameters.AddWithValue("$remoteHash", remoteState.Hash);
        command.Parameters.AddWithValue("$created", DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture));
        command.ExecuteNonQuery();
    }

    /// <summary>One unresolved conflict, ready for the Settings screen.</summary>
    internal sealed record SyncConflict(
        long Id,
        string Entity,
        string EntityId,
        string LocalSummary,
        string RemoteSummary,
        bool LocalDeleted,
        bool RemoteDeleted);

    /// <summary>Reads the conflicts left by the last sync.</summary>
    internal static IReadOnlyList<SyncConflict> GetConflicts(string databasePath, byte[] localKey)
    {
        var conflicts = new List<SyncConflict>();
        try
        {
            using var local = new SqliteConnection(DatabaseEncryption.ConnectionString(
                databasePath, localKey, SqliteOpenMode.ReadWriteCreate, pooling: false));
            local.Open();
            EnsureSyncTables(local);

            using var command = local.CreateCommand();
            command.CommandText =
                "SELECT Id, Entity, EntityId, LocalSummary, RemoteSummary, LocalDeleted, RemoteDeleted " +
                "FROM SyncConflicts ORDER BY Id;";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                conflicts.Add(new SyncConflict(
                    reader.GetInt64(0),
                    reader.GetString(1),
                    reader.GetString(2),
                    reader.GetString(3),
                    reader.GetString(4),
                    reader.GetInt64(5) != 0,
                    reader.GetInt64(6) != 0));
            }
        }
        catch (Exception ex)
        {
            AppLogger.Log("Sync conflicts could not be read", ex);
        }

        return conflicts;
    }

    /// <summary>
    /// Resolves one conflict. Keeping this PC sets the base to the remote copy so the next sync
    /// writes the local copy. Using the other device applies the remote copy locally and sets the
    /// base to it, so the next sync sees both sides agree.
    /// </summary>
    internal static bool ResolveConflict(string databasePath, byte[] localKey, long conflictId, bool keepLocal)
    {
        try
        {
            using var local = new SqliteConnection(DatabaseEncryption.ConnectionString(
                databasePath, localKey, SqliteOpenMode.ReadWriteCreate, pooling: false));
            local.Open();
            EnsureSyncTables(local);

            using var transaction = local.BeginTransaction();
            string entity;
            string entityId;
            string remoteJson;
            string remoteHash;
            bool localDeleted;
            bool remoteDeleted;

            using (var read = local.CreateCommand())
            {
                read.Transaction = transaction;
                read.CommandText =
                    "SELECT Entity, EntityId, LocalDeleted, RemoteDeleted, RemoteJson, RemoteHash " +
                    "FROM SyncConflicts WHERE Id = $id;";
                read.Parameters.AddWithValue("$id", conflictId);
                using var reader = read.ExecuteReader();
                if (!reader.Read())
                {
                    return false;
                }

                entity = reader.GetString(0);
                entityId = reader.GetString(1);
                localDeleted = reader.GetInt64(2) != 0;
                remoteDeleted = reader.GetInt64(3) != 0;
                remoteJson = reader.GetString(4);
                remoteHash = reader.GetString(5);
            }

            var spec = MergeTables.FirstOrDefault(item => string.Equals(item.Entity, entity, StringComparison.Ordinal));
            if (spec is null)
            {
                return false;
            }

            var tableColumns = GetColumns(local, spec.Table, transaction);
            var columns = spec.Columns.Where(tableColumns.Contains).ToList();
            if (!columns.Contains(spec.KeyColumn))
            {
                return false;
            }

            var keyIndex = columns.IndexOf(spec.KeyColumn);
            if (keyIndex != 0)
            {
                (columns[0], columns[keyIndex]) = (columns[keyIndex], columns[0]);
            }

            if (keepLocal)
            {
                UpsertBase(local, transaction, entity, entityId, remoteHash);
                if (remoteDeleted)
                {
                    DeleteBaseRow(local, transaction, entity, entityId);
                }
                else
                {
                    UpsertBaseRow(local, transaction, entity, entityId, remoteJson);
                }

                UpsertLog(local, transaction, entity, entityId, DateTime.UtcNow.Ticks, localDeleted);
            }
            else
            {
                if (remoteDeleted)
                {
                    DeleteRowByKey(local, transaction, spec.Table, spec.KeyColumn, entityId);
                    UpsertLog(local, transaction, entity, entityId, DateTime.UtcNow.Ticks, deleted: true);
                }
                else
                {
                    var remoteRow = DeserializeRow(columns, remoteJson);
                    var existing = ReadRowByKey(local, transaction, spec.Table, columns, spec.KeyColumn, entityId);
                    var row = remoteRow;
                    if (existing is not null && spec.ColumnMerge && !localDeleted)
                    {
                        var baseRows = ReadBaseRows(local, entity, transaction);
                        if (baseRows.TryGetValue(entityId, out var baseJson))
                        {
                            var baseRow = DeserializeRow(columns, baseJson);
                            row = MergeColumnResolution(columns, existing, remoteRow, baseRow);
                        }
                    }

                    if (existing is null)
                    {
                        InsertRow(local, transaction, spec.Table, columns, row);
                    }
                    else
                    {
                        UpdateRow(local, transaction, spec.Table, columns, spec.KeyColumn, existing[0], row);
                    }

                    UpsertLog(local, transaction, entity, entityId, DateTime.UtcNow.Ticks, deleted: false);
                }

                UpsertBase(local, transaction, entity, entityId, remoteHash);
                if (remoteDeleted)
                {
                    DeleteBaseRow(local, transaction, entity, entityId);
                }
                else
                {
                    UpsertBaseRow(local, transaction, entity, entityId, remoteJson);
                }
            }

            using (var delete = local.CreateCommand())
            {
                delete.Transaction = transaction;
                delete.CommandText = "DELETE FROM SyncConflicts WHERE Id = $id;";
                delete.Parameters.AddWithValue("$id", conflictId);
                delete.ExecuteNonQuery();
            }

            transaction.Commit();
            return true;
        }
        catch (Exception ex)
        {
            AppLogger.Log("Sync conflict could not be resolved", ex);
            return false;
        }
    }

    /// <summary>
    /// Builds the local row after the user chooses the other device for a column conflict.
    /// Conflicting columns take the remote value. Columns only this PC changed keep the local
    /// value, so a choice on one field does not discard unrelated local edits.
    /// </summary>
    private static object?[] MergeColumnResolution(
        List<string> columns,
        object?[] localRow,
        object?[] remoteRow,
        object?[] baseRow)
    {
        var merged = (object?[])localRow.Clone();
        for (var i = 1; i < columns.Count; i++)
        {
            var localValue = localRow[i];
            var remoteValue = remoteRow[i];
            if (ValuesEqual(localValue, remoteValue))
            {
                continue;
            }

            var baseValue = i < baseRow.Length ? baseRow[i] : null;
            if (ValuesEqual(remoteValue, baseValue))
            {
                // Only this PC changed this column. Keep the local value.
                continue;
            }

            // The other device changed this column, alone or on both sides.
            merged[i] = remoteValue;
        }

        return merged;
    }

    private static object?[] DeserializeRow(List<string> columns, string json)
    {
        var values = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind == JsonValueKind.Object)
            {
                foreach (var property in document.RootElement.EnumerateObject())
                {
                    values[property.Name] = property.Value.Clone();
                }
            }
        }
        catch (JsonException)
        {
            // A malformed conflict payload leaves the row empty rather than crashing the window.
        }

        var row = new object?[columns.Count];
        for (var i = 0; i < columns.Count; i++)
        {
            if (!values.TryGetValue(columns[i], out var element))
            {
                row[i] = null;
                continue;
            }

            row[i] = element.ValueKind switch
            {
                JsonValueKind.Null => null,
                JsonValueKind.Number => element.TryGetInt64(out var integer) ? integer : element.GetDouble(),
                JsonValueKind.True => 1L,
                JsonValueKind.False => 0L,
                _ => element.GetString(),
            };
        }

        return row;
    }

    private static string SerializeRow(List<string> columns, object?[]? row)
    {
        if (row is null)
        {
            return "{\"deleted\":true}";
        }

        var values = new Dictionary<string, object?>(StringComparer.Ordinal);
        for (var i = 0; i < columns.Count && i < row.Length; i++)
        {
            values[columns[i]] = row[i];
        }

        return JsonSerializer.Serialize(values);
    }

    private static string SummaryFor(MergeSpec spec, List<string> columns, object?[] row)
    {
        if (string.IsNullOrEmpty(spec.SummaryColumn))
        {
            return string.Empty;
        }

        var index = columns.IndexOf(spec.SummaryColumn);
        if (index < 0 || index >= row.Length)
        {
            return string.Empty;
        }

        var text = Convert.ToString(row[index], CultureInfo.InvariantCulture) ?? string.Empty;
        if (spec.Entity == SyncLog.Focus && !string.IsNullOrEmpty(text))
        {
            text += " min";
        }

        text = text.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return text.Length <= 80 ? text : text[..79] + "…";
    }

    private static string HashRow(MergeSpec spec, List<string> columns, List<string> hashColumns, object?[] row)
    {
        var builder = new StringBuilder();
        builder.Append(spec.Entity).Append('\u001f').Append(KeyOf(row[0]));
        foreach (var column in hashColumns)
        {
            var index = columns.IndexOf(column);
            builder.Append('\u001e').Append(column).Append('=');
            var value = index >= 0 && index < row.Length ? row[index] : null;
            builder.Append(value is null ? "\u0000" : Convert.ToString(value, CultureInfo.InvariantCulture));
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(builder.ToString())));
    }

    private static string HashDeleted(string entity, string id) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            entity + "\u001f" + id.ToLowerInvariant() + "\u001fdeleted")));

    /// <summary>After a snapshot is written, the shared copy equals the local copy; record that as the base.</summary>
    private static void SeedBaseFromLocal(string databasePath, byte[] localKey)
    {
        using var local = new SqliteConnection(DatabaseEncryption.ConnectionString(
            databasePath, localKey, SqliteOpenMode.ReadWriteCreate, pooling: false));
        local.Open();
        EnsureSyncTables(local);

        using var transaction = local.BeginTransaction();
        using (var clear = local.CreateCommand())
        {
            clear.Transaction = transaction;
            clear.CommandText = "DELETE FROM SyncBase; DELETE FROM SyncBaseRows;";
            clear.ExecuteNonQuery();
        }

        foreach (var spec in MergeTables)
        {
            var tableColumns = GetColumns(local, spec.Table, transaction);
            if (tableColumns.Count == 0)
            {
                continue;
            }

            var columns = spec.Columns.Where(tableColumns.Contains).ToList();
            if (!columns.Contains(spec.KeyColumn))
            {
                continue;
            }

            var keyIndex = columns.IndexOf(spec.KeyColumn);
            if (keyIndex != 0)
            {
                (columns[0], columns[keyIndex]) = (columns[keyIndex], columns[0]);
            }

            var hashColumns = spec.HashColumns?.Where(columns.Contains).ToList() ?? columns;
            var rows = ReadRows(local, spec.Table, columns, transaction);
            var log = ReadLog(local, spec.Entity, transaction);

            foreach (var pair in rows)
            {
                UpsertBase(local, transaction, spec.Entity, pair.Key, HashRow(spec, columns, hashColumns, pair.Value));
                UpsertBaseRow(local, transaction, spec.Entity, pair.Key, SerializeRow(columns, pair.Value));
            }

            foreach (var pair in log)
            {
                if (pair.Value.Deleted && !rows.ContainsKey(pair.Key))
                {
                    UpsertBase(local, transaction, spec.Entity, pair.Key, HashDeleted(spec.Entity, pair.Key));
                }
            }
        }

        transaction.Commit();
    }

    private static Dictionary<string, object?[]> ReadRows(
        SqliteConnection connection,
        string table,
        List<string> columns,
        SqliteTransaction? transaction)
    {
        var rows = new Dictionary<string, object?[]>(StringComparer.OrdinalIgnoreCase);
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            $"SELECT {string.Join(", ", columns.Select(Quote))} FROM {Quote(table)};";

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var values = new object?[columns.Count];
            for (var i = 0; i < columns.Count; i++)
            {
                values[i] = reader.IsDBNull(i) ? null : reader.GetValue(i);
            }

            rows[KeyOf(values[0])] = values;
        }

        return rows;
    }

    private static object?[]? ReadRowByKey(
        SqliteConnection connection,
        SqliteTransaction? transaction,
        string table,
        List<string> columns,
        string keyColumn,
        string id)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            $"SELECT {string.Join(", ", columns.Select(Quote))} FROM {Quote(table)} " +
            $"WHERE {Quote(keyColumn)} = $key COLLATE NOCASE LIMIT 1;";
        command.Parameters.AddWithValue("$key", id);

        using var reader = command.ExecuteReader();
        if (!reader.Read())
        {
            return null;
        }

        var values = new object?[columns.Count];
        for (var i = 0; i < columns.Count; i++)
        {
            values[i] = reader.IsDBNull(i) ? null : reader.GetValue(i);
        }

        return values;
    }

    private static Dictionary<string, (long UpdatedAt, bool Deleted)> ReadLog(
        SqliteConnection connection,
        string entity,
        SqliteTransaction? transaction)
    {
        var entries = new Dictionary<string, (long UpdatedAt, bool Deleted)>(StringComparer.OrdinalIgnoreCase);
        if (!TableExists(connection, "SyncLog", transaction))
        {
            return entries;
        }

        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT EntityId, UpdatedAt, Deleted FROM SyncLog WHERE Entity = $entity;";
        command.Parameters.AddWithValue("$entity", entity);

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            if (reader.IsDBNull(0))
            {
                continue;
            }

            var id = reader.GetString(0).ToLowerInvariant();
            var updated = Convert.ToInt64(reader.GetValue(1), CultureInfo.InvariantCulture);
            var deleted = Convert.ToInt64(reader.GetValue(2), CultureInfo.InvariantCulture) != 0;
            if (!entries.TryGetValue(id, out var existing) || updated >= existing.UpdatedAt)
            {
                entries[id] = (updated, deleted);
            }
        }

        return entries;
    }

    private static Dictionary<string, string> ReadBase(
        SqliteConnection connection,
        string entity,
        SqliteTransaction? transaction)
    {
        var entries = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!TableExists(connection, "SyncBase", transaction))
        {
            return entries;
        }

        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT EntityId, Hash FROM SyncBase WHERE Entity = $entity;";
        command.Parameters.AddWithValue("$entity", entity);

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            if (!reader.IsDBNull(0) && !reader.IsDBNull(1))
            {
                entries[reader.GetString(0).ToLowerInvariant()] = reader.GetString(1);
            }
        }

        return entries;
    }

    private static Dictionary<string, string> ReadBaseRows(
        SqliteConnection connection,
        string entity,
        SqliteTransaction? transaction)
    {
        var entries = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!TableExists(connection, "SyncBaseRows", transaction))
        {
            return entries;
        }

        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT EntityId, Json FROM SyncBaseRows WHERE Entity = $entity;";
        command.Parameters.AddWithValue("$entity", entity);

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            if (!reader.IsDBNull(0) && !reader.IsDBNull(1))
            {
                entries[reader.GetString(0).ToLowerInvariant()] = reader.GetString(1);
            }
        }

        return entries;
    }

    private static void UpsertBaseRow(
        SqliteConnection connection,
        SqliteTransaction transaction,
        string entity,
        string id,
        string json)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            "INSERT INTO SyncBaseRows (Entity, EntityId, Json) VALUES ($entity, $id, $json) " +
            "ON CONFLICT(Entity, EntityId) DO UPDATE SET Json = excluded.Json;";
        command.Parameters.AddWithValue("$entity", entity);
        command.Parameters.AddWithValue("$id", id.ToLowerInvariant());
        command.Parameters.AddWithValue("$json", json);
        command.ExecuteNonQuery();
    }

    private static void DeleteBaseRow(
        SqliteConnection connection,
        SqliteTransaction transaction,
        string entity,
        string id)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "DELETE FROM SyncBaseRows WHERE Entity = $entity AND EntityId = $id;";
        command.Parameters.AddWithValue("$entity", entity);
        command.Parameters.AddWithValue("$id", id.ToLowerInvariant());
        command.ExecuteNonQuery();
    }

    private static void UpsertBase(
        SqliteConnection connection,
        SqliteTransaction transaction,
        string entity,
        string id,
        string hash)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            "INSERT INTO SyncBase (Entity, EntityId, Hash) VALUES ($entity, $id, $hash) " +
            "ON CONFLICT(Entity, EntityId) DO UPDATE SET Hash = excluded.Hash;";
        command.Parameters.AddWithValue("$entity", entity);
        command.Parameters.AddWithValue("$id", id.ToLowerInvariant());
        command.Parameters.AddWithValue("$hash", hash);
        command.ExecuteNonQuery();
    }

    private static void InsertRow(
        SqliteConnection connection,
        SqliteTransaction transaction,
        string table,
        List<string> columns,
        object?[] row)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        var names = columns.Select(Quote);
        var parameters = columns.Select((_, index) => "$v" + index);
        command.CommandText =
            $"INSERT OR REPLACE INTO {Quote(table)} ({string.Join(", ", names)}) " +
            $"VALUES ({string.Join(", ", parameters)});";
        for (var i = 0; i < columns.Count; i++)
        {
            command.Parameters.AddWithValue("$v" + i, row[i] ?? DBNull.Value);
        }

        command.ExecuteNonQuery();
    }

    private static void UpdateRow(
        SqliteConnection connection,
        SqliteTransaction transaction,
        string table,
        List<string> columns,
        string keyColumn,
        object? localKeyValue,
        object?[] row)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        var sets = new List<string>();
        for (var i = 1; i < columns.Count; i++)
        {
            sets.Add($"{Quote(columns[i])} = $v{i}");
            command.Parameters.AddWithValue("$v" + i, row[i] ?? DBNull.Value);
        }

        command.CommandText =
            $"UPDATE {Quote(table)} SET {string.Join(", ", sets)} WHERE {Quote(keyColumn)} = $key;";
        command.Parameters.AddWithValue("$key", localKeyValue ?? DBNull.Value);
        command.ExecuteNonQuery();
    }

    private static void DeleteRowByKey(
        SqliteConnection connection,
        SqliteTransaction transaction,
        string table,
        string keyColumn,
        string id)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            $"DELETE FROM {Quote(table)} WHERE {Quote(keyColumn)} = $key COLLATE NOCASE;";
        command.Parameters.AddWithValue("$key", id);
        command.ExecuteNonQuery();
    }

    private static void UpsertLog(
        SqliteConnection connection,
        SqliteTransaction transaction,
        string entity,
        string id,
        long updatedAt,
        bool deleted)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            "INSERT INTO SyncLog (Entity, EntityId, UpdatedAt, Deleted) VALUES ($entity, $id, $updated, $deleted) " +
            "ON CONFLICT(Entity, EntityId) DO UPDATE SET UpdatedAt = excluded.UpdatedAt, Deleted = excluded.Deleted;";
        command.Parameters.AddWithValue("$entity", entity);
        command.Parameters.AddWithValue("$id", id.ToLowerInvariant());
        command.Parameters.AddWithValue("$updated", updatedAt);
        command.Parameters.AddWithValue("$deleted", deleted ? 1 : 0);
        command.ExecuteNonQuery();
    }

    private static HashSet<string> GetColumns(
        SqliteConnection connection,
        string table,
        SqliteTransaction? transaction)
    {
        var columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = $"PRAGMA table_info({Quote(table)});";
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            if (!reader.IsDBNull(1))
            {
                columns.Add(reader.GetString(1));
            }
        }

        return columns;
    }

    private static bool TableExists(
        SqliteConnection connection,
        string table,
        SqliteTransaction? transaction)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = $name;";
        command.Parameters.AddWithValue("$name", table);
        return Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) > 0;
    }

    private static string KeyOf(object? value) =>
        (Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty).ToLowerInvariant();

    private static string Quote(string identifier) => "\"" + identifier.Replace("\"", "\"\"") + "\"";
}
