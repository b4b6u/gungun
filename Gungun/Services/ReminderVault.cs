using System.Text.Json;
using Gungun.Interop;

namespace Gungun.Services;

/// <summary>
/// Reminders on disk: one DPAPI-sealed blob at <c>%LOCALAPPDATA%\Gungun\reminders.bin</c>.
///
/// A reminder carries the calendar event's subject, which is the user's own data, so it is sealed
/// with the same user-scope DPAPI call as the calendar credential (<see cref="DataProtection"/>):
/// another Windows account on the machine cannot read it, and copying the folder elsewhere yields
/// bytes that will not unseal.
///
/// Until 1.1.0 this file was plaintext <c>reminders.json</c>. <see cref="Load"/> migrates it: the
/// sealed copy is written first and the plaintext one is deleted only after that write succeeded,
/// so an interrupted migration leaves the readable original in place rather than losing it.
/// </summary>
internal static class ReminderVault
{
    internal const string FileName = "reminders.bin";

    internal const string LegacyFileName = "reminders.json";

    internal static string PathFor(string folder) => Path.Combine(folder, FileName);

    internal static string LegacyPathFor(string folder) => Path.Combine(folder, LegacyFileName);

    /// <summary>
    /// The stored JSON, or null when there is none, it cannot be unsealed, or it is unreadable.
    /// Never throws: a missing or foreign file means "no reminders", not a failed start.
    /// </summary>
    internal static byte[]? Load(string folder)
    {
        var path = PathFor(folder);

        try
        {
            if (File.Exists(path))
            {
                // A failed unseal is the normal case for a folder copied from another Windows
                // account, and it must not take the app down. The message names no content.
                var plain = DataProtection.Unprotect(File.ReadAllBytes(path));
                if (plain is null)
                {
                    AppLogger.Log("Saved reminders could not be unsealed for this Windows user; starting with none.");
                    return null;
                }

                return plain;
            }

            return MigrateLegacy(folder);
        }
        catch (Exception ex)
        {
            AppLogger.Log("Saved reminders could not be read", ex);
            return null;
        }
    }

    /// <summary>Seals <paramref name="json"/> and replaces the stored blob atomically.</summary>
    internal static void Save(string folder, byte[] json)
    {
        var sealedBytes = DataProtection.Protect(json, "Gungun reminders")
            ?? throw new InvalidOperationException(
                "The reminders could not be sealed with Windows DPAPI, so they were not written.");

        Directory.CreateDirectory(folder);
        AtomicFile.WriteAllBytes(PathFor(folder), sealedBytes);
    }

    /// <summary>
    /// Converts the pre-1.1.0 plaintext file, if one is there, and returns its content so the caller
    /// does not have to read the disk twice. Invalid JSON is left alone rather than sealed: a
    /// half-written legacy file must not become a permanent unreadable blob.
    /// </summary>
    private static byte[]? MigrateLegacy(string folder)
    {
        var legacy = LegacyPathFor(folder);
        if (!File.Exists(legacy))
        {
            return null;
        }

        try
        {
            var json = File.ReadAllBytes(legacy);

            using (JsonDocument.Parse(json))
            {
                // Parsed only to prove it is the file this class wrote in an older build.
            }

            Save(folder, json);
            File.Delete(legacy);
            AppLogger.Log("Reminders migrated from plaintext reminders.json to the DPAPI-sealed reminders.bin.");
            return json;
        }
        catch (Exception ex)
        {
            // The plaintext file is deliberately left where it is: a failed migration must never
            // destroy the only copy of the user's reminders.
            AppLogger.Log("Plaintext reminders could not be migrated and were left untouched", ex);
            return null;
        }
    }
}
