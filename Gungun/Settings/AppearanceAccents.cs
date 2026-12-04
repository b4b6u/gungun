using System;
using System.Collections.Generic;
using System.Linq;

namespace Gungun.Settings;

/// <summary>
/// The eight accents the appearance page offers, as WinUI-free colours. They live here rather than
/// in the service so the contrast audits can measure every accent's shell tint without a window.
/// </summary>
public static class AppearanceAccents
{
    private static readonly Dictionary<string, (string Name, ThemeColor Color)> Map =
        new(StringComparer.OrdinalIgnoreCase)
        {
            [AppearanceIds.Ink] = ("Ink", ThemeColor.Rgb(0x101216)),
            [AppearanceIds.Red] = ("Red", ThemeColor.Rgb(0xFF453A)),
            [AppearanceIds.Orange] = ("Orange", ThemeColor.Rgb(0xFF9F0A)),
            [AppearanceIds.Green] = ("Green", ThemeColor.Rgb(0x30D158)),
            [AppearanceIds.Sky] = ("Sky blue", ThemeColor.Rgb(0x64D2FF)),
            [AppearanceIds.Blue] = ("Royal blue", ThemeColor.Rgb(0x0A84FF)),
            [AppearanceIds.Purple] = ("Purple", ThemeColor.Rgb(0xBF5AF2)),
            [AppearanceIds.Pink] = ("Pink", ThemeColor.Rgb(0xFF375F)),
        };

    /// <summary>The swatches the picker draws, in order, plus the legacy ink default.</summary>
    public static IReadOnlyList<string> Order =>
        new[] { AppearanceIds.Ink }.Concat(AppearanceIds.Accents).ToArray();

    public static string NameOf(string id) =>
        AppearanceIds.IsCustomAccent(id)
            ? "Custom"
            : Map.TryGetValue(id, out var entry) ? entry.Name : "Ink";

    public static ThemeColor ColorOf(string? id) =>
        id is not null && Map.TryGetValue(id, out var entry) ? entry.Color : Map[AppearanceIds.Ink].Color;

    /// <summary>
    /// The colour behind an accent id: the named swatch, or the user's own when the id is custom.
    /// An unreadable hex falls back to the default accent rather than to black - a settings file
    /// edited by hand should not be able to turn the shell into a void.
    /// </summary>
    public static ThemeColor Resolve(string? id, string? customHex) =>
        AppearanceIds.IsCustomAccent(id) ? Parse(customHex) ?? ColorOf(AppearanceIds.DefaultAccent) : ColorOf(id);

    /// <summary>#RRGGBB or #AARRGGBB, as typed into settings.json or handed back by the picker.</summary>
    public static ThemeColor? Parse(string? hex)
    {
        var text = (hex ?? string.Empty).Trim().TrimStart('#');
        if (text.Length is not (6 or 8) || !text.All(Uri.IsHexDigit))
        {
            return null;
        }

        var value = Convert.ToUInt32(text, 16);
        return text.Length == 6
            ? new ThemeColor((byte)(value >> 16), (byte)(value >> 8), (byte)value, 0xFF)
            : new ThemeColor((byte)(value >> 16), (byte)(value >> 8), (byte)value, (byte)(value >> 24));
    }

    /// <summary>The hex a colour is stored as, without an alpha channel.</summary>
    public static string ToHex(ThemeColor color) =>
        $"#{color.R:X2}{color.G:X2}{color.B:X2}";

    /// <summary>
    /// The ink that reads on top of an accent swatch: white where the swatch is dark enough, the
    /// page's own near-black where it is not. Sky, green and orange are far too light to carry white.
    /// </summary>
    public static ThemeColor InkOn(string? id, string? customHex = null)
    {
        var accent = Resolve(id, customHex);
        return accent.Contrast(ThemeColor.White) >= AppearanceComposition.TextContrast
            ? ThemeColor.White
            : ThemeColor.Rgb(0x0A0A0A);
    }

    /// <summary>
    /// The paint the shell tint is made of: the accent pulled most of the way to black, or the
    /// finish's own ink. The alpha is decided later, by
    /// <see cref="AppearanceComposition.ShellTintAlpha"/>.
    /// </summary>
    public static ThemeColor ShellPaint(string? style, string? accent, string? customHex = null)
    {
        if (string.Equals(style, AppearanceIds.Solid, StringComparison.OrdinalIgnoreCase))
        {
            // Solid never lets the backdrop through, so the paint is the black bar itself.
            return ThemeColor.Black;
        }

        if (string.Equals(style, AppearanceIds.Liquid, StringComparison.OrdinalIgnoreCase))
        {
            return ThemeColor.Rgb(0x0A0D12);
        }

        if (string.Equals(style, AppearanceIds.Minimal, StringComparison.OrdinalIgnoreCase))
        {
            return ThemeColor.Rgb(0x040508);
        }

        var accentColor = Resolve(accent, customHex);
        return new ThemeColor(
            (byte)Math.Round(accentColor.R * 0.16),
            (byte)Math.Round(accentColor.G * 0.16),
            (byte)Math.Round(accentColor.B * 0.16),
            0xFF);
    }
}
