namespace Gungun.Data.Entities;

/// <summary>
/// A bucket a task can be filed under. There is no cap on how many a workspace has. Kept
/// deliberately small - a name and a colour index - because a category is a label, not a folder.
/// </summary>
public sealed class Category
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string Name { get; set; } = string.Empty;

    /// <summary>Index into the app's chip tones, so the colour follows the theme rather than the data.</summary>
    public int Colour { get; set; }

    /// <summary>The chip's icon as a single glyph character, chosen when the category is made.</summary>
    public string Glyph { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; } = DateTime.Now;
}
