using System.Collections.Concurrent;

namespace Gungun.Services;

/// <summary>
/// Writes small state files (settings, reminders, the encrypted calendar credential) through a
/// sibling temporary file and a replace. A crash or a full disk can then leave the previous file
/// intact instead of a half-written one that the next launch cannot parse.
/// </summary>
internal static class AtomicFile
{
    internal static void WriteAllText(string path, string contents) =>
        Write(path, temp => File.WriteAllText(temp, contents));

    internal static void WriteAllBytes(string path, byte[] bytes) =>
        Write(path, temp => File.WriteAllBytes(temp, bytes));

    private static int _sequence;

    /// <summary>
    /// One gate per target file. A unique temporary name stops two writers deleting each other's
    /// file, but it does not stop them replacing the same destination at the same instant - Windows
    /// fails the second move with a sharing violation. Serialising by path is what covers that.
    /// The dictionary holds one small object per file ever written, which is a handful.
    /// </summary>
    private static readonly ConcurrentDictionary<string, object> Gates =
        new(StringComparer.OrdinalIgnoreCase);

    private static void Write(string path, Action<string> write)
    {
        // Unique per process and per write, so a licence refresh and an activation writing the same
        // file cannot land on one temporary name.
        var temp = $"{path}.{Environment.ProcessId}.{Interlocked.Increment(ref _sequence)}.tmp";

        lock (Gates.GetOrAdd(Path.GetFullPath(path), static _ => new object()))
        {
            try
            {
                write(temp);
                File.Move(temp, path, overwrite: true);
            }
            catch
            {
                try
                {
                    if (File.Exists(temp))
                    {
                        File.Delete(temp);
                    }
                }
                catch (Exception)
                {
                    // The caller reports the original failure; a stale temp file is harmless.
                }

                throw;
            }
        }
    }
}
