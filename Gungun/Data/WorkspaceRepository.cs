using System.Data;
using System.Text.Json;
using Gungun.Services;
using Gungun.Data.Entities;
using Gungun.Services.Layout;
using Gungun.Settings;
using Microsoft.EntityFrameworkCore;

namespace Gungun.Data;

/// <summary>
/// All persistence for Gungun. The database lives in
/// %LOCALAPPDATA%\Gungun\gungun.db, and every operation is scoped to its own DbContext so
/// failures are contained and never leave a poisoned long-lived context behind.
/// </summary>
internal sealed class WorkspaceRepository
{
    private const string FolderName = "Gungun";
    private const string FileName = "gungun.db";

    private readonly DbContextOptions<GungunDbContext> _options;
    private readonly string? _setupError;

    internal WorkspaceRepository()
    {
        var folder = AppData.Root;

        Directory.CreateDirectory(folder);
        DatabasePath = Path.Combine(folder, FileName);

        var builder = new DbContextOptionsBuilder<GungunDbContext>();

        // The key is loaded (or created) and any plaintext database is converted here, before the
        // first connection: opening a plaintext file with a password fails with "file is not a
        // database", so the order matters.
        var preparation = DatabaseEncryption.Prepare(DatabasePath);
        _setupError = preparation.Error;
        InitializationError = preparation.Error;

        if (preparation.Key is not null)
        {
            builder.UseSqlite(DatabaseEncryption.ConnectionString(DatabasePath, preparation.Key));
        }

        _options = builder.Options;
    }

    internal string DatabasePath { get; }

    /// <summary>Human readable message when initialization failed; null when healthy.</summary>
    internal string? InitializationError { get; private set; }

