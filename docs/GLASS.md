# The glass

How the cards are built, what the optic model actually computes, and the one part of the design
Windows will not let an unpackaged WinUI 3 app run. Read this before changing a constant.

## Two surfaces, one card

A card has two states, both chosen in **Settings › Appearance** and stored in `settings.json`:

| | **Liquid glass** (default) | **Solid paper** |
| --- | --- | --- |
| Fill | tint over a near-black veil over the backdrop | the palette colour, opaque |
| Rim | 1px specular gradient, four stops | the same gradient, at 1/3 the alpha |
| Grain | 3.5% | 7.5% |
| Ink | `#F5F5F7` | `#1D1D1F` (Graphite/Midnight: light ink) |

Both are the same XAML: a `Border` with one of four `LinearGradientBrush` resources. Nothing about
the layout changes, which is why the switch is instant and why the settings preview can be painted
with the real brushes.

### The four layers of a glass card

```
  1px specular rim       stops: 0x5C -> 0x3D -> 0x14 -> 0x12 (alpha of the tint, lightened)
  body                   tint @ 10-30% alpha
  veil                   #000 @ 65-80% alpha
  backdrop               the desktop, frosted by the system
  ------------------------------------------------------------------
  grain                  3.5% procedural overlay, on top of everything
```

The veil is not decoration. It is what makes the ink legible: a tinted glass card over a white
wallpaper would otherwise wash out to near-white, and light ink on it would fail every contrast
rule there is. The veil is the dark floor the tint sits on, and the clarity slider moves both
numbers together (`GlassOptic.LiquidFill`).

## The optic model

`Services/Glass/GlassOptic.cs` is the whole model as plain maths - no WinUI, no GPU, no events -
so it can be tested. `Effects/LiquidGlass.hlsl` is the same model as a pixel shader, written so the
constants can be audited side by side. The tests pin the model, not the shader.

### 1. Shape: a rounded-rect SDF

```
SdRoundedRect(p, halfExtent, radius) = length(max(abs(p) - halfExtent + radius, 0)) - radius
```

Negative inside, zero on the edge. `SdfGradient` gives the 2D normal, which `BevelNormal` tilts in
a band `bevel` wide along the rim:

```
bevel   = smoothstep(0, bevelWidth, -distance)      0 on the rim, 1 inside
flat    = smoothstep(0.94, 1.0, bevel)              forces N = (0,0,1) in the interior
N       = normalize(float3(gradient * bevel, 1))
```

`flat` is the reason text on a card is never bent: past the bevel the interior is optically flat,
so the backdrop sample is a straight lookup. Test: `InteriorIsOpticallyFlat`.

### 2. Dispersion: 10 taps, 2.5% apart

```
for (i = 0; i < 10; i++) {
    t     = i / 9;                                  // 0..1
    offset = (t - 0.5) * DISPERSION;                // -1.25% .. +1.25% of the bevel
    sample = Backdrop(uv + gradient * offset * bevel);
    sum   += sample * Spectrum(410 + t * 290);      // 410nm .. 700nm
}
```

`DISPERSION = 0.025` is deliberately small. Glass disperses; a UI card should not read as a prism.
`Spectrum` is three Gaussians centred on 610/545/465 nm, which is why the rim picks up a warm and a
cool edge instead of a grey one. Tests: `SpectrumSplitsRedFromBlue`, `DispersionIsCentredAndSymmetric`.

### 3. Absorption: Beer-Lambert

```
transmittance = exp(-(1 - tint) * ABSORB * thickness)
```

`thickness` is the bevel depth, so the rim reads denser than the body - the effect that makes an
edge look like a real piece of glass rather than a stroke. `ABSORB = 1.6`.

### 4. Three catchlights

| Light | Direction | Power | What it is |
| --- | --- | --- | --- |
| Key | `normalize(0.5, 0.9, -0.3)` | 200 | the bright shoulder on the top rim |
| Rim | `normalize(-0.9, 0.4, -0.3)` | 300 | the thin highlight down the left edge |
| Bounce | `normalize(-0.1, -0.9, -0.1)` | 30 | the soft glow off the surface below |

Blinn-Phong, `pow(max(dot(N, H), 0), power)`. The powers are high on purpose: a broad specular
reads as plastic, a tight one reads as glass. Test: `SpecularPeaksOnAxis`.

### 5. Fresnel and the pointer

`pow(1 - NdotR, 5)` lifts the rim where the card turns away from the viewer. The key light follows
the pointer through a two-stage exponential filter - a fast stage that carries velocity (0.28 per
frame) and a slow stage that is what the light reads (0.05 per frame) - so the highlight trails the
cursor instead of snapping to it. Test: `TheLaggedCatchlightTrailsThePointer`.

## Legibility is a test, not a judgement

`GlassOptic` maps clarity 0-100 to two numbers:

