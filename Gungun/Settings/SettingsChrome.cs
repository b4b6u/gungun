using System;
using System.Collections.Generic;
using System.Linq;

namespace Gungun.Settings;

/// <summary>What one rail row wears: the colour of its tile, the glyph on it, and its one-liner.</summary>
public sealed record SettingsChrome(string Id, ThemeColor Accent, SettingsGlyph Glyph, string Subtitle);

/// <summary>A tile's fill and the ink that sits on it, already solved against each other.</summary>
public readonly record struct SettingsTile(ThemeColor Background, ThemeColor Ink)
{
    /// <summary>WCAG contrast between the glyph and the tile it is drawn on.</summary>
    public double Contrast => Ink.Contrast(Background);
}

/// <summary>
/// The rail's catalogue: one row per settings section, with the vivid tile the reference design
/// gives each of them. Data only - no WinUI types - so the colours can be measured in tests rather
/// than eyeballed on a screenshot.
/// </summary>
/// <remarks>
/// The tiles are saturated on purpose; that is what makes the rail scannable. A saturated tile does
/// not automatically carry a white glyph, though - white on the amber tile is 1.4:1 - so the ink is
/// solved per tile instead of assumed. <see cref="GlyphFloor"/> is the WCAG floor for graphics,
/// not text.
/// </remarks>
public static class SettingsChromeCatalogue
{
    /// <summary>WCAG 1.4.11: non-text graphics stop at 3:1, and a glyph is a graphic.</summary>
    public const double GlyphFloor = 3.0;

    /// <summary>The ink a pale tile takes: near-black, because pure black on yellow reads as a hole.</summary>
    private static readonly ThemeColor DarkInk = ThemeColor.Rgb(0x0B0B0C);

    /// <summary>
    /// The rail, in the order it is drawn. "support" is first because it is the row the reference
    /// puts under the profile, above the first group.
    /// </summary>
    public static readonly IReadOnlyList<SettingsChrome> All = new[]
    {
        new SettingsChrome("support", ThemeColor.Rgb(0xFF2D55), SettingsGlyph.Heart, "Where the money goes, and how to add to it."),
        new SettingsChrome("general", ThemeColor.Rgb(0x8E8E93), SettingsGlyph.Gear, "How the notch opens, its shortcut and the end of day."),
        new SettingsChrome("shell", ThemeColor.Rgb(0x8DBA98), SettingsGlyph.Notch, "The notch itself: its finish, its clarity and where it sits."),
        new SettingsChrome("appearance", ThemeColor.Rgb(0xBF5AF2), SettingsGlyph.Palette, "The colour, the palette and the type."),
        new SettingsChrome("language", ThemeColor.Rgb(0x5AC8FA), SettingsGlyph.Globe, "The language Gungun speaks, out of thirty-two."),
        new SettingsChrome("focus", ThemeColor.Rgb(0x5E5CE6), SettingsGlyph.Timer, "Session length, chimes and the expiry tray."),
        new SettingsChrome("workspace", ThemeColor.Rgb(0x0A84FF), SettingsGlyph.Dashboard, "The cards, their colours and their order."),
        new SettingsChrome("tasks", ThemeColor.Rgb(0x30B0C7), SettingsGlyph.Checklist, "How tasks are read and grouped."),
        new SettingsChrome("sync", ThemeColor.Rgb(0x8E8E93), SettingsGlyph.Cloud, "Where your data does and does not go."),
        new SettingsChrome("phone", ThemeColor.Rgb(0x64D2FF), SettingsGlyph.Phone, "A companion for Android and iPhone."),
        new SettingsChrome("clips", ThemeColor.Rgb(0x34C759), SettingsGlyph.Clip, "Screenshots and copied images."),
        new SettingsChrome("ai", ThemeColor.Rgb(0x30D158), SettingsGlyph.Bot, "The local server AI clients talk to."),
        new SettingsChrome("calendars", ThemeColor.Rgb(0xFF9F0A), SettingsGlyph.Calendar, "Linking Google or Microsoft."),
        new SettingsChrome("privacy", ThemeColor.Rgb(0xFFD60A), SettingsGlyph.Shield, "Microphone, database and updates."),
        new SettingsChrome("shortcuts", ThemeColor.Rgb(0x636366), SettingsGlyph.Keyboard, "The gestures that open and close the notch."),
        new SettingsChrome("touchpad", ThemeColor.Rgb(0x48484B), SettingsGlyph.Touchpad, "Sliding the pad's edges for brightness and volume."),
        new SettingsChrome("updates", ThemeColor.Rgb(0x30D158), SettingsGlyph.Update, "The build you are on, and how new ones arrive."),
    };

    /// <summary>
    /// The row's one-liner in the active language, with the catalogue's English as the fallback, so
    /// an untranslated section keeps its sentence instead of going blank.
    /// </summary>
    public static string SubtitleOf(string id) =>
        Gungun.Localization.Strings.Get($"settings.section.{id}.subtitle", For(id)?.Subtitle ?? string.Empty);

    /// <summary>The row for a section, or null for an id that has no rail entry.</summary>
    public static SettingsChrome? For(string id) =>
        All.FirstOrDefault(row => string.Equals(row.Id, id, StringComparison.Ordinal));

    /// <summary>
    /// The tile a row wears and the ink its glyph is drawn in. White is the default, because a white
    /// glyph on a saturated tile is the look the rail is for; it only steps aside for near-black
    /// where white would sink - the amber, lime and cyan tiles, which white cannot carry.
    /// </summary>
    /// <remarks>
    /// Nothing is darkened to make this work, and nothing needs to be. Every colour carries one of
    /// the two inks at 4.4:1 or better, so a tile keeps the colour it was given and the glyph is
    /// solved against it.
    /// </remarks>
    public static SettingsTile Tile(ThemeColor accent)
    {
        var background = accent.Opaque();
        var ink = ThemeColor.White.Contrast(background) >= GlyphFloor ? ThemeColor.White : DarkInk;

        return new SettingsTile(background, ink);
    }

    /// <summary>The rail's tile colours, for the tests that measure every one of them.</summary>
    public static IEnumerable<SettingsTile> Tiles() => All.Select(row => Tile(row.Accent));
}
