using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Gungun.Data;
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

        var remotePath = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"gungun-sync-{Guid.NewGuid():n}.db");

        try
        {
            var target = System.IO.Path.Combine(folder, FileName);
            if (File.Exists(target))
            {
                var payload = File.ReadAllBytes(target);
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

                File.WriteAllBytes(remotePath, payload.AsSpan(HeaderBytes).ToArray());

                if (!OpensAsWorkspace(remotePath, derivedPassphrase))
                {
                    return BackupResult.Fail("The passphrase is wrong, or the backup file is damaged.");
                }

                var conflicts = Merge(remotePath, derivedPassphrase, databasePath, localKey);
                AppLogger.Log("Shared-folder sync merged the shared snapshot.");
                if (conflicts > 0)
                {
                    AppLogger.Log($"Shared-folder sync found {conflicts} conflict(s); waiting for the user to choose.");
                    return BackupResult.ConflictsFound(conflicts);
                }
            }

            var written = WriteSnapshot(databasePath, localKey, folder, passphrase);
            if (written.Success)
            {
                SeedBaseFromLocal(databasePath, localKey);
            }

            return written;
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

    /// <summary>One table's merge recipe: identity, its columns, and the fallback time columns.</summary>
    private sealed record MergeSpec(
        string Entity,
        string Table,
        string KeyColumn,
        string[] Columns,
        string[] TimeColumns,
        string[]? HashColumns = null,
        string? SummaryColumn = null);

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
            SummaryColumn: "Title"),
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
            SummaryColumn: "Text"),
        new(
            SyncLog.Note,
            "Notes",
            "Id",
            new[] { "Id", "Content", "LastEdited" },
            new[] { "LastEdited" },
            SummaryColumn: "Content"),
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
        RowState remoteState)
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
        command.Parameters.AddWithValue("$localSummary", localState.Summary);
        command.Parameters.AddWithValue("$remoteSummary", remoteState.Summary);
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
                    var row = DeserializeRow(columns, remoteJson);
                    var existing = ReadRowByKey(local, transaction, spec.Table, columns, spec.KeyColumn, entityId);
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
            clear.CommandText = "DELETE FROM SyncBase;";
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