    /// <summary>Creates the schema on first run and guarantees the singleton note row exists.</summary>
    internal async Task<bool> InitializeAsync(CancellationToken cancellationToken = default)
    {
        if (_setupError is not null)
        {
            InitializationError = _setupError;
            return false;
        }

        try
        {
            await using var db = new GungunDbContext(_options);

            // Write-ahead logging is stored in the file, so setting it once covers every later
            // connection. A reader stops blocking the writer, and a crash rolls back the open
            // transaction instead of leaving a hot journal behind for the next launch to recover.
            await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;", cancellationToken)
                .ConfigureAwait(false);

            await db.Database.EnsureCreatedAsync(cancellationToken).ConfigureAwait(false);

            // EnsureCreated only builds a missing database. These statements bring an existing
            // Gungun database up to the Insights schema without dropping user data.
            await db.Database.ExecuteSqlRawAsync(
                "CREATE TABLE IF NOT EXISTS FocusSessions (" +
                "Id TEXT NOT NULL CONSTRAINT PK_FocusSessions PRIMARY KEY, " +
                "DurationMinutes INTEGER NOT NULL, " +
                "CompletedAt TEXT NOT NULL)",
                cancellationToken).ConfigureAwait(false);

            await db.Database.ExecuteSqlRawAsync(
                "CREATE INDEX IF NOT EXISTS IX_FocusSessions_CompletedAt ON FocusSessions (CompletedAt)",
                cancellationToken).ConfigureAwait(false);

            if (!await TaskColumnExistsAsync(db, "CompletedAt", cancellationToken).ConfigureAwait(false))
            {
                await db.Database.ExecuteSqlRawAsync(
                    "ALTER TABLE Tasks ADD COLUMN CompletedAt TEXT NULL",
                    cancellationToken).ConfigureAwait(false);
            }

            // Categories arrived after the first release, so they are created the same way the other
            // late tables were: IF NOT EXISTS on a fresh database is a no-op, and an older database
            // gains the table and the column without losing a single task.
            if (!await TaskColumnExistsAsync(db, "CategoryId", cancellationToken).ConfigureAwait(false))
            {
                await db.Database.ExecuteSqlRawAsync(
                    "ALTER TABLE Tasks ADD COLUMN CategoryId TEXT NULL",
                    cancellationToken).ConfigureAwait(false);
            }

            await db.Database.ExecuteSqlRawAsync(
                "CREATE TABLE IF NOT EXISTS Categories (" +
                "Id TEXT NOT NULL CONSTRAINT PK_Categories PRIMARY KEY, " +
                "Name TEXT NOT NULL, " +
                "Colour INTEGER NOT NULL, " +
                "CreatedAt TEXT NOT NULL)",
                cancellationToken).ConfigureAwait(false);

            await db.Database.ExecuteSqlRawAsync(
                "CREATE INDEX IF NOT EXISTS IX_Tasks_CategoryId ON Tasks (CategoryId)",
                cancellationToken).ConfigureAwait(false);

            // Priority arrived with the sorting work: an integer column, defaulted to Medium so every
            // task that already exists keeps exactly the urgency it had, which is none.
            if (!await ColumnExistsAsync(db, "Tasks", "Priority", cancellationToken).ConfigureAwait(false))
            {
                await db.Database.ExecuteSqlRawAsync(
                    "ALTER TABLE Tasks ADD COLUMN Priority INTEGER NOT NULL DEFAULT 2",
                    cancellationToken).ConfigureAwait(false);
            }

            await db.Database.ExecuteSqlRawAsync(
                "CREATE INDEX IF NOT EXISTS IX_Tasks_Priority ON Tasks (Priority)",
                cancellationToken).ConfigureAwait(false);

            if (!await ColumnExistsAsync(db, "CardLayouts", "Width", cancellationToken).ConfigureAwait(false))
            {
                await db.Database.ExecuteSqlRawAsync(
                    "ALTER TABLE CardLayouts ADD COLUMN Width REAL NULL",
                    cancellationToken).ConfigureAwait(false);
            }

            if (!await ColumnExistsAsync(db, "Tasks", "SpawnedTaskId", cancellationToken).ConfigureAwait(false))
            {
                await db.Database.ExecuteSqlRawAsync(
                    "ALTER TABLE Tasks ADD COLUMN SpawnedTaskId TEXT NULL",
                    cancellationToken).ConfigureAwait(false);
            }

            // Journal: one line per day, from the end-of-day wrap-up.
            await db.Database.ExecuteSqlRawAsync(
                "CREATE TABLE IF NOT EXISTS Journal (Day TEXT NOT NULL PRIMARY KEY, Text TEXT NOT NULL, SavedAt TEXT NOT NULL)",
                cancellationToken).ConfigureAwait(false);

            // Focus minutes: per-task session length, added with the inline play button.
            if (!await ColumnExistsAsync(db, "Tasks", "FocusMinutes", cancellationToken).ConfigureAwait(false))
            {
                await db.Database.ExecuteSqlRawAsync(
                    "ALTER TABLE Tasks ADD COLUMN FocusMinutes INTEGER NULL",
                    cancellationToken).ConfigureAwait(false);
            }

            // Capacity: how much of the estimate has actually been focused.
            if (!await ColumnExistsAsync(db, "Tasks", "FocusMinutesDone", cancellationToken).ConfigureAwait(false))
            {
                await db.Database.ExecuteSqlRawAsync(
                    "ALTER TABLE Tasks ADD COLUMN FocusMinutesDone INTEGER NOT NULL DEFAULT 0",
                    cancellationToken).ConfigureAwait(false);
            }

            // Repeating tasks: the rule lives on the row that spawned it, and the next instance is
            // an ordinary task carrying the same rule.
            if (!await ColumnExistsAsync(db, "Tasks", "RRule", cancellationToken).ConfigureAwait(false))
            {
                await db.Database.ExecuteSqlRawAsync(
                    "ALTER TABLE Tasks ADD COLUMN RRule TEXT NULL",
                    cancellationToken).ConfigureAwait(false);
            }

            // Reminders arrived later still: one nullable moment per task, cleared once announced.
            if (!await ColumnExistsAsync(db, "Tasks", "ReminderAt", cancellationToken).ConfigureAwait(false))
            {
                await db.Database.ExecuteSqlRawAsync(
                    "ALTER TABLE Tasks ADD COLUMN ReminderAt TEXT NULL",
                    cancellationToken).ConfigureAwait(false);
            }

            if (!await ColumnExistsAsync(db, "Categories", "Glyph", cancellationToken).ConfigureAwait(false))
            {
                await db.Database.ExecuteSqlRawAsync(
                    "ALTER TABLE Categories ADD COLUMN Glyph TEXT NULL",
                    cancellationToken).ConfigureAwait(false);
            }

            // Card sizes: one row per card, written when a drag ends.
            await db.Database.ExecuteSqlRawAsync(
                "CREATE TABLE IF NOT EXISTS CardLayouts (" +
                "Id TEXT NOT NULL CONSTRAINT PK_CardLayouts PRIMARY KEY, " +
                "Height REAL NOT NULL, " +
                "UpdatedAt TEXT NOT NULL)",
                cancellationToken).ConfigureAwait(false);

            // Change log for shared-folder sync: one row per changed entity with a UTC tick stamp,
            // plus a tombstone for deletes so a deleted row cannot come back from another device.
            await db.Database.ExecuteSqlRawAsync(SyncLog.CreateTableSql, cancellationToken).ConfigureAwait(false);
            await db.Database.ExecuteSqlRawAsync(SyncLog.CreatePreferencesTableSql, cancellationToken).ConfigureAwait(false);
            await db.Database.ExecuteSqlRawAsync(SyncLog.CreateSyncBaseTableSql, cancellationToken).ConfigureAwait(false);
            await db.Database.ExecuteSqlRawAsync(SyncLog.CreateSyncBaseRowsTableSql, cancellationToken).ConfigureAwait(false);
            await db.Database.ExecuteSqlRawAsync(SyncLog.CreateSyncConflictsTableSql, cancellationToken).ConfigureAwait(false);

            var noteExists = await db.Notes
                .AnyAsync(n => n.Id == EphemeralNote.SingletonId, cancellationToken)
                .ConfigureAwait(false);

            if (!noteExists)
            {
                db.Notes.Add(new EphemeralNote { Id = EphemeralNote.SingletonId });
                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }

            InitializationError = null;
            return true;
        }
        catch (Exception ex)
        {
            InitializationError = $"The local database could not be opened: {ex.Message}";
            return false;
        }
    }

