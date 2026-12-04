namespace Gungun.Settings;

/// <summary>
/// The ids the appearance page can store. Kept free of WinUI types so the settings model, the
/// ViewModel and the tests can use them without loading XAML; the actual colours live in
/// <see cref="Services.AppearanceService"/>.
/// </summary>
public static class AppearanceIds
{
    /// <summary>The pre-appearance default. Still accepted so an older settings file keeps its black.</summary>
    public const string Ink = "ink";

    public const string Red = "red";
    public const string Orange = "orange";
    public const string Green = "green";
    public const string Sky = "sky";
    public const string Blue = "blue";
    public const string Purple = "purple";
    public const string Pink = "pink";

    /// <summary>The user's own colour, stored as hex in <c>WorkspaceSettings.AccentCustom</c>.</summary>
    public const string Custom = "custom";

    public const string DefaultAccent = Blue;

    /// <summary>The swatches, in the order the picker draws them.</summary>
    public static readonly string[] Accents = { Red, Orange, Green, Sky, Blue, Purple, Pink };

    public const string System = "system";
    public const string Light = "light";
    public const string Dark = "dark";

    public const string DefaultMode = System;

    /// <summary>How much of the window material the shell lets through.</summary>
    public const string Glass = "glass";
    public const string Solid = "solid";
    public const string Minimal = "minimal";

    /// <summary>The glassmorphism finish: clearest fill, lit rim, sheen across the corners.</summary>
    public const string Liquid = "liquidglass";

    public const string DefaultStyle = Liquid;

    public static readonly string[] Styles = { Glass, Solid, Minimal, Liquid };

    /// <summary>Where the folded pill is: always on screen, after the top edge is touched, or never.</summary>
    public const string PillAlways = "always";

    public const string PillOnHover = "hover";
    public const string PillNever = "never";

    public static readonly string[] PillModes = { PillAlways, PillOnHover, PillNever };

    public static string NormalizePillMode(string? id) =>
        id is not null && Array.Exists(PillModes, known => string.Equals(known, id, StringComparison.OrdinalIgnoreCase))
            ? id.ToLowerInvariant()
            : PillOnHover;

    /// <summary>The notch shape, kept as an id so the window can be told apart from its behaviour.</summary>
    public const string Notch = "notch";

    public const string Windowed = "windowed";

    public const string Floating = "floating";

    public const string DefaultWindowMode = Notch;

    public static readonly string[] WindowModes = { Notch, Windowed, Floating };

    public static bool IsCustomAccent(string? id) =>
        string.Equals(id, Custom, StringComparison.OrdinalIgnoreCase);

    public static bool IsKnownAccent(string? id) =>
        id is not null
        && (string.Equals(id, Ink, StringComparison.OrdinalIgnoreCase)
            || Array.Exists(Accents, known => string.Equals(known, id, StringComparison.OrdinalIgnoreCase)));

    /// <summary>
    /// The picker's seven colours, or the default. The palette before the split-pane settings
    /// (ink, sage, lavender, mustard, steel) has no swatch any more, so those files migrate to
    /// the default rather than keeping an accent the page cannot show or tick.
    /// </summary>
    public static string NormalizeAccent(string? id) =>
        IsCustomAccent(id)
            ? Custom
            : id is not null && Array.Exists(Accents, known => string.Equals(known, id, StringComparison.OrdinalIgnoreCase))
                ? id.ToLowerInvariant()
                : DefaultAccent;

    /// <summary>Anything hand-edited or from a future build wears the system theme again.</summary>
    public static string NormalizeMode(string? id) =>
        string.Equals(id, Light, StringComparison.OrdinalIgnoreCase) ? Light
        : string.Equals(id, Dark, StringComparison.OrdinalIgnoreCase) ? Dark
        : System;

    public static string NormalizeStyle(string? id) =>
        id is not null && Array.Exists(Styles, known => string.Equals(known, id, StringComparison.OrdinalIgnoreCase))
            ? id.ToLowerInvariant()
            : DefaultStyle;

    public static string NormalizeWindowMode(string? id) =>
        id is not null && Array.Exists(WindowModes, known => string.Equals(known, id, StringComparison.OrdinalIgnoreCase))
            ? id.ToLowerInvariant()
            : DefaultWindowMode;
}
