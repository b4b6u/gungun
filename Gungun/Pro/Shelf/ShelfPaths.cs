namespace Gungun.Pro.Shelf;

/// <summary>
/// What one drop is allowed to put on the shelf. Kept free of WinRT and of the file system so the
/// rules - one entry per path, nothing that has already been deleted - can be tested without a
/// window or a disk.
/// </summary>
internal static class ShelfPaths
{
    /// <summary>
    /// The paths worth keeping out of a drop, in the order they were dropped. Windows paths ignore
    /// case, so the same file dragged twice - once from Explorer, once from a dialog - is one entry.
    /// </summary>
    internal static IReadOnlyList<string> Admit(IEnumerable<string?> candidates, Func<string, bool> exists)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var admitted = new List<string>();

        foreach (var candidate in candidates)
        {
            var path = (candidate ?? string.Empty).Trim();

            if (path.Length == 0 || !seen.Add(path) || !exists(path))
            {
                continue;
            }

            admitted.Add(path);
        }

        return admitted;
    }
}