    internal async Task<IReadOnlyList<WorkspaceTask>> LoadTasksAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await using var db = new GungunDbContext(_options);
            return await db.Tasks
                .AsNoTracking()
                .OrderBy(t => t.IsCompleted)
                .ThenBy(t => t.Deadline ?? DateTime.MaxValue)
                .ThenBy(t => t.CreatedAt)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            throw new WorkspaceDataException("Tasks could not be loaded.", ex);
        }
    }

    internal async Task SaveJournalAsync(string day, string text, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var db = new GungunDbContext(_options);
            var entry = await db.Journal
                .FirstOrDefaultAsync(row => row.Day == day, cancellationToken)
                .ConfigureAwait(false);

            if (entry is null)
            {
                db.Journal.Add(new JournalEntry { Day = day, Text = text, SavedAt = DateTime.Now });
            }
            else
            {
                entry.Text = text;
                entry.SavedAt = DateTime.Now;
            }

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await TouchAsync(db, SyncLog.Journal, day.ToLowerInvariant(), deleted: false, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            throw new WorkspaceDataException("The journal line could not be saved.", ex);
        }
    }

    internal async Task<string?> LoadJournalAsync(string day, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var db = new GungunDbContext(_options);
            var entry = await db.Journal
                .AsNoTracking()
                .FirstOrDefaultAsync(row => row.Day == day, cancellationToken)
                .ConfigureAwait(false);

            return entry?.Text;
        }
        catch (Exception ex)
        {
            throw new WorkspaceDataException("The journal line could not be read.", ex);
        }
    }

    internal async Task AddTaskAsync(WorkspaceTask task, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var db = new GungunDbContext(_options);
            db.Tasks.Add(task);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await TouchAsync(db, SyncLog.Task, LogKey(task.Id), deleted: false, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            throw new WorkspaceDataException("The task could not be saved.", ex);
        }
    }

    internal async Task UpdateTaskAsync(WorkspaceTask task, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var db = new GungunDbContext(_options);
            db.Tasks.Update(task);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await TouchAsync(db, SyncLog.Task, LogKey(task.Id), deleted: false, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            throw new WorkspaceDataException("The task could not be updated.", ex);
        }
    }

    internal async Task DeleteTaskAsync(Guid id, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var db = new GungunDbContext(_options);
            var existing = await db.Tasks
                .FirstOrDefaultAsync(t => t.Id == id, cancellationToken)
                .ConfigureAwait(false);

            if (existing is null)
            {
                return;
            }

            db.Tasks.Remove(existing);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await TouchAsync(db, SyncLog.Task, LogKey(id), deleted: true, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            throw new WorkspaceDataException("The task could not be deleted.", ex);
        }
    }

    /// <summary>
    /// Writes completion state and its timestamp together, so a row can never read "done"
    /// without a <c>CompletedAt</c> for the Insights chart to group by.
    /// </summary>
    internal async Task SetTaskCompletionAsync(
        Guid id,
        bool isCompleted,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await using var db = new GungunDbContext(_options);
            var existing = await db.Tasks
                .FirstOrDefaultAsync(t => t.Id == id, cancellationToken)
                .ConfigureAwait(false);

            if (existing is null)
            {
                return;
            }

            existing.IsCompleted = isCompleted;
            existing.CompletedAt = isCompleted ? DateTime.Now : null;
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await TouchAsync(db, SyncLog.Task, LogKey(id), deleted: false, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            throw new WorkspaceDataException("The task could not be updated.", ex);
        }
    }

    /// <summary>Records one finished focus countdown.</summary>
    internal async Task LogFocusSessionAsync(
        int durationMinutes,
        DateTime completedAt,
        CancellationToken cancellationToken = default)
    {
        if (durationMinutes <= 0)
        {
            return;
        }

        try
        {
            await using var db = new GungunDbContext(_options);
            var session = new FocusSession
            {
                DurationMinutes = durationMinutes,
                CompletedAt = completedAt,
            };
            db.FocusSessions.Add(session);

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await TouchAsync(db, SyncLog.Focus, LogKey(session.Id), deleted: false, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            throw new WorkspaceDataException("The focus session could not be saved.", ex);
        }
    }

    /// <summary>
    /// Tasks touched since <paramref name="since"/>: created in the window, or finished in it.
    /// Older rows cannot affect a per-day count inside the window either way.
    /// </summary>
    internal async Task<IReadOnlyList<WorkspaceTask>> LoadTaskHistoryAsync(
        DateTime since,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await using var db = new GungunDbContext(_options);
            return await db.Tasks
                .AsNoTracking()
                .Where(t => t.CreatedAt >= since
                    || (t.CompletedAt != null && t.CompletedAt >= since)
                    || t.CompletedAt == null)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            throw new WorkspaceDataException("Recent activity could not be loaded.", ex);
        }
    }

    internal async Task<IReadOnlyList<FocusSession>> LoadFocusSessionsAsync(
        DateTime since,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await using var db = new GungunDbContext(_options);
            return await db.FocusSessions
                .AsNoTracking()
                .Where(f => f.CompletedAt >= since)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            throw new WorkspaceDataException("Focus time could not be loaded.", ex);
        }
    }

    /// <summary>True when <c>Tasks</c> already has the column (SQLite has no IF NOT EXISTS here).</summary>
    internal async Task<IReadOnlyList<Category>> LoadCategoriesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await using var db = new GungunDbContext(_options);
            return await db.Categories
                .AsNoTracking()
                .OrderBy(c => c.CreatedAt)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            throw new WorkspaceDataException("Categories could not be loaded.", ex);
        }
    }

    internal async Task AddCategoryAsync(Category category, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var db = new GungunDbContext(_options);
            db.Categories.Add(category);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await TouchAsync(db, SyncLog.Category, LogKey(category.Id), deleted: false, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            throw new WorkspaceDataException("The category could not be saved.", ex);
        }
    }

    internal async Task UpdateCategoryAsync(Category category, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var db = new GungunDbContext(_options);
            db.Categories.Update(category);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await TouchAsync(db, SyncLog.Category, LogKey(category.Id), deleted: false, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            throw new WorkspaceDataException("The category could not be renamed.", ex);
        }
    }

    /// <summary>
    /// Deletes a category and unfiles its tasks in one save. The tasks are the user's work; the
    /// category is a label, so the label goes and the work stays.
    /// </summary>
    internal async Task DeleteCategoryAsync(Guid id, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var db = new GungunDbContext(_options);
            var filed = await db.Tasks
                .Where(t => t.CategoryId == id)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);

            foreach (var task in filed)
            {
                task.CategoryId = null;
            }

            var category = await db.Categories.FindAsync(new object?[] { id }, cancellationToken).ConfigureAwait(false);
            if (category is not null)
            {
                db.Categories.Remove(category);
            }

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            foreach (var task in filed)
            {
                await TouchAsync(db, SyncLog.Task, LogKey(task.Id), deleted: false, cancellationToken)
                    .ConfigureAwait(false);
            }

            if (category is not null)
            {
                await TouchAsync(db, SyncLog.Category, LogKey(id), deleted: true, cancellationToken)
                    .ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            throw new WorkspaceDataException("The category could not be removed.", ex);
        }
    }

    internal async Task SetTaskPriorityAsync(Guid taskId, TaskPriority priority, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var db = new GungunDbContext(_options);
            var task = await db.Tasks.FindAsync(new object?[] { taskId }, cancellationToken).ConfigureAwait(false);
            if (task is null)
            {
                return;
            }

            task.Priority = priority;
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await TouchAsync(db, SyncLog.Task, LogKey(taskId), deleted: false, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            throw new WorkspaceDataException("The task's priority could not be changed.", ex);
        }
    }

    internal async Task SetTaskCategoryAsync(Guid taskId, Guid? categoryId, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var db = new GungunDbContext(_options);
            var task = await db.Tasks.FindAsync(new object?[] { taskId }, cancellationToken).ConfigureAwait(false);
            if (task is null)
            {
                return;
            }

            task.CategoryId = categoryId;
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await TouchAsync(db, SyncLog.Task, LogKey(taskId), deleted: false, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            throw new WorkspaceDataException("The task's category could not be changed.", ex);
        }
    }

    internal async Task<IReadOnlyDictionary<string, double>> LoadCardHeightsAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await using var db = new GungunDbContext(_options);
            var rows = await db.CardLayouts
                .AsNoTracking()
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);

            return rows.ToDictionary(row => row.Id, row => row.Height, StringComparer.Ordinal);
        }
        catch (Exception ex)
        {
            throw new WorkspaceDataException("Saved card sizes could not be read.", ex);
        }
    }

    /// <summary>
    /// The saved lane weights. The column is called Width for history's sake; the value is a star
    /// weight that decides the card's share of the row rather than a pixel width.
    /// </summary>
    internal async Task<IReadOnlyDictionary<string, double>> LoadCardWeightsAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await using var db = new GungunDbContext(_options);
            var rows = await db.CardLayouts
                .AsNoTracking()
                .Where(row => row.Width != null)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);

            return rows.ToDictionary(row => row.Id, row => row.Width!.Value, StringComparer.Ordinal);
        }
        catch (Exception ex)
        {
            throw new WorkspaceDataException("Saved card sizes could not be read.", ex);
        }
    }

    /// <summary>
    /// One row per card, updated in place. A card that has never been dragged has no row at all,
    /// which is how "natural height" is spelled.
    /// </summary>
    internal async Task SaveCardHeightAsync(string key, double height, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var db = new GungunDbContext(_options);
            var row = await db.CardLayouts
                .FindAsync(new object?[] { key }, cancellationToken)
                .ConfigureAwait(false);

            if (row is null)
            {
                db.CardLayouts.Add(new CardLayout { Id = key, Height = height, UpdatedAt = DateTime.Now });
            }
            else
            {
                row.Height = height;
                row.UpdatedAt = DateTime.Now;
            }

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await TouchAsync(db, SyncLog.Layout, key.ToLowerInvariant(), deleted: false, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            throw new WorkspaceDataException("The card size could not be saved.", ex);
        }
    }

    internal async Task SaveCardWeightAsync(string key, double weight, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var db = new GungunDbContext(_options);
            var row = await db.CardLayouts
                .FindAsync(new object?[] { key }, cancellationToken)
                .ConfigureAwait(false);

            if (row is null)
            {
                db.CardLayouts.Add(new CardLayout
                {
                    Id = key,
                    Height = CardSizing.DefaultHeight,
                    Width = weight,
                    UpdatedAt = DateTime.Now,
                });
            }
            else
            {
                row.Width = weight;
                row.UpdatedAt = DateTime.Now;
            }

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await TouchAsync(db, SyncLog.Layout, key.ToLowerInvariant(), deleted: false, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            throw new WorkspaceDataException("The card size could not be saved.", ex);
        }
    }

    private static string LogKey(Guid id) => id.ToString("D").ToLowerInvariant();

    /// <summary>Stamps a row's change in the shared-folder sync log, in UTC ticks.</summary>
    private static async Task TouchAsync(
        GungunDbContext db,
        string entity,
        string entityId,
        bool deleted,
        CancellationToken cancellationToken) =>
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT INTO SyncLog (Entity, EntityId, UpdatedAt, Deleted) VALUES ({entity}, {entityId}, {DateTime.UtcNow.Ticks}, {(deleted ? 1 : 0)}) ON CONFLICT(Entity, EntityId) DO UPDATE SET UpdatedAt = excluded.UpdatedAt, Deleted = excluded.Deleted;",
            cancellationToken).ConfigureAwait(false);

    /// <summary>The blocking twin for the exit-time note save.</summary>
    private static void TouchBlocking(GungunDbContext db, string entity, string entityId) =>
        db.Database.ExecuteSqlInterpolated(
            $"INSERT INTO SyncLog (Entity, EntityId, UpdatedAt, Deleted) VALUES ({entity}, {entityId}, {DateTime.UtcNow.Ticks}, 0) ON CONFLICT(Entity, EntityId) DO UPDATE SET UpdatedAt = excluded.UpdatedAt, Deleted = excluded.Deleted;");

    private static Task<bool> TaskColumnExistsAsync(
        GungunDbContext db,
        string column,
        CancellationToken cancellationToken) =>
        ColumnExistsAsync(db, "Tasks", column, cancellationToken);

    private static async Task<bool> ColumnExistsAsync(
        GungunDbContext db,
        string table,
        string column,
        CancellationToken cancellationToken)
    {
        var connection = db.Database.GetDbConnection();
        if (connection.State != System.Data.ConnectionState.Open)
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        }

        await using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA table_info(" + table + ")";

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            if (string.Equals(reader.GetString(1), column, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    internal async Task<string> LoadNoteAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await using var db = new GungunDbContext(_options);
            var note = await db.Notes
                .AsNoTracking()
                .FirstOrDefaultAsync(n => n.Id == EphemeralNote.SingletonId, cancellationToken)
                .ConfigureAwait(false);

            return note?.Content ?? string.Empty;
        }
        catch (Exception ex)
        {
            throw new WorkspaceDataException("The note could not be loaded.", ex);
        }
    }

    internal async Task SaveNoteAsync(string content, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var db = new GungunDbContext(_options);
            var note = await db.Notes
                .FirstOrDefaultAsync(n => n.Id == EphemeralNote.SingletonId, cancellationToken)
                .ConfigureAwait(false);

            if (note is null)
            {
                db.Notes.Add(new EphemeralNote
                {
                    Id = EphemeralNote.SingletonId,
                    Content = content,
                    LastEdited = DateTime.Now,
                });
            }
            else
            {
                note.Content = content;
                note.LastEdited = DateTime.Now;
            }

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await TouchAsync(db, SyncLog.Note, LogKey(EphemeralNote.SingletonId), deleted: false, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            throw new WorkspaceDataException("The note could not be saved.", ex);
        }
    }

    /// <summary>
    /// The same write, for the moment the process is ending. A shutdown path cannot await: the
    /// continuation of an async save needs the UI thread that is closing, which is why the exit
    /// used to freeze for the length of a timeout and then give up. This runs synchronously and
    /// throws the same exception type.
    /// </summary>
    internal void SaveNoteBlocking(string content)
    {
        try
        {
            using var db = new GungunDbContext(_options);
            var note = db.Notes.FirstOrDefault(n => n.Id == EphemeralNote.SingletonId);

            if (note is null)
            {
                db.Notes.Add(new EphemeralNote
                {
                    Id = EphemeralNote.SingletonId,
                    Content = content,
                    LastEdited = DateTime.Now,
                });
            }
            else
            {
                note.Content = content;
                note.LastEdited = DateTime.Now;
            }

            db.SaveChanges();
            TouchBlocking(db, SyncLog.Note, LogKey(EphemeralNote.SingletonId));
        }
        catch (Exception ex)
        {
            throw new WorkspaceDataException("The note could not be saved.", ex);
        }
    }

    /// <summary>
    /// Writes the synced preference subset into the database so shared-folder sync can carry it.
    /// The row is stamped in SyncLog like any other synced entity. Failures are logged: a
    /// preference that cannot be written for sync must not stop the settings file from saving.
    /// </summary>
    internal void SavePreferencesBlocking(WorkspaceSettings settings)
    {
        try
        {
            using var db = new GungunDbContext(_options);
            db.Database.ExecuteSqlRaw(SyncLog.CreatePreferencesTableSql);
            var json = JsonSerializer.Serialize(settings.CreateSyncedPreferences());
            var updated = settings.PreferencesUpdatedAt > 0
                ? settings.PreferencesUpdatedAt
                : DateTime.UtcNow.Ticks;
            db.Database.ExecuteSqlInterpolated(
                $"INSERT INTO Preferences (Id, Json, UpdatedAt) VALUES ('workspace', {json}, {updated}) ON CONFLICT(Id) DO UPDATE SET Json = excluded.Json, UpdatedAt = excluded.UpdatedAt;");
            TouchBlocking(db, SyncLog.Preference, "workspace");
        }
        catch (Exception ex)
        {
            AppLogger.Log("Preferences could not be saved for sync", ex);
        }
    }

    /// <summary>Reads the synced preference row, or null when none has been written yet.</summary>
    internal async Task<(string Json, long UpdatedAt)?> LoadPreferencesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await using var db = new GungunDbContext(_options);
            await db.Database.ExecuteSqlRawAsync(SyncLog.CreatePreferencesTableSql, cancellationToken).ConfigureAwait(false);
            var connection = db.Database.GetDbConnection();
            if (connection.State != ConnectionState.Open)
            {
                await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            }

            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT Json, UpdatedAt FROM Preferences WHERE Id = 'workspace';";
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            if (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                return (reader.GetString(0), reader.GetInt64(1));
            }
        }
        catch (Exception ex)
        {
            AppLogger.Log("Preferences could not be loaded for sync", ex);
        }

        return null;
    }

    /// <summary>
    /// Folds the write-ahead log back into the database before the process is replaced by an
    /// installer. The updater swaps the program folder rather than user data, but the log and
    /// the main file should not be caught mid-merge when the machine changes hands.
    /// </summary>
    internal void CheckpointBlocking()
    {
        try
        {
            using var db = new GungunDbContext(_options);
            db.Database.ExecuteSqlRaw("PRAGMA wal_checkpoint(TRUNCATE);");
        }
        catch (Exception ex)
        {
            throw new WorkspaceDataException("The workspace could not be prepared for an update.", ex);
        }
    }
}

/// <summary>Thrown when a SQLite operation fails; the message is safe to surface in the UI.</summary>
internal sealed class WorkspaceDataException : Exception
{
    internal WorkspaceDataException(string message, Exception inner)
        : base(message, inner)
    {
    }
}
