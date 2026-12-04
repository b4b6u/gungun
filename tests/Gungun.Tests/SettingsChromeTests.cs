using System;
using System.Linq;
using Gungun.Settings;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// The rail's coloured tiles: every section has one, and every glyph can be read on the colour it
/// was given. The reference design is saturated on purpose, which is exactly why the ink cannot be
/// assumed to be white.
/// </summary>
public sealed class SettingsChromeTests
{
    [Fact]
    public void EverySectionInTheRailHasAColourAndAGlyph()
    {
        foreach (var section in SettingsSearchIndex.Sections)
        {
            var chrome = SettingsChromeCatalogue.For(section.Id);

            Assert.NotNull(chrome);
            Assert.Equal(section.Id, chrome!.Id);
            Assert.False(string.IsNullOrWhiteSpace(chrome.Subtitle));
        }
    }

    [Fact]
    public void EveryTileCarriesItsGlyphAtTheGraphicsFloor()
    {
        foreach (var chrome in SettingsChromeCatalogue.All)
        {
            var tile = SettingsChromeCatalogue.Tile(chrome.Accent);

            Assert.True(
                tile.Contrast >= SettingsChromeCatalogue.GlyphFloor,
                $"{chrome.Id}: {tile.Ink} on {tile.Background} is {tile.Contrast:F2}:1");
        }
    }

    [Fact]
    public void WhiteIsKeptWhereverItCanBeRead()
    {
        // The rail's look is a white glyph on a saturated tile, so white is only given up where it
        // genuinely sinks. Every row that could carry it, did.
        foreach (var chrome in SettingsChromeCatalogue.All)
        {
            var tile = SettingsChromeCatalogue.Tile(chrome.Accent);
            var whiteClears = ThemeColor.White.Contrast(tile.Background) >= SettingsChromeCatalogue.GlyphFloor;

            Assert.Equal(whiteClears, tile.Ink == ThemeColor.White);
        }
    }

    [Fact]
    public void ThePaleTilesAreTheOnesThatTakeDarkInk()
    {
        foreach (var id in new[] { "privacy", "ai", "clips", "phone", "calendars", "tasks", "shell" })
        {
            var chrome = SettingsChromeCatalogue.For(id)!;

            Assert.Equal(ThemeColor.Rgb(0x0B0B0C), SettingsChromeCatalogue.Tile(chrome.Accent).Ink);
        }

        foreach (var id in new[] { "support", "appearance", "focus", "workspace", "general" })
        {
            var chrome = SettingsChromeCatalogue.For(id)!;

            Assert.Equal(ThemeColor.White, SettingsChromeCatalogue.Tile(chrome.Accent).Ink);
        }
    }

    [Fact]
    public void AnyColourAtAllClearsTheFloorWithoutBeingDarkened()
    {
        // The two inks cross over at the worst mid-tone and still read 4.4:1 there, so no accent has
        // to be altered to carry its glyph - including ones a user could pick later.
        for (var value = 0; value <= 0xFF; value++)
        {
            var accent = ThemeColor.Rgb((uint)((value << 16) | (value << 8) | value));
            var tile = SettingsChromeCatalogue.Tile(accent);

            Assert.Equal(accent, tile.Background);
            Assert.True(tile.Contrast >= SettingsChromeCatalogue.GlyphFloor, $"grey {value}: {tile.Contrast:F2}:1");
        }
    }

    [Fact]
    public void TheGoalBlueIsReadableOnEverySurfaceItPrintsOn()
    {
        // SettingsGoalBrush (#4D9BFF) carries the percentage in the rail pill, on the pane's cards
        // and on the raised row. It is a figure people read at a glance, so it is held to body text.
        var goal = ThemeColor.Rgb(0x4D9BFF);
        var surfaces = new[]
        {
            ThemeColor.Rgb(0x1C1C1E), // SettingsCardBrush
            ThemeColor.Rgb(0x2C2C2E), // SettingsRowBrush, the selected rail pill
            ThemeColor.Rgb(0x141416), // the pane behind the cards
        };

        foreach (var surface in surfaces)
        {
            Assert.True(
                goal.Contrast(surface) >= 4.5,
                $"{goal} on {surface} is {goal.Contrast(surface):F2}:1");
        }
    }

    [Fact]
    public void TheSupportRowSitsAboveTheFirstGroup()
    {
        Assert.Equal("support", SettingsSearchIndex.Sections[0].Id);
    }

    [Fact]
    public void NoRailRowIsMissingAGlyphTheArtistDrew()
    {
        // A named glyph has to be one the drawing code knows; the switch in SettingsIconArt is the
        // list, and this mirrors it so a typo fails here rather than showing an empty tile.
        var drawn = Enum.GetValues<SettingsGlyph>();

        foreach (var chrome in SettingsChromeCatalogue.All)
        {
            Assert.Contains(chrome.Glyph, drawn);
        }
    }

    [Fact]
    public void TheCatalogueHasOneEntryPerId()
    {
        var duplicates = SettingsChromeCatalogue.All
            .GroupBy(row => row.Id)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .ToArray();

        Assert.Empty(duplicates);
    }
}
