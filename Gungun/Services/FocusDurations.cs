using System;
using System.Collections.Generic;
using System.Globalization;

namespace Gungun.Services;

/// <summary>
/// The focus-timer lengths a person can choose: the fixed presets in the timer's Set time menu
/// and the custom value typed into its dialog. Kept apart from the window so the parsing and
/// bounds are testable without a UI.
/// </summary>
internal static class FocusDurations
{
    internal const int MinMinutes = 1;
    internal const int MaxMinutes = 180;

    /// <summary>The preset lengths shown in the menu, in the order they appear.</summary>
    internal static readonly IReadOnlyList<int> Presets = new[] { 15, 25, 45, 50 };

    /// <summary>Keeps any requested length inside the supported 1-180 minute range.</summary>
    internal static int Clamp(int minutes) => Math.Clamp(minutes, MinMinutes, MaxMinutes);

    /// <summary>
    /// Reads a whole number of minutes from the custom dialog. Rejects empty text, signs,
    /// decimals and values outside 1-180.
    /// </summary>
    internal static bool TryParseCustom(string? text, out int minutes)
    {
        minutes = 0;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        if (!int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var value))
        {
            return false;
        }

        if (value < MinMinutes || value > MaxMinutes)
        {
            return false;
        }

        minutes = value;
        return true;
    }
}
