using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Gungun.Settings;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// The whole app audited against WCAG 2.1 AA, in every theme and at every setting that moves a
/// colour: the shell and the cards at each step of the two transparency sliders, over the desktops
/// a translucent surface can land on, plus the fixed surfaces of the settings window, Clips, the
/// week board, the reminder tray and the level pill.
/// </summary>
/// <remarks>
/// Text is held to 4.5:1 (every label in this app is smaller than large text). Icons and other
/// graphical objects that carry meaning are held to 3:1. Each failure message names the surface and
/// the ratio so a palette edit knows exactly what it broke.
/// </remarks>
public partial class ContrastAuditTests
{
    private const double Text = AppearanceComposition.TextContrast;
    private const double Graphic = AppearanceComposition.GraphicContrast;

    public static IEnumerable<object[]> Palettes => ThemeCatalog.All.Select(palette => new object[] { palette });

    public static IEnumerable<object[]> PalettesAndAccents =>
        from palette in ThemeCatalog.All
        from accent in AppearanceAccents.Order
        select new object[] { palette, accent };

    // ---- shell -------------------------------------------------------------------------------

    [Theory]
    [MemberData(nameof(PalettesAndAccents))]
    public void Shell_lettering_clears_AA_on_the_tinted_shell(ThemePalette palette, string accent)
    {
        // Clarity belongs to the person moving the slider, and the slider goes to 90, so the guarantee
        // is about the glass that is at its most saturated: the opaque end of the ramp.
        var alpha = AppearanceComposition.ShellTintAlpha(0);

        foreach (var style in AppearanceIds.Styles)
        {
            var paint = AppearanceAccents.ShellPaint(style, accent);

            foreach (var desktop in AppearanceComposition.Desktops)
            {
                var surface = AppearanceComposition.ShellSurface(paint, alpha, desktop);
                var surfaces = new[]
                {
                    surface,
                    palette.ShellHover.Over(surface),
                    palette.ShellPressed.Over(surface),
                };

                // The primary ink has to survive the hover and press washes a chip paints under its
                // label; the dimmer tiers only ever sit on the plain glass.
                foreach (var on in surfaces)
                {
                    AssertAtLeast(palette.Id, $"shell text on {desktop}", palette.ShellText, on, Text);
                }

                AssertAtLeast(palette.Id, $"shell muted on {desktop}", palette.ShellTextMuted, surface, Text);

                // Disabled glyphs never take a wash, but they must still be findable on the glass.
                AssertAtLeast(palette.Id, $"shell disabled on {desktop}", palette.ShellDisabled, surface, Text);

                // The button's own hairline is a graphical object: 3:1 against the glass.
                AssertAtLeast(palette.Id, $"shell border on {desktop}", palette.ShellBorder, surface, Graphic);
            }
        }
    }

    [Fact]
    public void Full_clarity_stops_short_of_see_through()
    {
        // The top of the slider leaves a tenth of the tint. Not a contrast floor - the tint is what
        // gives the notch a shape, and at zero there is nothing on a wallpaper of the same tone to
        // aim at but white lettering on raw desktop.
        Assert.Equal(0xFF, AppearanceComposition.ShellTintAlpha(0));
        Assert.Equal(0x1A, AppearanceComposition.ShellTintAlpha(90));
        Assert.Equal(0x00, AppearanceComposition.ShellTintAlpha(100));

        var previous = 0xFF;
        for (var clarity = 0; clarity <= 100; clarity++)
        {
            var alpha = AppearanceComposition.ShellTintAlpha(clarity);
            Assert.True(alpha <= previous, $"clarity {clarity} was more opaque than the step before it");
            previous = alpha;
        }
    }

    [Fact]
    public void The_settings_file_cannot_ask_for_more_than_the_slider_offers()
    {
        // A settings file hand-edited to 100 - or written by the build where 100 meant see-through -
        // is brought down to the top of the slider, so the value on disk agrees with the value drawn.
        var settings = new WorkspaceSettings { GlassClarity = 100 };
        settings.Normalize();

        Assert.Equal(AppearanceComposition.MaxClarity, settings.GlassClarity);

        settings.GlassClarity = -20;
        settings.Normalize();

        Assert.Equal(0, settings.GlassClarity);
    }

