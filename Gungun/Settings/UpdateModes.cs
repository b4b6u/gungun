using System;

namespace Gungun.Settings;

/// <summary>
/// How updates arrive. Two values, and only two, because a third - "ask every time" - is what
/// Manual already means now that the question is asked in Settings rather than over the notch.
/// </summary>
public static class UpdateModes
{
    /// <summary>Download quietly in the background, install on the next clean exit.</summary>
    public const string Automatic = "automatic";

    /// <summary>Check quietly, but download and install only when asked. The shipping default.</summary>
    public const string Manual = "manual";

    /// <summary>Anything unrecognised - a hand-edited file, an older build - means manual.</summary>
    public static string Normalize(string? mode) =>
        string.Equals(mode?.Trim(), Automatic, StringComparison.OrdinalIgnoreCase)
    ? Automatic
    : Manual;

    public static bool IsAutomatic(string? mode) =>
        string.Equals(Normalize(mode), Automatic, StringComparison.Ordinal);
}