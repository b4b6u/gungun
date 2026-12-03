namespace Gungun.Settings;

/// <summary>
/// The ids a palette can have. Kept free of WinUI types so the settings model and the tests can use
/// them without loading XAML; <see cref="Services.AppTheme"/> owns the actual colours.
/// </summary>
public static class ThemeIds
{
    /// <summary>Frosted glass cards in four cool tints. The shipping palette.</summary>
    public const string Glass = "glass";

    public const string Graphite = "graphite";
    public const string Meadow = "meadow";
    public const string Sunset = "sunset";
    public const string Midnight = "midnight";

    /// <summary>The look a fresh install opens on.</summary>
    public const string Default = Glass;

    public static readonly string[] All = { Glass, Graphite, Meadow, Sunset, Midnight };

    public static bool IsKnown(string? id) =>
        id is not null && Array.Exists(All, known => string.Equals(known, id, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Anything hand-edited or from an older build falls back to the shipping look. `paper` was the
    /// original pastel palette and is retired; a settings file that still names it lands on Glass.
    /// </summary>
    public static string Normalize(string? id) =>
        string.Equals(id?.Trim(), "paper", StringComparison.OrdinalIgnoreCase)
            ? Glass
            : IsKnown(id) ? id!.Trim().ToLowerInvariant() : Default;
}