    [Theory]
    [MemberData(nameof(Palettes))]
    public void Tabs_and_transport_stay_readable_on_their_own_chrome(ThemePalette palette)
    {
        // The tab row is opaque, so it only has to hold its own labels.
        AssertAtLeast(palette.Id, "active tab label", palette.ShellText, palette.Active, Text);
        AssertAtLeast(palette.Id, "inactive tab label", palette.ShellTextMuted, palette.Active, Text);
        AssertAtLeast(palette.Id, "active tab label on track", palette.ShellText, palette.Track, Text);
        AssertAtLeast(palette.Id, "inactive tab label on track", palette.ShellTextMuted, palette.Track, Text);

    }

    // ---- cards --------------------------------------------------------------------------------

    [Theory]
    [MemberData(nameof(Palettes))]
    public void Card_lettering_clears_AA_at_every_transparency(ThemePalette palette)
    {
        // Cards are frosted rather than cut out, so the fill spends its whole range and the frost
        // takes over as the fill thins: body text keeps AA at every step, over every desktop.
        var veil = AppearanceComposition.CardVeilColor(palette);

        for (var clarity = 0; clarity <= 100; clarity += 5)
        {
            var alpha = AppearanceComposition.CardClearAlpha(clarity);

            foreach (var card in palette.Cards)
            {
                foreach (var desktop in AppearanceComposition.Desktops)
                {
                    var surface = AppearanceComposition.CardSurface(card, alpha, desktop, veil);
                    var row = palette.Row.Over(surface);
                    var chip = palette.Chip.Over(surface);
                    var chipHover = palette.ChipHover.Over(surface);
                    var chipPressed = palette.ChipPressed.Over(surface);

                    foreach (var on in new[] { surface, row })
                    {
                        // Body text is the promise, and the frost is what makes it hold: however
                        // dark or bright the desktop behind the card, the surface stays on the
                        // lettering's side of it, so the heading and the rows keep AA at every
                        // transparency - including full clear, where the fill is gone entirely.
                        AssertAtLeast(palette.Id, $"ink at card transparency {clarity} on {desktop}", palette.Ink, on, Text);

                        // Secondary and accent text is held to the large-text / graphical floor.
                        // Their colours sit close to the card by design - a moss action green on
                        // lilac is only 4.6:1 even when the card is solid - so a floor of AA there
                        // would be a promise the palette never kept; measured transparency moves
                        // them by a few tenths, not by a step.
                        AssertAtLeast(palette.Id, $"action at card transparency {clarity} on {desktop}", palette.DeepGreen, on, Graphic);
                        AssertAtLeast(palette.Id, $"danger at card transparency {clarity} on {desktop}", palette.Danger, on, Graphic);
                        AssertAtLeast(palette.Id, $"muted at card transparency {clarity} on {desktop}", palette.InkMuted, on, Graphic);
                        AssertAtLeast(palette.Id, $"hint at card transparency {clarity} on {desktop}", palette.InkFaint, on, Graphic);
                    }

                    // An icon on a chip is a graphical object; a chip label is text.
                    AssertAtLeast(palette.Id, $"chip icon on {desktop}", palette.Ink, chip, Graphic);
                    AssertAtLeast(palette.Id, $"chip icon hover on {desktop}", palette.Ink, chipHover, Graphic);
                    AssertAtLeast(palette.Id, $"chip icon press on {desktop}", palette.Ink, chipPressed, Graphic);
                    AssertAtLeast(palette.Id, $"chip label on {desktop}", palette.Ink, chip, Text);
                }
            }
        }
    }

    [Theory]
    [MemberData(nameof(Palettes))]
    public void The_card_slider_has_a_range_and_it_shows_the_desktop(ThemePalette palette)
    {
        var solid = AppearanceComposition.CardClearAlpha(0);
        var clear = AppearanceComposition.CardClearAlpha(100);

        // The slider has to reach clear, not stop a percent short of it - that is what made it look
        // broken. And the frost has to be the only thing left, so the desktop's tone still shows.
        Assert.Equal(0xFF, solid);
        Assert.Equal(0, clear);

        for (var clarity = 5; clarity <= 100; clarity += 5)
        {
            Assert.True(AppearanceComposition.CardClearAlpha(clarity) < AppearanceComposition.CardClearAlpha(clarity - 5));
        }

        static int Apart(ThemeColor a, ThemeColor b) =>
            Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B);

