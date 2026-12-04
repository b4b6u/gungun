using System.IO;

namespace Gungun.Services;

/// <summary>
/// Where the app keeps its files, and whether this run is allowed to touch the real ones.
/// </summary>
/// <remarks>
/// Every store used to spell out <c>%LOCALAPPDATA%\Gungun</c> for itself - ten copies of the same
/// two lines - which meant there was no single place to answer "keep this run away from my data".
/// Taking screenshots for a README is exactly that situation: the shots must show a plausible
/// workspace, and they must not show anybody's real tasks, clips or notes.
///
/// Demo mode answers it by denial rather than by masking: the whole data root moves to
/// <c>%LOCALAPPDATA%\Gungun\demo</c>, so the real database is never opened, never locked, and never
/// written. Nothing is copied into the demo folder either - it starts empty and is seeded with
/// invented content on first use.
/// </remarks>
internal static class AppData
{
    private const string FolderName = "Gungun";
    private const string DemoFolderName = "demo";
    private const string DemoVariable = "GUNGUN_DEMO";

    private static readonly Lazy<bool> Demo = new(() => DemoToggle.IsOn(
        Environment.GetEnvironmentVariable(DemoVariable),
        Environment.GetCommandLineArgs()));

    /// <summary>The folder this run reads and writes.</summary>
    internal static string Root { get; } = Resolve();

    /// <summary>Whether this run is a demonstration: invented data, throwaway settings.</summary>
    internal static bool IsDemo => Demo.Value;

    /// <summary>A file inside <see cref="Root"/>.</summary>
    internal static string File(string name) => Path.Combine(Root, name);

    private static string Resolve()
    {
        var local = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            FolderName);

        return IsDemo ? Path.Combine(local, DemoFolderName) : local;
    }
}

/// <summary>The rule behind <see cref="AppData.IsDemo"/>, kept apart so it can be tested.</summary>
internal static class DemoToggle
{
    internal const string Argument = "--demo";

    /// <summary>True when the environment variable or a command-line switch asks for demo mode.</summary>
    internal static bool IsOn(string? variable, IReadOnlyList<string>? arguments)
    {
        if (variable is not null)
        {
            var value = variable.Trim();
            if (value.Equals("1", StringComparison.OrdinalIgnoreCase)
                || value.Equals("true", StringComparison.OrdinalIgnoreCase)
                || value.Equals("yes", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        if (arguments is null)
        {
            return false;
        }

        foreach (var argument in arguments)
        {
            if (string.Equals(argument?.Trim(), Argument, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
