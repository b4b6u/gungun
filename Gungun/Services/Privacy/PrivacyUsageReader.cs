using Microsoft.Win32;

namespace Gungun.Services.Privacy;

/// <summary>
/// Reads the capability stamps Windows writes under <c>CapabilityAccessManager\ConsentStore</c>,
/// one tree per device class, one subkey per app that has ever touched it.
/// </summary>
/// <remarks>
/// There is no WinRT event for "something just opened the microphone", so this is a read rather
/// than a subscription; <see cref="PrivacyMonitor"/> does it off the UI thread on a timer. The
/// tree is flat for packaged apps and nests one level deeper for desktop ones
/// (<c>NonPackaged\C:#…\app.exe</c> on some builds, straight under the root on others), so the
/// walk is bounded by depth rather than by a fixed key name.
/// </remarks>
internal static class PrivacyUsageReader
{
    private const string ConsentStore =
        @"SOFTWARE\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore";

    private const string Microphone = "microphone";
    private const string Webcam = "webcam";

    /// <summary>Deep enough for NonPackaged trees, shallow enough to stay a handful of keys.</summary>
    private const int MaxDepth = 3;

    internal static bool MicrophoneInUse() => InUse(Microphone);

    internal static bool CameraInUse() => InUse(Webcam);

    /// <summary>
    /// True while any app under <paramref name="capability"/> has an open session. Throws only on
    /// a genuine access failure - an absent key simply means nothing has ever asked.
    /// </summary>
    internal static bool InUse(string capability)
    {
        using var root = Registry.CurrentUser.OpenSubKey($@"{ConsentStore}\{capability}");
        return root is not null && AnyLive(root, MaxDepth);
    }

    private static bool AnyLive(RegistryKey key, int depth)
    {
        if (PrivacyUsage.IsLive(Stamp(key)))
        {
            return true;
        }

        if (depth <= 0)
        {
            return false;
        }

        foreach (var name in key.GetSubKeyNames())
        {
            using var child = key.OpenSubKey(name);
            if (child is not null && AnyLive(child, depth - 1))
            {
                return true;
            }
        }

        return false;
    }

    private static UsageStamp Stamp(RegistryKey key) =>
        PrivacyUsage.Stamp(
            key.GetValue("LastUsedTimeStart", null, RegistryValueOptions.DoNotExpandEnvironmentNames),
            key.GetValue("LastUsedTimeStop", null, RegistryValueOptions.DoNotExpandEnvironmentNames));
}