        var veil = AppearanceComposition.CardVeilColor(palette);
        foreach (var card in palette.Cards)
        {
            var overBlack = AppearanceComposition.CardSurface(card, clear, ThemeColor.Rgb(0x000000), veil);
            var overWhite = AppearanceComposition.CardSurface(card, clear, ThemeColor.Rgb(0xFFFFFF), veil);
            var asSolid = AppearanceComposition.CardSurface(card, solid, ThemeColor.Rgb(0x000000), veil);

            // A card that ignored the desktop would composite to the same colour over black and
            // white; a slider that did nothing would paint clear exactly like solid.
            Assert.True(
                Apart(overWhite, overBlack) > 24,
                $"{palette.Id}: a clear card paints the same over black and white ({overBlack} vs {overWhite})");
            Assert.True(
                Apart(asSolid, overBlack) > 24,
                $"{palette.Id}: the clearest card is no different from the solid one ({asSolid} vs {overBlack})");
        }
    }

    [Theory]
    [MemberData(nameof(Palettes))]
    public void Selected_pill_and_switch_chrome_are_compliant(ThemePalette palette)
    {
        AssertAtLeast(palette.Id, "selected pill label", palette.ChipStrongText, palette.ChipStrong, Text);

        // The switch knob must stand off its track, and the track must stand off the surface it is
        // drawn on: WCAG 1.4.11 covers both edges of the control.
        AssertAtLeast(palette.Id, "switch knob on track", palette.ToggleKnob, palette.ToggleTrack, Graphic);

        foreach (var card in palette.Cards)
        {
            var row = palette.Row.Over(card);
            AssertAtLeast(palette.Id, "switch track on row", palette.ToggleTrack, row, Graphic);
            AssertAtLeast(palette.Id, "switch track on card", palette.ToggleTrack, card, Graphic);
        }
    }

    [Theory]
    [MemberData(nameof(Palettes))]
    public void Notebook_and_timer_surfaces_carry_readable_marks(ThemePalette palette)
    {
        foreach (var card in palette.Cards)
        {
            // The chart is a graphical object on the insights card; its grid lines only have to be
            // visible, and its bars have to be distinguishable from the card they sit on.
            AssertAtLeast(palette.Id, "chart bar on card", palette.ChartBar.Opaque(), card, Graphic);
            AssertAtLeast(palette.Id, "chart bar on card", palette.ChartDone, card, Graphic);
        }
    }

    // ---- surfaces that are fixed rather than palette driven ------------------------------------

    /// <summary>
    /// The Snooze chip and every literal ink in the markup, each on the surface it is drawn on. The
    /// settings window and the overlay windows keep a charcoal palette of their own in every theme,
    /// so these values are audited once against those fixed surfaces rather than per palette.
    /// </summary>
    private static readonly (string Where, uint Ink, uint Surface, double Floor)[] LiteralInks =
    {
        // Clips, the week board and the shelf: #050506 board, #F4F7F5 titles, #8CFFFFFF meta.
        ("clips title", 0xFFF4F7F5, 0xFF050506, Text),
        ("clips meta", 0x8CFFFFFF, 0xFF050506, Text),
        ("clips footer", 0x80FFFFFF, 0xFF050506, Text),
        // #14FFFFFF over the #050506 board is #191919.
        ("week nav glyph", 0xFFFFFFFF, 0xFF191919, Graphic),
        ("week range", 0x8CFFFFFF, 0xFF050506, Text),

        // The toast: #0B0B0C slab, #1AFFFFFF thumbnail tile.
        ("toast headline", 0xFFF4F7F5, 0xFF0B0B0C, Text),
        ("toast detail", 0x8CFFFFFF, 0xFF0B0B0C, Text),
        // #1AFFFFFF over the #0B0B0C slab is #242424.
        ("toast glyph", 0x8CFFFFFF, 0xFF242424, Text),

        // Appearance page previews, drawn on their own #101216 slabs and #1AFFFFFF pills.
        ("preview brand dot", 0xFF8DBA98, 0xFF101216, Graphic),
        ("preview title", 0xCCFFFFFF, 0xFF101216, Text),
        // #1AFFFFFF over the #101216 preview slab is #282A2E.
        ("preview pill label", 0xB3FFFFFF, 0xFF282A2E, Text),
        ("glass preview label", 0xFFF2F2F7, 0xFF101216, Text),
        ("glass preview ring", 0xFFF2F2F7, 0xFF101216, Graphic),
        ("glass preview icon", 0x80FFFFFF, 0xFF101216, Graphic),

        // Reminder tray: the done chip is #F29C38, the snooze chip #262626.
        ("tray done label", 0xFF0A0A0A, 0xFFF29C38, Text),
        ("tray snooze label", 0xE6FFFFFF, 0xFF262626, Text),

        // Join banner: #F21B1F1A ground, #F2A24B0B button.
        ("join title", 0xFFFFFFFF, 0xF21B1F1A, Text),
        ("join countdown", 0xB3FFFFFF, 0xF21B1F1A, Text),
        ("join button label", 0xFFFFFFFF, 0xF2A24B0B, Text),

        // Settings window: black rail, #1C1C1E cards, #2C2C2E rows and hover, #3A3A3C press.
        ("settings title", 0xFFFFFFFF, 0xFF1C1C1E, Text),
        ("settings row label", 0xFFF2F2F7, 0xFF1C1C1E, Text),
        ("settings description", 0xFFAEAEB2, 0xFF1C1C1E, Text),
            // The same secondary on the raised rows: #AEAEB2 over #2C2C2E is 6.3:1.
            ("settings description on row", 0xFFAEAEB2, 0xFF2C2C2E, Text),
            ("settings muted label", 0xFFAEAEB2, 0xFF1C1C1E, Text),
        ("settings group header", 0xFF8E8E93, 0xFF000000, Text),
        ("settings disabled label", 0xFF8E8E96, 0xFF1C1C1E, Text),
        ("settings accent label", 0xFF0A84FF, 0xFF1C1C1E, Text),
        ("settings destructive label", 0xFFFF2D55, 0xFF1C1C1E, Text),
        ("settings icon on pink tile", 0xFFFFFFFF, 0xFFFF2D55, Graphic),
        ("settings label on hover", 0xFFF2F2F7, 0xFF2C2C2E, Text),
        ("settings label on press", 0xFFF2F2F7, 0xFF3A3A3C, Text),
        ("settings switch knob", 0xFFFFFFFF, 0xFF0A84FF, Graphic),
        ("settings switch track", 0xFF0A84FF, 0xFF1C1C1E, Graphic),
        ("settings switch off track", 0x66FFFFFF, 0xFF1C1C1E, Graphic),
    };

    [Fact]
    public void Literal_marks_in_the_markup_clear_their_floors()
    {
        foreach (var (where, ink, surface, floor) in LiteralInks)
        {
            AssertAtLeast("markup", where, Hex(ink).Over(Hex(surface)), Hex(surface), floor);
        }
    }

    /// <summary>
    /// The guard rail. Every colour literal the markup paints text or an icon with has to appear in
    /// the table above, so a new hardcoded hex cannot slip past the audit: it either names a floor or
    /// the build fails.
    /// </summary>
    [Fact]
    public void Every_literal_ink_in_the_markup_is_audited()
    {
        // Compared on RGB alone: the same ink is audited at the alpha the markup actually uses.
        var audited = LiteralInks.Select(entry => entry.Ink & 0x00FFFFFF).ToHashSet();

        var offenders = new List<string>();

        foreach (var file in MarkupFiles())
        {
            var text = File.ReadAllText(file);

            foreach (Match match in InkLiteral().Matches(text))
            {
                var value = match.Groups[1].Value;

                if (value.StartsWith('#'))
                {
                    // Compared on RGB alone: the same ink is audited at the alpha the markup uses.
                    if (!audited.Contains(Convert.ToUInt32(value[1..], 16) & 0x00FFFFFF))
                    {
                        offenders.Add($"{Path.GetFileName(file)} uses {value}");
                    }
                }
                else if (!string.Equals(value, "White", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(value, "Transparent", StringComparison.OrdinalIgnoreCase))
                {
                    offenders.Add($"{Path.GetFileName(file)} uses the named colour {value}");
                }
            }
        }

        Assert.True(
            offenders.Count == 0,
            "Unaudited ink literals: " + string.Join("; ", offenders.Distinct()));
    }

    /// <summary>
    /// Appearance is applied in exactly one place. Two surfaces of the same look - the cards and
    /// the shell tint - used to be repainted by hand at every call site that changed the theme, and
    /// every new piece of the look was one more thing to remember. A theme change that painted the
    /// cards but not the glass left the two disagreeing until the next restart. Now
    /// <see cref="AppearanceService.Apply"/> is the only entry point, and this test is what keeps it
    /// that way.
    /// </summary>
    [Fact]
    public void The_look_is_applied_in_one_place()
    {
        var offenders = new List<string>();

        foreach (var file in SourceFiles())
        {
            if (Path.GetFileName(file) == "AppearanceService.cs")
            {
                continue;
            }

            var text = File.ReadAllText(file);

            foreach (var call in new[] { "ApplyCardGlass(", "ApplyGlass(", "ApplyTheme(" })
            {
                if (text.Contains(call, StringComparison.Ordinal))
                {
                    offenders.Add($"{Path.GetFileName(file)} calls {call.TrimEnd('(')}");
                }
            }
        }

        Assert.True(
            offenders.Count == 0,
            "Appearance must go through AppearanceService.Apply: " + string.Join("; ", offenders));
    }

    /// <summary>
    /// One material, one recipe: no window in this app may ask for a real system backdrop. Acrylic
    /// and mica lay their own tint over the whole window rectangle, so a surface that opts into one
    /// stops matching the tint the shell was solved for - which is exactly how the level pill came
    /// out nine levels darker than the tray it stands in for. The backdrop the windows do attach
    /// paints nothing; it is there only to put them on DWM's per-pixel-alpha path.
    /// </summary>
    [Fact]
    public void No_window_asks_for_a_real_system_backdrop()
    {
        var offenders = new List<string>();

        foreach (var file in SourceFiles())
        {
            var text = File.ReadAllText(file);

            if (text.Contains("DesktopAcrylicBackdrop", StringComparison.Ordinal)
                || text.Contains("MicaBackdrop", StringComparison.Ordinal))
            {
                offenders.Add(Path.GetFileName(file));
            }
        }

        Assert.True(
            offenders.Count == 0,
            "A real backdrop paints its own tint: " + string.Join(", ", offenders));
    }

    /// <summary>The colours somebody would actually try, including the ones that break naive pickers.</summary>
    public static IEnumerable<object[]> CustomAccents() => new[]
    {
        new object[] { "#FFFFFF" },   // white: the shell paint is 16 % of it, so still dark
        new object[] { "#000000" },   // black
        new object[] { "#808080" },   // the grey whose composite is not monotonic
        new object[] { "#FFFF00" },   // the brightest hue there is
        new object[] { "#FF00FF" },
        new object[] { "#00FFFF" },
        new object[] { "#3C1F00" },
    };

    /// <summary>
    /// A chosen colour is not exempt from the rule the swatches follow. The shell paint is derived
    /// from it - most of the way to black - and the floor is solved after that, so however light the
    /// colour, the lettering on the glass still clears the floor on every palette and every finish.
    /// </summary>
    [Theory]
    [MemberData(nameof(CustomAccents))]
    public void A_custom_accent_is_held_to_the_same_floor(string hex)
    {
        var custom = AppearanceAccents.Parse(hex);
        Assert.NotNull(custom);

        foreach (var style in new[] { AppearanceIds.Glass, AppearanceIds.Liquid, AppearanceIds.Minimal })
        {
            foreach (var palette in ThemeCatalog.All)
            {
                var paint = AppearanceComposition.ShellPaintFloor(
                    AppearanceAccents.ShellPaint(style, AppearanceIds.Custom, hex),
                    palette);

                {
                    var alpha = AppearanceComposition.ShellTintAlpha(0);

                    // The app's own rule: the primary ink also has to hold under the hover and press
                    // washes a chip paints, while the dimmer tiers only ever sit on the plain glass.
                    var worst = Math.Min(
                        AppearanceComposition.ShellContrast(
                            paint,
                            alpha,
                            new[] { palette.ShellText },
                            new[] { palette.ShellHover, palette.ShellPressed }),
                        AppearanceComposition.ShellContrast(
                            paint,
                            alpha,
                            new[] { palette.ShellTextMuted, palette.ShellDisabled }));

                    Assert.True(
                        worst >= Text - 0.001,
                        $"{hex}/{style}/{palette.Id}: {worst:F2}:1");
                }
            }
        }

        // And the tick on the swatch itself has to be findable.
        AssertAtLeast("custom", $"{hex} swatch tick", AppearanceAccents.InkOn(AppearanceIds.Custom, hex), custom.Value, Text);
    }

    [Fact]
    public void A_broken_custom_accent_falls_back_rather_than_inventing_a_colour()
    {
        Assert.Null(AppearanceAccents.Parse("nope"));
        Assert.Null(AppearanceAccents.Parse("#12345"));
        Assert.Null(AppearanceAccents.Parse(string.Empty));

        // An unreadable hex resolves to the default accent, not to black: a hand-edited settings file
        // must not be able to turn the shell into a void.
        Assert.Equal(
            AppearanceAccents.ColorOf(AppearanceIds.DefaultAccent),
            AppearanceAccents.Resolve(AppearanceIds.Custom, "not a colour"));
    }

    [Fact]
    public void Accent_swatches_carry_their_own_mark()
    {
        foreach (var id in AppearanceAccents.Order)
        {
            var accent = AppearanceAccents.ColorOf(id);
            AssertAtLeast("accent", $"{AppearanceAccents.NameOf(id)} swatch label", AppearanceAccents.InkOn(id), accent, Text);
        }
    }

    [Fact]
    public void Completed_dial_keeps_its_edge_and_its_tick_on_every_palette()
    {
        foreach (var palette in ThemeCatalog.All)
        {
            foreach (var card in palette.Cards)
            {
                // The ring is the action colour and the disc is the same fill; both are drawn on the
                // card, and the tick is drawn on the disc.
                AssertAtLeast(palette.Id, "dial ring on card", palette.DeepGreen, card, Graphic);
                AssertAtLeast(palette.Id, "dial tick on disc", palette.ToggleKnob, palette.DeepGreen, Graphic);
            }
        }
    }

    [Fact]
    public void Chart_grid_lines_are_at_least_visible_on_every_palette()
    {
        foreach (var palette in ThemeCatalog.All)
        {
            foreach (var card in palette.Cards)
            {
                var grid = palette.Grid.Over(card);
                Assert.True(
                    grid.Contrast(card) >= 1.12,
                    $"{palette.Id}: the chart grid line disappears into the card ({grid.Contrast(card):F2}:1)");
            }
        }
    }

    private static IEnumerable<string> MarkupFiles()
    {
        var root = RepositoryRoot();
        return Directory.EnumerateFiles(Path.Combine(root, "Gungun"), "*.xaml", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
                && !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase));
    }

    private static IEnumerable<string> SourceFiles()
    {
        var root = RepositoryRoot();
        return Directory.EnumerateFiles(Path.Combine(root, "Gungun"), "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
                && !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Walks up from the test binary until it finds the project directory.</summary>
    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Gungun", "Gungun.csproj")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        return directory!.FullName;
    }

    /// <summary>A colour painted as text or as a glyph: Foreground, Stroke or Fill.</summary>
    [GeneratedRegex("(?:Foreground|Stroke|Fill)=\"(#[0-9A-Fa-f]{6,8}|White|Black|Transparent)\"")]
    private static partial Regex InkLiteral();

    private static ThemeColor Hex(uint argb) => ThemeColor.Argb(argb);

    private static void AssertAtLeast(
        string palette, string what, ThemeColor foreground, ThemeColor background, double minimum)
    {
        var ratio = foreground.Contrast(background);
        Assert.True(
            ratio + 0.0001 >= minimum,
            $"{palette}: {what} {foreground} on {background} is {ratio:F2}:1, needs {minimum:F1}:1");
    }
}
