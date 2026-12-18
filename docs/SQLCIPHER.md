# Encrypted local database (SQLCipher)

Gungun's tasks, note and focus sessions live in `%LOCALAPPDATA%\Gungun\gungun.db`. That file is now
a **SQLCipher** database: opened with a 32-byte key that Windows DPAPI seals to the signed-in user.
Copying the folder to another account or machine yields an unreadable ciphertext, and no plaintext
copy is left behind.

## What is in place

| Piece | Where |
| --- | --- |
| Packages | `Gungun.csproj`: `Microsoft.EntityFrameworkCore.Sqlite.Core` + `SQLitePCLRaw.bundle_e_sqlcipher` |
| Key storage | `%LOCALAPPDATA%\Gungun\db.key`, sealed with `CryptProtectData` (current user) |
| Key + migration | `Gungun/Data/DatabaseEncryption.cs` |
| Connection | `WorkspaceRepository` passes `Password` through `SqliteConnectionStringBuilder` |
| Provider init | `SQLitePCL.Batteries_V2.Init()` once, before the first connection |

`.Core` replaces the meta-package on purpose: `Microsoft.EntityFrameworkCore.Sqlite` drags in
`bundle_e_sqlite3`, and two native providers in one process means whichever DLL loads first wins —
usually the plaintext one, which then ignores `PRAGMA key`. If a future dependency reintroduces
`SQLitePCLRaw.bundle_e_sqlite3`, remove it or the app will silently write plaintext again.

## First launch after the upgrade

1. `DatabaseEncryption.Prepare` runs inside the repository constructor, before EF Core connects.
2. If `db.key` is missing it generates 32 random bytes, seals them with DPAPI and writes the file.
3. If `gungun.db` starts with `SQLite format 3\0` it is plaintext:
   - `PRAGMA wal_checkpoint(TRUNCATE)` folds the WAL into the main file;
   - `ATTACH DATABASE 'gungun.db.enc' ... KEY '<hex>'` + `sqlcipher_export('encrypted')` copies it;
   - the plaintext `-wal`/`-shm` are deleted, the original becomes `gungun.db.plain.bak`;
   - the encrypted file is opened read-only and must pass `PRAGMA integrity_check` = `ok`;
   - only then is `gungun.db.plain.bak` deleted. If verification fails, the backup is restored and
     the app shows the reason in its banner instead of starting on a half-converted database.
4. If `gungun.db` is already encrypted, it is opened with the key and checked; a missing or wrong
   `db.key` produces a banner explaining how to restore it — the file is never overwritten.

A failed migration is not fatal: the app runs with `InitializationError` set and shows the banner.
The original data is intact either way.

## Verifying by hand

There is no `sqlcipher` CLI on a stock Windows box, so check the two properties that matter:

```powershell
# 1. The header is no longer the plaintext SQLite magic.
$bytes = [IO.File]::ReadAllBytes("$env:LOCALAPPDATA\Gungun\gungun.db")[0..15]
[Text.Encoding]::ASCII.GetString($bytes)   # expect gibberish, not "SQLite format 3"

# 2. A plain SQLite reader cannot open it.
python -c "import sqlite3;c=sqlite3.connect(r'%LOCALAPPDATA%\Gungun\gungun.db');print(c.execute('select count(*) from Tasks').fetchone())"
# expect: sqlite3.DatabaseError: file is not a database
```

The app itself proves the positive case on every launch: `PRAGMA integrity_check` runs against the
encrypted file, and the workspace loads the same rows it did before the upgrade, so the migration is
verified by the data being there.

## Encrypted backup into a synced folder

Settings › Cloud Sync writes one file, `gungun-backup.gcbackup`, into a folder the user picks (the
detected OneDrive or Google Drive folder, or any folder). Gungun never uploads anything; the user's
own sync client moves the file. The local DPAPI key is never included: the snapshot is re-encrypted
with a key derived from the user's passphrase (PBKDF2-HMAC-SHA256, random salt, 210,000 iterations),
and the SQLCipher support already in the app does the export (`Gungun/Services/Backup/CloudBackup.cs`).

