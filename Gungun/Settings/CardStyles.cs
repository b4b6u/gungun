namespace Gungun.Settings;

/// <summary>
/// How a card is drawn. Two styles, both built from the same four-colour palette: liquid glass
/// (default) and solid paper. Kept free of WinUI types so the settings model and the tests can use
/// the ids without loading XAML.
/// </summary>
public static class CardStyles
{
    /// <summary>Frosted, translucent cards with a specular rim. The shipping style.</summary>
    public const string Liquid = "liquid";

    /// <summary>Opaque cards with a stronger paper grain.</summary>
    public const string Solid = "solid";

    public const string Default = Liquid;

    public static readonly string[] All = { Liquid, Solid };

    public static bool IsKnown(string? id) =>
        id is not null && Array.Exists(All, known => string.Equals(known, id, StringComparison.OrdinalIgnoreCase));

    public static string Normalize(string? id) => IsKnown(id) ? id!.ToLowerInvariant() : Default;

    public static string NameOf(string? id) =>
        string.Equals(Normalize(id), Solid, StringComparison.Ordinal) ? "Solid paper" : "Liquid glass";
}
