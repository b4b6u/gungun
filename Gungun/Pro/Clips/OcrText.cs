namespace Gungun.Pro.Clips;

/// <summary>
/// Turning a recognizer's lines into the text an image card offers. Kept free of WinRT so the rule
/// that decides whether a shot has any text at all - the rule that shows or hides "Copy Text" - can
/// be tested without an OCR engine.
/// </summary>
internal static class OcrText
{
    /// <summary>
    /// Below this a "result" is noise: one stray glyph or two letters of a toolbar icon. Handing
    /// that to the clipboard and calling it text is worse than saying nothing.
    /// </summary>
    internal const int MinimumLength = 3;

    /// <summary>
    /// Joins the recognized lines. A screenshot of a paragraph carries its line breaks, so the
    /// copied text keeps the shape it was read in rather than running together.
    /// </summary>
    internal static string Compose(IEnumerable<string?> lines)
    {
        var kept = new List<string>();

        foreach (var line in lines)
        {
            var trimmed = (line ?? string.Empty).Trim();
            if (trimmed.Length > 0)
            {
                kept.Add(trimmed);
            }
        }

        return string.Join(Environment.NewLine, kept);
    }

    internal static bool IsWorthKeeping(string? text) =>
        (text ?? string.Empty).Trim().Length >= MinimumLength;

    /// <summary>One line for a tooltip: the first line of the shot, shortened to fit a card.</summary>
    internal static string Summary(string? text, int maxLength = 64)
    {
        var source = (text ?? string.Empty).Trim();
        if (source.Length == 0)
        {
            return string.Empty;
        }

        var firstLine = source.Split('\n')[0].Trim();

        return firstLine.Length <= maxLength ? firstLine : firstLine[..maxLength].TrimEnd() + "…";
    }
}
