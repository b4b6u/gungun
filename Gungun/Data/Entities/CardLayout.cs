namespace Gungun.Data.Entities;

/// <summary>
/// One card's remembered size. The id is the card's stable name ("workspace.tasks"), not a grid
/// coordinate, so a card keeps its height when the layout around it changes.
/// </summary>
public sealed class CardLayout
{
    public string Id { get; set; } = string.Empty;

    public double Height { get; set; }

    /// <summary>Null for cards resized before widths were remembered.</summary>
    public double? Width { get; set; }

    public DateTime UpdatedAt { get; set; } = DateTime.Now;
}
