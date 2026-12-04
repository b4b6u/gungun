using System.Runtime.InteropServices;
using System.Text;

namespace Gungun.Services;

/// <summary>
/// Writes fatal and near-fatal exceptions to %LOCALAPPDATA%\Gungun\crashlog.txt.
///
/// This is deliberately separate from <see cref="AppLogger"/>: gungun.log rolls over at 1 MB and is
/// noisy, while crashlog.txt is append-only and reserved for exceptions, so a user can hand over one
/// short file. Since it is handed over, it is scrubbed the same way gungun.log is - every path in
/// the report, including the frames' source paths, goes through <see cref="LogScrub"/> before it is
/// written. Nothing here may throw — a failure in diagnostics must never mask the real crash.
/// </summary>
internal static class CrashReporter
{
    private const long MaxCrashLogBytes = 512_000;

    private static readonly object Gate = new();

    internal static string CrashLogPath => AppData.File("crashlog.txt");

    internal static void Write(string context, Exception? exception) =>
        WriteTo(CrashLogPath, context, exception);

    /// <summary>
    /// Writes one report to <paramref name="path"/>. The path is a parameter so a test can write to a
    /// temporary file and read back exactly what a user would hand over - the scrub is a promise
    /// about that file, not about the helper it calls.
    /// </summary>
    internal static void WriteTo(string path, string context, Exception? exception)
    {
        try
        {
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var report = new StringBuilder();
            report.AppendLine($"===== {DateTimeOffset.Now:O} =====");
            report.AppendLine($"context : {context}");
            report.AppendLine(
                $"build   : {typeof(CrashReporter).Assembly.GetName().Version} " +
                $"({RuntimeInformation.ProcessArchitecture})");
            report.AppendLine($"os      : {Environment.OSVersion.VersionString}");

            if (exception is null)
            {
                report.AppendLine("exception: (none supplied)");
            }
            else
            {
                var depth = 0;
                for (var current = exception; current is not null; current = current.InnerException)
                {
                    var label = depth == 0 ? "exception" : $"inner[{depth}]";
                    report.AppendLine($"{label} : {current.GetType().FullName}: {current.Message}");
                    report.AppendLine(current.StackTrace ?? "  (no stack trace)");
                    depth++;
                }
            }

            report.AppendLine();

            var entry = LogScrub.Scrub(report.ToString());

            lock (Gate)
            {
                try
                {
                    var info = new FileInfo(path);
                    if (info.Exists && info.Length > MaxCrashLogBytes)
                    {
                        File.Delete(path);
                    }
                }
                catch (Exception)
                {
                    // Keep appending if the old file cannot be removed.
                }

                File.AppendAllText(path, entry);
            }
        }
        catch (Exception)
        {
            // Diagnostics are best effort only.
        }
    }
}
