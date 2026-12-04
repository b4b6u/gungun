namespace Gungun.Services;

/// <summary>
/// What a log line is allowed to say about the user's machine.
///
/// Diagnostics need the shape of a path ("the shelf path could not be opened") far more than they
/// need the account name, so the profile, the app-data root and the temp folder are replaced with
/// tokens. A log can then be pasted into a bug report without disclosing who is on the machine or
/// how their folders are arranged.
/// </summary>
internal static class LogScrub
{
    internal static string Scrub(string text, IReadOnlyList<(string Root, string Token)>? roots = null)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text;
        }

        foreach (var (root, token) in roots ?? DefaultRoots)
        {
            if (root.Length > 2)
            {
                text = text.Replace(root, token, StringComparison.OrdinalIgnoreCase);
            }
        }

        return text;
    }

    /// <summary>
    /// Longest first: the temp folder lives under the app-data folder, which lives under the profile,
    /// so replacing the profile first would leave a mangled token behind.
    /// </summary>
    private static readonly (string Root, string Token)[] DefaultRoots =
    {
        (Trimmed(Path.GetTempPath()), "%TEMP%"),
        (Trimmed(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)), "%LOCALAPPDATA%"),
        (Trimmed(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)), "%USERPROFILE%"),
    };

    private static string Trimmed(string path) => (path ?? string.Empty).TrimEnd('\\', '/');
}
