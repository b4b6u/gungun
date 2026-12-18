namespace Gungun.Data;

/// <summary>
/// The change log shared-folder sync merges on. One row per touched entity carries a UTC tick
/// stamp, and a deleted row leaves a tombstone (Deleted = 1) so another device's older copy cannot
/// bring the row back. The log lives inside the database, so it travels in the encrypted snapshot
/// with the data it describes.
/// </summary>
internal static class SyncLog
{
    internal const string Task = "task";

    internal const string Category = "category";

    internal const string Focus = "focus";

    internal const string Journal = "journal";

    internal const string Note = "note";

    internal const string Layout = "layout";

    internal const string Preference = "preference";

    internal const string CreateTableSql =
        "CREATE TABLE IF NOT EXISTS SyncLog (" +
        "Entity TEXT NOT NULL, " +
        "EntityId TEXT NOT NULL, " +
        "UpdatedAt INTEGER NOT NULL, " +
        "Deleted INTEGER NOT NULL, " +
        "PRIMARY KEY (Entity, EntityId))";

    internal const string CreatePreferencesTableSql =
        "CREATE TABLE IF NOT EXISTS Preferences (" +
        "Id TEXT NOT NULL PRIMARY KEY, " +
        "Json TEXT NOT NULL, " +
        "UpdatedAt INTEGER NOT NULL)";

    internal const string CreateSyncBaseTableSql =
        "CREATE TABLE IF NOT EXISTS SyncBase (" +
        "Entity TEXT NOT NULL, " +
        "EntityId TEXT NOT NULL, " +
        "Hash TEXT NOT NULL, " +
        "PRIMARY KEY (Entity, EntityId))";

    internal const string CreateSyncBaseRowsTableSql =
        "CREATE TABLE IF NOT EXISTS SyncBaseRows (" +
        "Entity TEXT NOT NULL, " +
        "EntityId TEXT NOT NULL, " +
        "Json TEXT NOT NULL, " +
        "PRIMARY KEY (Entity, EntityId))";

    internal const string CreateSyncConflictsTableSql =
        "CREATE TABLE IF NOT EXISTS SyncConflicts (" +
        "Id INTEGER PRIMARY KEY AUTOINCREMENT, " +
        "Entity TEXT NOT NULL, " +
        "EntityId TEXT NOT NULL, " +
        "LocalSummary TEXT NOT NULL, " +
        "RemoteSummary TEXT NOT NULL, " +
        "LocalDeleted INTEGER NOT NULL, " +
        "RemoteDeleted INTEGER NOT NULL, " +
        "LocalJson TEXT NOT NULL, " +
        "RemoteJson TEXT NOT NULL, " +
        "RemoteHash TEXT NOT NULL, " +
        "CreatedAt TEXT NOT NULL, " +
        "UNIQUE (Entity, EntityId))";
}
