using System;
using System.Collections.Generic;

namespace Gungun.Settings;

/// <summary>
/// The four dots beside each palette in Settings: the cards as a 13-DIP row can show them, not the
/// cards as the workspace paints them.
/// </summary>
/// <remarks>
/// A deep palette is authored for a card that fills a third of the screen. At 11 DIP on the
/// settings row - #2C2C2E - Midnight's mint (#24403A) measures 1.25:1, so the dot is a smudge and
/// the four hues are indistinguishable from each other. The preview therefore lifts every dot's
/// lightness until it clears 3:1 against the row it sits on, the WCAG floor for a graphical object
/// and roughly where a hue becomes nameable at a glance. Hue and saturation are kept, so Midnight
/// still reads as mint/lilac/butter/sky; only the lightness moves.
///
/// The workspace reads the palette, so nothing here writes to it: <see cref="ThemePalette.Cards"/>
/// stays the shipping colour and the contrast audit keeps measuring what the cards really wear.
/// </remarks>
public static class PalettePreview
{
 /// <summary>The dot's diameter, in DIP. Large enough for the 1px rim to read at 100% scale.</summary>
 public const double DotSize = 13;

 /// <summary>
 /// The contrast a dot has to clear against its row. 3:1 is the WCAG 1.4.11 floor for a
 /// non-text object, which is exactly what a swatch is.
 /// </summary>
 public const double DotContrast = 3.0;

 /// <summary>The settings row the dots sit on, dark theme (#2C2C2E).</summary>
 public static readonly ThemeColor RowDark = ThemeColor.Rgb(0x2C2C2E);

 /// <summary>The settings row the dots sit on, light theme (#EFEFF4).</summary>
 public static readonly ThemeColor RowLight = ThemeColor.Rgb(0xEFEFF4);

 /// <summary>The rim round every dot in dark theme: white at 22%.</summary>
 public const uint RimDark = 0x38FFFFFF;

 /// <summary>The rim round every dot in light theme: black at 15%.</summary>
 public const uint RimLight = 0x26000000;

 /// <summary>The row background for the requested appearance.</summary>
 public static ThemeColor RowFor(bool light) => light ? RowLight : RowDark;

 /// <summary>The rim colour for the requested appearance, as 0xAARRGGBB.</summary>
 public static uint RimFor(bool light) => light ? RimLight : RimDark;

 /// <summary>The four dots for a palette, in lane order.</summary>
 public static ThemeColor[] Dots(ThemePalette palette, bool light)
 {
  var dots = new ThemeColor[4];
  for (var i = 0; i < dots.Length; i++)
  {
   dots[i] = Dot(palette.Cards[i], light);
  }

  return dots;
 }

 /// <summary>
 /// One card's preview colour: the card itself when it already clears the row, otherwise the same
 /// hue at the lightness nearest the card that does.
 /// </summary>
 public static ThemeColor Dot(ThemeColor card, bool light)
 {
  var opaque = card.Opaque();
  var row = RowFor(light);
  if (opaque.Contrast(row) >= DotContrast)
  {
   return opaque;
  }

  var (hue, saturation, lightness) = ToHsl(opaque);

  // Away from the row, never towards it: a dot darker than a dark row reads as a hole.
  // Dark theme searches upward for the first lightness that clears, light theme downward for
  // the highest one that still does - either way the dot moves as little as it can.
  var low = light ? 0.0 : lightness;
  var high = light ? lightness : 1.0;

  for (var step = 0; step < 24; step++)
  {
   var middle = (low + high) / 2;
   var clears = FromHsl(hue, saturation, middle).Contrast(row) >= DotContrast;

   if (clears == light)
   {
    low = middle;
   }
   else
   {
    high = middle;
   }
  }

  var lifted = FromHsl(hue, saturation, light ? low : high);

  // A hue so dark that even the end of the range cannot reach the floor is a palette bug, not a
  // preview one: hand back the best the search found rather than an unreadable dot.
  return lifted.Contrast(row) >= DotContrast ? lifted : FromHsl(hue, saturation, light ? 0.0 : 1.0);
 }

 /// <summary>sRGB to HSL. Hue in degrees, saturation and lightness 0-1.</summary>
 private static (double Hue, double Saturation, double Lightness) ToHsl(ThemeColor color)
 {
  var r = color.R / 255.0;
  var g = color.G / 255.0;
  var b = color.B / 255.0;
  var max = Math.Max(r, Math.Max(g, b));
  var min = Math.Min(r, Math.Min(g, b));
  var lightness = (max + min) / 2;

  if (Math.Abs(max - min) < 0.0001)
  {
   return (0, 0, lightness);
  }

  var delta = max - min;
  var saturation = lightness > 0.5 ? delta / (2 - max - min) : delta / (max + min);
  var hue = max switch
  {
   _ when max == r => ((g - b) / delta) + (g < b ? 6 : 0),
   _ when max == g => ((b - r) / delta) + 2,
   _ => ((r - g) / delta) + 4,
  };

  return (hue * 60, saturation, lightness);
 }

 /// <summary>HSL back to opaque sRGB.</summary>
 private static ThemeColor FromHsl(double hue, double saturation, double lightness)
 {
  var h = ((hue % 360) + 360) % 360 / 360.0;
  var s = Math.Clamp(saturation, 0, 1);
  var l = Math.Clamp(lightness, 0, 1);

  if (s <= 0.0001)
  {
   var grey = Channel(l);
   return new ThemeColor(grey, grey, grey, 0xFF);
  }

  var q = l < 0.5 ? l * (1 + s) : l + s - (l * s);
  var p = (2 * l) - q;

  return new ThemeColor(
   Channel(HueToRgb(p, q, h + (1.0 / 3))),
   Channel(HueToRgb(p, q, h)),
   Channel(HueToRgb(p, q, h - (1.0 / 3))),
   0xFF);

  static double HueToRgb(double p, double q, double t)
  {
   var x = t < 0 ? t + 1 : t > 1 ? t - 1 : t;
   return x switch
   {
    < 1.0 / 6 => p + ((q - p) * 6 * x),
    < 1.0 / 2 => q,
    < 2.0 / 3 => p + ((q - p) * ((2.0 / 3) - x) * 6),
    _ => p,
   };
  }

  static byte Channel(double value) =>
   (byte)Math.Clamp(Math.Round(value * 255), 0, 255);
 }
}