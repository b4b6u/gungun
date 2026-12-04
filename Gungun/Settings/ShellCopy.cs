using System;

namespace Gungun.Settings;

/// <summary>
/// The sentence the shell page shows about the card clarity slider, derived from the same maths that
/// decides the value.
/// </summary>
/// <remarks>
/// Written as a function of the solver rather than as typed prose, because the numbers in the prose
/// were the thing that kept going wrong: a note in the source claimed clarity "bottoms out at 16 %"
/// long after that stopped being true, and the same figure had been copied into three places. Here
/// the sentence and the value cannot disagree, because the sentence is built from the value.
/// </remarks>
public static class ShellCopy
{
    /// <summary>How much of a clear card is frost rather than the desktop, as a percentage.</summary>
    public static int CardFrostPercent(WorkspaceSettings settings) =>
        (int)Math.Round(AppearanceComposition.CardVeil * 100);

    /// <summary>The line under the card transparency slider.</summary>
    public static string CardClarityHint(WorkspaceSettings settings)
    {
        if (!settings.CardGlass || string.Equals(settings.AppStyle, AppearanceIds.Solid, StringComparison.OrdinalIgnoreCase))
        {
            return "Transparent cards are off: every card is solid whatever the slider says.";
        }

        var percent = CardFrostPercent(settings);
        return $"Cards are frosted rather than cut out: at full clarity {percent}% of a card is a milky "
            + "veil, so the desktop's colours come through its surface and its lettering still reads.";
    }
}
