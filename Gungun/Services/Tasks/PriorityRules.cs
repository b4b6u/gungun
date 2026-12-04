using Gungun.Data.Entities;

using Gungun.Localization;
namespace Gungun.Services.Tasks;

/// <summary>
/// How a priority is written, drawn and coloured. The glyph is one flag for all four levels; the
/// colour is what carries the urgency, so the flag never has to be read twice.
/// </summary>
internal static class PriorityRules
{
    internal const char FlagGlyph = (char)0xE7C1;

    internal static string Label(TaskPriority priority) => priority switch
    {
        TaskPriority.Immediate => Strings.Get("priority.immediate", "Immediate"),
        TaskPriority.High => Strings.Get("priority.high", "High"),
        TaskPriority.Medium => Strings.Get("priority.medium", "Medium"),
        _ => Strings.Get("priority.low", "Low"),
    };

    /// <summary>The palette resource whose brush paints the flag for this level.</summary>
    internal static string BrushKey(TaskPriority priority) => priority switch
    {
        TaskPriority.Immediate => "GungunDangerBrush",
        TaskPriority.High => "GungunDangerBrush",
        TaskPriority.Medium => "GungunInkBrush",
        _ => "GungunInkMutedBrush",
    };

    /// <summary>Only urgent work earns a flag on the row; Medium and Low stay quiet.</summary>
    internal static bool ShowsFlag(TaskPriority priority) =>
        priority is TaskPriority.Immediate or TaskPriority.High;

    /// <summary>Reads "high", "urgent", "!!" and friends; null when the word is not a priority.</summary>
    internal static TaskPriority? Parse(string? word) => (word ?? string.Empty).Trim().ToLowerInvariant() switch
    {
        "immediate" or "now" or "urgent" or "asap" => TaskPriority.Immediate,
        "high" or "hi" or "important" => TaskPriority.High,
        "medium" or "med" or "normal" => TaskPriority.Medium,
        "low" or "someday" or "later" => TaskPriority.Low,
        _ => null,
    };

    /// <summary>The levels in the order a menu should list them: most urgent first.</summary>
    internal static IReadOnlyList<TaskPriority> All { get; } = new[]
    {
        TaskPriority.Immediate,
        TaskPriority.High,
        TaskPriority.Medium,
        TaskPriority.Low,
    };
}
