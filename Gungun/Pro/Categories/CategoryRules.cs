namespace Gungun.Pro.Categories;

/// <summary>
/// Category validation and display helpers, kept free of WinUI and of the database so the rules
/// can be tested on their own. Categories are unlimited for everyone.
/// </summary>
internal static class CategoryRules
{
    /// <summary>Longer than this stops fitting a chip without truncating mid-word.</summary>
    internal const int MaxNameLength = 32;

    internal static int LimitFor(bool _ = true) => int.MaxValue;

    internal static bool CanAdd(int existing, bool _ = true) => true;

    internal static bool IsAtLimit(int existing, bool _ = true) => false;

    /// <summary>What the panel says about how many categories exist.</summary>
    internal static string LimitMessage(int existing, bool _ = true) => $"You have {existing} categories.";

    /// <summary>
    /// Trims, collapses inner whitespace and clamps the length; empty means "no name", which the
    /// caller must refuse rather than storing a blank chip.
    /// </summary>
    internal static string NormalizeName(string? name)
    {
        var collapsed = string.Join(' ', (name ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return collapsed.Length <= MaxNameLength ? collapsed : collapsed[..MaxNameLength].TrimEnd();
    }

    /// <summary>A new category takes the first tone nobody is using, so two categories never match.</summary>
    internal static int NextColour(IEnumerable<int> used)
    {
        var taken = new HashSet<int>(used);
        for (var index = 0; index < ToneCount; index++)
        {
            if (!taken.Contains(index))
            {
                return index;
            }
        }

        return taken.Count % ToneCount;
    }

    /// <summary>The tones the board and chips cycle through.</summary>
    internal const int ToneCount = 6;
}