| Clarity | Tint alpha | Veil |
| --- | --- | --- |
| 0 (tinted) | 0.30 | 0.80 |
| 50 | 0.20 | 0.725 |
| 100 (clear) | 0.10 | 0.65 |

`CardOver(backdrop, tint, clarity)` composites the real stack - veil over backdrop, tint over that -
and `Contrast` applies the WCAG 2.x formula. The suite asserts, for all four tints at five clarity
steps over a white, a mid-grey and a black backdrop, that `#F5F5F7` clears 4.5:1:

```
LightInkClearsAaAtEveryClarityOverAnyWallpaper   // 4 tints x 5 clarities x 3 backdrops
DarkInkClearsAaOnSolidPaper
SecondaryInkClearsAaOnSolidPaper / ...OnLiquidGlassToo
```

Secondary ink is derived, not fixed. A constant 54% alpha of the primary ink is 3:1 on a light
card and invisible on a dark one, so `MutedFor(ink, card)` walks the ink towards the card and stops
at the last colour that still clears 4.75:1. It is recomputed whenever the palette or the clarity
changes, against the lightest card in the palette - the worst case for dark ink.

If you change `MaxTintAlpha`, `MinTintAlpha`, `MaxVeil` or `MinVeil`, the contrast tests will tell
you what you broke. Change all four together or not at all.

## What Windows will not do

This is the honest part.

**The shader is not in the render path.** A WinUI 3 app can hand a pixel shader to
`CompositionEffectBrush` over its own content, and it can put a system backdrop (Mica, Acrylic)
behind the window. It cannot sample the desktop *behind* the window through a custom pixel shader.
The composition effect graph only sees surfaces the app owns, and the backdrop brushes it does
offer take no tint, no blur radius and no custom pass. Running Win2D over
the host backdrop would mean a new dependency, a new notice, and a per-pixel read of a surface the
DWM never exposes to user shaders anyway.

So the shipped card is the *result* of the model, not a per-pixel evaluation of it:

| Modelled in `GlassOptic` / `LiquidGlass.hlsl` | What the shipped UI does instead |
| --- | --- |
| Per-pixel bevelled normal | 1px specular gradient on the border, four stops |
| Chromatic dispersion at the rim | tinted stops, warm top / cool bottom |
| Beer-Lambert thickness | denser top stop, thinner bottom stop |
| Three catchlights | the key light as the top rim, the bounce as the bottom stop |
| Pointer-tracked key light | a sheen band that follows the pointer, damped |
| Frosted backdrop | `LiquidGlassBrush` (composition backdrop) + the veil |
| 1px hairline | the rim gradient's first stop, gated by **Specular outlines** |

`LiquidGlassBrush` is a `XamlCompositionBrushBase` that asks the compositor for a backdrop brush.
If the adapter or session cannot provide one it logs and paints `FallbackColor` - the shell colour -
which is why a card can read as flat black on a remote desktop instead of failing to draw.

The rest is deliberately cheap: no frame loop runs while the pointer is still. The sheen attaches
`CompositionTarget.Rendering` only while the pointer moves and detaches on settle, on exit and when
**Pointer catchlight** is off. The grain is one bitmap, regenerated at most once per 200ms after a
resize, at half resolution.

## The grain

`Services/Glass/PaperNoise.cs` builds a premultiplied BGRA tile from wrapped value noise: a coarse
lattice over 8 cells, a fine one over 24 (72/28 mix), both seeded with `0x67756E67`, so every run
is identical. The
lattice wraps at the tile edges, so a square tile repeats seamlessly; the shell fits one tile to
itself and never repeats at all. Light and dark specks both appear, which is what lets one tile
sit on a black glass card and on an opaque paper card. There is no texture in the repo to license,
lose or fall back from.

## Verifying the shader

There is no HLSL compiler in a default Windows install and none in this app's build chain - the
shader is a reference document, not a build input. It is compiled in CI on `windows-latest` with
`fxc /T ps_5_0 /E main /O3`, so a syntax or type error is a red build rather than a surprise when
someone eventually ports it to a custom composition surface.

## Where things live

| Path | What |
| --- | --- |
| `Services/Glass/GlassOptic.cs` | the model: SDF, bevel, dispersion, absorption, speculars, contrast |
| `Services/Glass/LiquidGlassBrush.cs` | the composition brush behind the shell and the cards |
| `Services/Glass/PaperNoise.cs` | the procedural grain |
| `Effects/LiquidGlass.hlsl` | the model as a pixel shader (CI-compiled, not shipped as a pass) |
| `Settings/CardStyles.cs` | `liquid` / `solid`, and the fallback |
| `Settings/Appearance.cs` | palette + surface + clarity + toggles as one value |
| `Services/AppTheme.cs` | the only place brushes are written |
| `Styles/Theme.xaml` | the four card gradients, the veil, the rim, the grain brush |

