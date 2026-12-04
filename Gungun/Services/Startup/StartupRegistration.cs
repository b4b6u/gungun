using System;
using System.IO;
using System.Security;
using Microsoft.Win32;

namespace Gungun.Services.Startup;

/// <summary>
/// Gungun's start-up entry, read from and written to the current user's Run key.
/// </summary>
/// <remarks>
/// The per-user Run key is the one mechanism that behaves the same in both deployments: the
/// shipped build is unpackaged (<c>WindowsPackageType=None</c>), so it has no package identity to
/// give a <c>StartupTask</c> extension to, and the packaged build's executable path in
/// <c>Program Files\WindowsApps</c> launches perfectly well from a Run value. Writing one place
/// also means the switch, Task Manager's Startup tab and Settings' Startup page are all looking at
/// the same record, which is what makes the toggle honest instead of merely persistent.
///
/// Nothing is stored in Gungun's own settings file: Windows owns this state, and a second copy
/// would be a copy that goes stale the moment the user switches the entry off in Task Manager.
/// </remarks>
public static class StartupRegistration
{
    private const string RunPath = @"Software\Microsoft\Windows\CurrentVersion\Run";

    private const string ApprovalPath =
        @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    /// <summary>The command a Run value should carry for this executable.</summary>
    public static string Command => StartupCommand.Quote(Environment.ProcessPath);

    /// <summary>Whether an entry exists at all, switched off or not.</summary>
    public static bool IsRegistered()
    {
        using var run = Registry.CurrentUser.OpenSubKey(RunPath);
        return run?.GetValue(StartupCommand.ValueName) is string command && command.Length > 0;
    }

    /// <summary>Whether Task Manager or Settings has the entry switched off.</summary>
    public static bool IsBlocked()
    {
        using var approved = Registry.CurrentUser.OpenSubKey(ApprovalPath);
        return StartupCommand.IsBlocked(approved?.GetValue(StartupCommand.ValueName) as byte[]);
    }

    /// <summary>Whether Gungun will actually start at sign-in: registered, and not switched off.</summary>
    public static bool IsEnabled() => IsRegistered() && !IsBlocked();

    /// <summary>
    /// Registers or removes the entry. Returns whether the registry ended up in the state that was
    /// asked for, so a policy that forbids Run entries is reported rather than assumed away.
    /// </summary>
    public static bool TrySet(bool enabled)
    {
        try
        {
            using var run = Registry.CurrentUser.CreateSubKey(RunPath, writable: true);
            if (run is null)
            {
                return false;
            }

            if (enabled)
            {
                run.SetValue(StartupCommand.ValueName, Command, RegistryValueKind.String);

                // Switching it back on has to undo a block as well, or the entry sits in Run and
                // still never runs. Deleting the approval record is how Windows returns to "may
                // run": the record exists only to say otherwise.
                using var approved = Registry.CurrentUser.OpenSubKey(ApprovalPath, writable: true);
                approved?.DeleteValue(StartupCommand.ValueName, throwOnMissingValue: false);
            }
            else
            {
                run.DeleteValue(StartupCommand.ValueName, throwOnMissingValue: false);

                using var approved = Registry.CurrentUser.OpenSubKey(ApprovalPath, writable: true);
                approved?.DeleteValue(StartupCommand.ValueName, throwOnMissingValue: false);
            }

            return IsEnabled() == enabled;
        }
        catch (Exception ex) when (
            ex is SecurityException or UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }
}
