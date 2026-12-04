namespace Gungun.Data.Entities;

/// <summary>One line of the daily journal, keyed by the day the wrap-up covered.</summary>
public sealed class JournalEntry
{
    /// <summary>yyyy-MM-dd, using the day boundary the user chose.</summary>
    public string Day { get; set; } = string.Empty;

    public string Text { get; set; } = string.Empty;

    public DateTime SavedAt { get; set; } = DateTime.Now;
}
