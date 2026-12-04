namespace Gungun.Pro.Categories;

/// <summary>
/// The flag a category chip carries. Chosen from the name so a category called "Work" gets a
/// briefcase without asking, and stored with the category so a renamed "Work" keeps its icon.
/// </summary>
internal static class CategoryGlyphs
{
    internal const char Fallback = (char)0xE8EC;

    private static readonly (string[] Words, char Glyph)[] Known =
    {
        (new[] { "work", "job", "office", "client", "project" }, (char)0xE821),
        (new[] { "home", "house", "chores", "cleaning", "garden" }, (char)0xE80F),
        (new[] { "health", "gym", "fitness", "doctor", "medical", "sleep" }, (char)0xE95E),
        (new[] { "shipping", "delivery", "order", "orders", "post", "parcel" }, (char)0xE7B8),
        (new[] { "money", "finance", "bills", "budget", "tax" }, (char)0xE8C7),
        (new[] { "study", "school", "course", "reading", "learn" }, (char)0xE7BE),
        (new[] { "people", "family", "friends", "social", "calls" }, (char)0xE77B),
        (new[] { "travel", "trip", "flight", "holiday" }, (char)0xE707),
    };

    /// <summary>A glyph for a category name, or the plain tag when nothing matches.</summary>
    internal static char For(string? name)
    {
        var lowered = (name ?? string.Empty).Trim().ToLowerInvariant();
        if (lowered.Length == 0)
        {
            return Fallback;
        }

        foreach (var (words, glyph) in Known)
        {
            foreach (var word in words)
            {
                if (lowered.Contains(word, StringComparison.Ordinal))
                {
                    return glyph;
                }
            }
        }

        return Fallback;
    }
}
