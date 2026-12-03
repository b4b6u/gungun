namespace Gungun.Services.Categories;

/// <summary>
/// Category validation and display helpers, kept free of WinUI and of the database so the rules
/// can be tested on their own. Categories are unlimited for everyone.
/// </summary>
internal static class CategoryRules
{
    /// <summary>Longer than this stops fitting a chip without truncating mid-word.</summary>
    internal const int MaxNameLength = 32;

    internal static bool CanAdd(int existing) => true;

    internal static bool IsAtLimit(int existing) => false;

    /// <summary>What the panel says about how many categories exist.</summary>
    internal static string LimitMessage(int existing) => $"You have {existing} categories.";

    /// <summary>
    /// Trims, collapses inner whitespace and clamps the length; empty means "no name", which the
    /// caller must refuse rather than storing a blank chip.
    /// </summary>
    internal static string NormalizeName(string? name)
    {
        var collapsed = string.Join(' ', (name ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return collapsed.Length <= MaxNameLength ? collapsed : collapsed[..MaxNameLength].TrimEnd();
    }
}