File layout: `GUNGBK2\n`, 4-byte little-endian iteration count, 16-byte salt, 8-byte little-endian
generation, then the SQLCipher database. Older `GUNGBK1\n` files have no generation and are read as
generation 0. Restore reads the passphrase, checks the copy opens and passes `PRAGMA quick_check`,
then re-encrypts it with the local machine key and swaps it in place; the previous database is kept
as `gungun.db.before-restore`. Gungun closes after a restore so the next launch opens the restored
file.

Settings › Cloud Sync › Sync now is the shared-folder step and uses `gungun-backup.gcbackup`. The
automatic backup on exit uses `gungun-exit-backup.gcbackup`, so it cannot replace the shared copy.
If the shared snapshot exists it is decrypted, its rows are merged into the local database in one
transaction, and the merged database is written back to the folder (otherwise the click is a first
backup). Before writing, sync checks the shared file's generation again; if another device wrote
first, it merges again. Cloud conflict copies such as `gungun-backup (conflicted copy).gcbackup`
are merged and removed. The merge covers tasks,
categories, focus sessions, journal entries, notes, card layouts and the synced app preferences
row in `Preferences`. Every write in `WorkspaceRepository` stamps a row in the `SyncLog` table,
and deletes leave tombstones there; the log travels inside the encrypted snapshot.

While the auto-sync switch is on, Gungun syncs when it starts and again every five minutes while
it stays open. Cloud Sync shows the last successful sync time and the last error. A background
sync saves the debounced note before it runs, and a successful sync reloads the workspace so new
rows from the other device appear without a restart.

Settings › Cloud Sync › Change passphrase decrypts the shared file and any cloud conflict copies
with the old phrase, checks each copy opens, re-encrypts it with the new phrase, and updates
`sync.key` when a passphrase is remembered. The shared file is written last, and a retry accepts
files that already use the new phrase. Other devices must enter the new phrase before their next
sync.

Conflicts do not use device clocks. After each successful snapshot write, `SyncBase` records a
hash of every synced row as it was last shared, and `SyncBaseRows` records the row itself. Tasks,
notes and journal days merge column by column: a field changed on only one side is taken from that
side, while two different edits to the same field keep the local value and record a conflict. A
row changed on both sides in a table without column merge, or a delete that meets an edit, also
waits in `SyncConflicts`; the snapshot is not written while a conflict is open, so the other
device's copy is not overwritten. Settings › Cloud Sync lists each conflict with **Keep this PC**
and **Use other device**. Resolving a conflict updates `SyncBase`, `SyncBaseRows` and `SyncLog`,
and the next Sync now shares the chosen copy. Only columns present in both files are copied, so
older snapshots still merge. After a successful sync, `SyncLog` drops delete tombstones older than
30 days. A device that has not synced for longer than that can bring a very old deleted row back;
the log otherwise stays small.

## Operational consequences

- **Key loss is data loss.** No escrow, no recovery code. Restoring `db.key` from a backup is the
  only way back; otherwise the encrypted file is unrecoverable by design.
- **Backups now need two files.** `gungun.db` alone is useless without `db.key`; copy both, and keep
  the pair somewhere the user trusts. A backup of `db.key` is as sensitive as the database.
- **`*.plain.bak` is transient.** It exists only between the copy and the integrity check, and is
  deleted on success. If one is ever found on disk, the migration was interrupted and the next
  launch retries.
- **Performance**: page-level AES costs roughly 5–10% on this workload; the Insights aggregate over
  a few thousand rows is unaffected in practice.
- **Uninstall/delete**: removing `gungun.db` and `db.key` removes everything; the DPAPI key cannot be
  unsealed by another account even if the file survives.
