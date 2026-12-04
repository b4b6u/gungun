using System;
using System.Collections.Generic;
using System.Linq;
using Gungun.Settings;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// Every palette is audited the way the screen composes it: text is measured against the card it
/// sits on and against the row strip painted over that card. A new palette cannot ship unless all
/// of its lettering clears the thresholds below.
/// </summary>
public class ThemeContrastTests
{
    public static IEnumerable<object[]> Palettes => ThemeCatalog.All.Select(palette => new object[] { palette });

    [Fact]
    public void Catalog_has_every_known_theme_once()
    {
        var ids = ThemeCatalog.All.Select(palette => palette.Id).ToArray();

        Assert.Equal(ThemeIds.All.Length, ids.Length);
        Assert.Equal(ids.Length, ids.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(ThemeIds.All, id => Assert.Contains(id, ids));
    }

    [Theory]
    [MemberData(nameof(Palettes))]
    public void Primary_ink_clears_AAA_on_every_card_and_row(ThemePalette palette)
    {
        foreach (var card in palette.Cards)
        {
            AssertContrast(palette, "ink on card", palette.Ink, card, 7.0);
            AssertContrast(palette, "ink on row", palette.Ink, RowOver(palette, card), 7.0);
        }
    }

    [Theory]
    [MemberData(nameof(Palettes))]
    public void Secondary_and_hint_ink_clear_their_floors(ThemePalette palette)
    {
        foreach (var card in palette.Cards)
        {
            foreach (var surface in new[] { card, RowOver(palette, card) })
            {
                AssertContrast(palette, "muted on surface", palette.InkMuted, surface, 4.5);
                AssertContrast(palette, "hint on surface", palette.InkFaint, surface, 3.0);
                AssertContrast(palette, "action on surface", palette.DeepGreen, surface, 4.5);
                AssertContrast(palette, "danger on surface", palette.Danger, surface, 4.5);
            }
        }
    }

    [Theory]
    [MemberData(nameof(Palettes))]
    public void Icons_stay_visible_on_the_quiet_chips(ThemePalette palette)
    {
        foreach (var card in palette.Cards)
        {
            // Chip labels (week filters, stepper values) are text; the transients only carry icons.
            AssertContrast(palette, "label on chip", palette.Ink, palette.Chip.Over(card), 4.5);
            AssertContrast(palette, "icon on chip hover", palette.Ink, palette.ChipHover.Over(card), 4.0);
            AssertContrast(palette, "icon on chip pressed", palette.Ink, palette.ChipPressed.Over(card), 3.0);
        }
    }

    [Theory]
    [MemberData(nameof(Palettes))]
    public void Selected_pill_carries_dark_lettering(ThemePalette palette)
    {
        AssertContrast(palette, "strong chip label", palette.ChipStrongText, palette.ChipStrong, 7.0);
    }

    [Theory]
    [MemberData(nameof(Palettes))]
    public void Shell_lettering_survives_every_shell_surface(ThemePalette palette)
    {
        AssertContrast(palette, "shell text", palette.ShellText, palette.Shell, 7.0);
        AssertContrast(palette, "shell text on tab", palette.ShellText, palette.Active, 4.5);
        AssertContrast(palette, "tab track text", palette.ShellText, palette.Track, 7.0);
        AssertContrast(palette, "muted shell text", palette.ShellTextMuted, palette.Shell, 4.5);
        AssertContrast(palette, "muted shell text on tab", palette.ShellTextMuted, palette.Active, 4.5);
    }

    [Theory]
    [MemberData(nameof(Palettes))]
    public void Switch_knob_reads_against_its_track(ThemePalette palette)
    {
        AssertContrast(palette, "switch knob", palette.ToggleKnob, palette.ToggleTrack, 3.0);

        foreach (var card in palette.Cards)
        {
            // The track also has to be findable on the row it is drawn on.
            Assert.True(
                palette.ToggleTrack.Contrast(palette.Row.Over(card)) >= 3.0,
                $"{palette.Id}: the on-track disappears into the row");
        }
    }

    [Theory]
    [MemberData(nameof(Palettes))]
    public void Text_tokens_are_opaque(ThemePalette palette)
    {
        var text = new[] { palette.Ink, palette.InkMuted, palette.InkFaint, palette.ShellText, palette.ShellTextMuted, palette.ChipStrongText };

        Assert.All(text, token => Assert.True(token.IsOpaque, $"{palette.Id}: {token} is translucent"));
    }

    [Theory]
    [MemberData(nameof(Palettes))]
    public void Ink_polarity_matches_the_cards(ThemePalette palette)
    {
        var cardLuminance = palette.Cards.Average(card => card.Luminance);

        if (cardLuminance < 0.3)
        {
            Assert.True(palette.Ink.Luminance > 0.5, $"{palette.Id}: deep cards need light ink");
        }
        else
        {
            Assert.True(palette.Ink.Luminance < 0.2, $"{palette.Id}: pastel cards need dark ink");
        }
    }

    [Theory]
    [MemberData(nameof(Palettes))]
    public void Lanes_stay_distinct(ThemePalette palette)
    {
        var cards = palette.Cards;

        for (var i = 0; i < cards.Length; i++)
        {
            for (var j = i + 1; j < cards.Length; j++)
            {
                var distance =
                    Math.Abs(cards[i].R - cards[j].R) +
                    Math.Abs(cards[i].G - cards[j].G) +
                    Math.Abs(cards[i].B - cards[j].B);

                Assert.True(distance >= 18, $"{palette.Id}: lanes {i} and {j} are too close ({cards[i]} vs {cards[j]})");
            }
        }
    }

    [Fact]
    public void Contrast_math_matches_the_wcag_reference()
    {
        Assert.Equal(21, ThemeColor.Black.Contrast(ThemeColor.White), 3);
        Assert.Equal(1, ThemeColor.White.Contrast(ThemeColor.White), 3);
        Assert.Equal(1, ThemeColor.Rgb(0x777777).Contrast(ThemeColor.Rgb(0x777777)), 3);

        // #767676 is the canonical grey that just reaches 4.5 on white.
        Assert.InRange(ThemeColor.Rgb(0x767676).Contrast(ThemeColor.White), 4.5, 4.6);
    }

    [Fact]
    public void Over_composites_the_way_the_compositor_does()
    {
        var half = ThemeColor.White.WithAlpha(0.5);
        var grey = ThemeColor.Rgb(0x000000);

        Assert.Equal(ThemeColor.Rgb(0x808080), half.Over(grey));
        Assert.True(half.Over(grey).IsOpaque);
    }

    [Fact]
    public void Ensure_contrast_only_moves_when_it_has_to()
    {
        var surface = ThemeColor.Rgb(0x9BC4A4);
        var alreadyFine = ThemeColor.Rgb(0x101010);

        Assert.Equal(alreadyFine, ThemeColor.EnsureContrast(alreadyFine, new[] { surface }, 7));

        var weak = ThemeColor.Rgb(0x6A7A6E);
        var fixedUp = ThemeColor.EnsureContrast(weak, new[] { surface }, 7);

        Assert.True(fixedUp.Contrast(surface) >= 7);
        Assert.True(fixedUp.IsOpaque);
    }

    private static ThemeColor RowOver(ThemePalette palette, ThemeColor card) => palette.Row.Over(card);

    private static void AssertContrast(
        ThemePalette palette, string what, ThemeColor foreground, ThemeColor background, double minimum)
    {
        var ratio = foreground.Contrast(background);
        Assert.True(
            ratio >= minimum,
            $"{palette.Id} ({palette.Name}): {what} {foreground} on {background} is {ratio:F2}:1, needs {minimum:F1}:1");
    }
}
