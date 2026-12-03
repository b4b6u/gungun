using System;

namespace Gungun.Services;

/// <summary>
/// The allowlist for everything Gungun hands to the shell.
///
/// <see cref="System.Diagnostics.Process.Start(System.Diagnostics.ProcessStartInfo)"/> with
/// <c>UseShellExecute</c> is the sharpest edge in the app: whatever string reaches it is executed by
/// Windows with the user's own rights, and a <c>file://</c>, <c>javascript:</c>, <c>shell:</c> or
/// bare <c>.exe</c> target would be a command runner rather than a link opener. Every target is
/// therefore checked here first, against a list that is exactly as long as the features need:
///
///   https:        release notes, source repository, provider sign-in pages
///   mailto:       the bug-report address
///   ms-settings:  the microphone privacy page
///   explorer.exe  the data folder, opened with a quoted path as its only argument
///
/// Anything else - http, file, ftp, javascript, vbscript, shell, a UNC path, a program name, an
/// absolute executable path - is refused and logged instead of launched. Kept free of WinUI types so
/// the check is covered by the plain <c>dotnet test</c> suite.
/// </summary>
internal static class ShellTarget
{
    /// <summary>The only executable name Gungun ever starts, with the data folder as its argument.</summary>
    internal const string Explorer = "explorer.exe";

    internal static bool IsAllowed(string? target)
    {
        if (string.IsNullOrWhiteSpace(target))
        {
            return false;
        }

        // Plain name match, not a path: "explorer.exe" only, never "C:\...\explorer.exe" or
        // "explorer.exe --evil", which the arguments parameter is for and which the caller controls.
        if (target.Equals(Explorer, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (!Uri.TryCreate(target, UriKind.Absolute, out var uri))
        {
            return false;
        }

        return uri.Scheme switch
        {
            "https" => true,
            "mailto" => true,
            "ms-settings" => true,
            _ => false
        };
    }
}
