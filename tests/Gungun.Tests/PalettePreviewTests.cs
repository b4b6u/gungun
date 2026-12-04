using System;
using System.Collections.Generic;
using System.Linq;
using Gungun.Settings;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// The four preview dots in Settings. They are a claim about what a palette looks like, so the
/// claim has to be readable on the row it is painted on - at 11 DIP half the deep palettes were
/// within 1.3:1 of that row, which is the same as not being there.
/// </summary>
public sealed class PalettePreviewTests
{
 public static IEnumerable<object[]> Palettes =>
  ThemeCatalog.All.Select(palette => new object[] { palette });

 [Theory]
 [MemberData(nameof(Palettes))]
 public void EveryDotClearsTheRowItSitsOn(ThemePalette palette)
 {
  foreach (var light in new[] { false, true })
  {
   var row = PalettePreview.RowFor(light);

   foreach (var dot in PalettePreview.Dots(palette, light))
   {
    Assert.True(
     dot.Contrast(row) >= PalettePreview.DotContrast,
     $"{palette.Name} (light: {light}) has a dot at {dot.Contrast(row):0.00}:1 against the row");
   }
  }
 }

 [Fact]
 public void TheDeepPalettesAreLiftedAndThePastelsAreLeftAlone()
 {
  var midnight = ThemeCatalog.Find(ThemeIds.Midnight)!;
  var paper = ThemeCatalog.Find(ThemeIds.Paper)!;

  // On a dark row the pastel cards already read; only the deep ones needed moving.
  Assert.Equal(paper.Cards, PalettePreview.Dots(paper, light: false));

  // On a light row it is the other way round, which is why the projection is per appearance.
  Assert.Equal(midnight.Cards, PalettePreview.Dots(midnight, light: true));
 }

 [Fact]
 public void EveryDeepDotIsLighterThanTheCardItStandsFor()
 {
  foreach (var id in new[] { ThemeIds.Midnight, ThemeIds.Obsidian, ThemeIds.Fjord, ThemeIds.Ember, ThemeIds.Orchid, ThemeIds.Graphite, ThemeIds.Aurora })
  {
   var palette = ThemeCatalog.Find(id)!;
   var dots = PalettePreview.Dots(palette, light: false);

   for (var i = 0; i < dots.Length; i++)
   {
    Assert.True(
     dots[i].Luminance > palette.Cards[i].Luminance,
     $"{palette.Name} lane {i} was not lifted");
   }
  }
 }

 [Fact]
 public void TheProjectionKeepsTheHueAndTheSaturation()
 {
  // Lifting in sRGB towards white would wash a mint card out to grey; the hue is the whole
  // point of the four dots, so it has to survive the move.
  var palette = ThemeCatalog.Find(ThemeIds.Midnight)!;
  var dots = PalettePreview.Dots(palette, light: false);

  for (var i = 0; i < dots.Length; i++)
  {
   // Within a few degrees: the round trip through 8-bit sRGB moves the hue slightly.
   var drift = Math.Abs(Hue(palette.Cards[i]) - Hue(dots[i]));
   Assert.True(Math.Min(drift, 360 - drift) <= 3, $"lane {i} drifted {drift:0.#} degrees");
   Assert.True(Saturation(dots[i]) > 0.1, $"{palette.Name} lane {i} lost its chroma");
  }
 }

 [Fact]
 public void TheWorkspaceCardsThemselvesAreUntouched()
 {
  // The preview is a projection over the palette, never an edit of it: the cards the workspace
  // paints keep the exact colours the contrast audit measures.
  var before = ThemeCatalog.All.Select(palette => palette.Cards.ToArray()).ToArray();

  foreach (var palette in ThemeCatalog.All)
  {
   _ = PalettePreview.Dots(palette, light: false);
   _ = PalettePreview.Dots(palette, light: true);
  }

  var after = ThemeCatalog.All.Select(palette => palette.Cards.ToArray()).ToArray();

  for (var i = 0; i < before.Length; i++)
  {
   Assert.Equal(before[i], after[i]);
  }
 }

 [Fact]
 public void TheRimIsAQuietRingInEitherAppearance()
 {
  var darkRim = ThemeColor.Argb(PalettePreview.RimFor(light: false));
  var lightRim = ThemeColor.Argb(PalettePreview.RimFor(light: true));

  Assert.Equal(0x38, darkRim.A);
  Assert.Equal(0xFF, darkRim.R);
  Assert.Equal(0x26, lightRim.A);
  Assert.Equal(0x00, lightRim.R);

  // 20-25% in dark, 15% in light: present as an edge, never as a second colour.
  Assert.InRange(darkRim.A / 255.0, 0.20, 0.25);
  Assert.InRange(lightRim.A / 255.0, 0.14, 0.16);

  Assert.InRange(PalettePreview.DotSize, 12, 14);
 }

 private static double Hue(ThemeColor color)
 {
  var r = color.R / 255.0;
  var g = color.G / 255.0;
  var b = color.B / 255.0;
  var max = Math.Max(r, Math.Max(g, b));
  var min = Math.Min(r, Math.Min(g, b));
  var delta = max - min;

  if (delta < 0.0001)
  {
   return 0;
  }

  var hue = max == r
   ? ((g - b) / delta) + (g < b ? 6 : 0)
   : max == g ? ((b - r) / delta) + 2 : ((r - g) / delta) + 4;

  return hue * 60;
 }

 private static double Saturation(ThemeColor color)
 {
  var r = color.R / 255.0;
  var g = color.G / 255.0;
  var b = color.B / 255.0;
  var max = Math.Max(r, Math.Max(g, b));
  var min = Math.Min(r, Math.Min(g, b));
  var lightness = (max + min) / 2;

  if (max - min < 0.0001)
  {
   return 0;
  }

  return lightness > 0.5
   ? (max - min) / (2 - max - min)
   : (max - min) / (max + min);
 }
}