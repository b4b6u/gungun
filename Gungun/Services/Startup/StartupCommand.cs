namespace Gungun.Services.Startup;

/// <summary>
/// The two pieces of Windows' start-up bookkeeping that can be decided without touching Windows:
/// how the command line is spelled, and how the "switched off in Task Manager" record reads.
/// </summary>
/// <remarks>
/// Windows keeps two things per start-up entry. The command itself lives in
/// <c>HKCU\Software\Microsoft\Windows\CurrentVersion\Run</c> as a value whose name is the entry's
/// name. Whether the user has switched that entry off - in Task Manager's Startup tab, or in
/// Settings under Apps &gt; Startup - is a separate binary record under
/// <c>...\Explorer\StartupApproved\Run</c>, and deleting the command is not how that is undone: a
/// disabled entry keeps its command and gains a record. So a toggle that only looked at the Run
/// value would claim Gungun starts when Windows has been told not to run it.
/// </remarks>
public static class StartupCommand
{
    /// <summary>
    /// The name the entry is filed under, which is what Task Manager and Settings show the user.
    /// It is the brand, so it is not translated.
    /// </summary>
    public const string ValueName = "Gungun";

    /// <summary>
    /// The command a Run value should carry for an executable at <paramref name="exePath"/>.
    /// Quoted, because the installer puts Gungun under a path that has a space in it and Windows
    /// splits an unquoted Run value at the first one.
    /// </summary>
    /// <remarks>
    /// A path containing a double quote cannot be represented in a Run value at all, and no real
    /// Windows path can contain one, so the path is left alone rather than mangled into something
    /// that would silently point elsewhere.
    /// </remarks>
    public static string Quote(string? exePath)
    {
        if (string.IsNullOrWhiteSpace(exePath))
        {
            return string.Empty;
        }

        var path = exePath.Trim();
        if (path.Length > 1 && path[0] == '"' && path[^1] == '"')
        {
            return path;
        }

        return path.IndexOf('"') >= 0 ? path : "\"" + path + "\"";
    }

    /// <summary>
    /// Whether the start-up approval record says "do not run this". Windows writes a 12-byte blob
    /// whose first byte is even while the entry may run (0x02 for a fresh entry, 0x06 once Task
    /// Manager has recorded a boot) and odd once it has been switched off (0x03, 0x07). No record
    /// at all means nobody has switched it off.
    /// </summary>
    public static bool IsBlocked(byte[]? approval)
    {
        if (approval is null || approval.Length == 0)
        {
            return false;
        }

        return (approval[0] & 1) != 0;
    }
}
