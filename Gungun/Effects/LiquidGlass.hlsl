// =========================================================================================
//  LiquidGlass.hlsl - the optic model behind Gungun's glass cards and header pill.
//
//  This is a 2D rounded-rectangle signed-distance shader: it samples the already-blurred
//  backdrop through a bevel-shaped normal, splits the fringe with a short spectral loop,
//  darkens the rim with Beer-Lambert absorption and adds three directional catchlights.
//  The interior is deliberately flat - N = (0,0,1), no dispersion, no offset - so text and
//  numerals on the card are sampled from the backdrop one-to-one and stay perfectly crisp.
//
//  Written for the Win2D/D2D1 pixel-shader path (ps_5_0). See docs/GLASS.md for why the
//  shipping build drives the same maths from C# (GlassOptic) instead: the DWM effect graph
//  that composites a live desktop backdrop does not execute custom pixel shaders, so an HLSL
//  pass can never sample the real desktop behind a WinUI window. The shader is the reference
//  implementation of the model, and it compiles and ships so the maths is auditable.
//
//  Compiles with:   fxc /T ps_5_0 /E main /O3 LiquidGlass.hlsl
// =========================================================================================

Texture2D    Backdrop          : register(t0);
SamplerState BackdropSampler   : register(s0);

cbuffer GlassConstants : register(b0)
{
    float2 CardSize;        // pixels
    float2 CardOrigin;      // top-left of the card in backdrop space, pixels
    float2 BackdropSize;    // pixels
    float  CornerRadius;    // pixels
    float  BevelWidth;      // 12-18 px
    float  Dispersion;      // 0.025
    float  Absorb;          // Beer-Lambert density, 0.6-2.4
    float4 Tint;            // rgb = card tint, a = fill alpha
    float4 RimColor;        // rgb = specular colour, a = rim intensity
    float  Outlines;        // 0 or 1
    float2 Pointer;         // smoothed pointer, 0..1 across the card
    float  EdgeSoftness;    // pixels of AA on the SDF
};

#define DISP_STEPS 10

static const float3 KeyLight    = normalize(float3( 0.5,  0.9, -0.3));
static const float3 RimLight    = normalize(float3(-0.9,  0.4, -0.3));
static const float3 BounceLight = normalize(float3(-0.1, -0.9, -0.1));
static const float3 ViewDir     = float3(0.0, 0.0, 1.0);

// ----------------------------------------------------------------------------------------
//  Rounded-rectangle SDF: negative inside, zero on the edge, positive outside.
//  iq's exact form, with the half-extent shrunk by the corner radius.
// ----------------------------------------------------------------------------------------
float SdRoundedRect(float2 p, float2 halfExtent, float radius)
{
    float2 q = abs(p) - halfExtent + radius;
    return length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - radius;
}

// Gradient of the SDF, i.e. the outward surface normal in 2D.
float2 SdfGradient(float2 p, float2 halfExtent, float radius)
{
    const float e = 0.75;
    float dx = SdRoundedRect(p + float2(e, 0.0), halfExtent, radius)
             - SdRoundedRect(p - float2(e, 0.0), halfExtent, radius);
    float dy = SdRoundedRect(p + float2(0.0, e), halfExtent, radius)
             - SdRoundedRect(p - float2(0.0, e), halfExtent, radius);
    return normalize(float2(dx, dy) + 1e-6);
}

// ----------------------------------------------------------------------------------------
//  Bevel: turn the 2D distance into a 3D hemisphere normal along the rim, then flatten it
//  hard to (0,0,1) once past the bevel. sin() gives a rounded shoulder instead of a cone,
//  and the smoothstep tail guarantees the interior is exactly flat (no text distortion).
// ----------------------------------------------------------------------------------------
float3 BevelNormal(float2 p, float2 halfExtent, float radius, float bevel, out float thickness)
{
    float d = SdRoundedRect(p, halfExtent, radius);
    float inside = saturate(-d / max(bevel, 1e-3));      // 0 at the rim .. 1 deep inside
    float shoulder = saturate(1.0 - inside);
    float angle = shoulder * 1.5707963;                  // 0 .. pi/2

    float2 outward = SdfGradient(p, halfExtent, radius);
    float bend = sin(angle) * step(0.0001, -d);
    float3 n = normalize(float3(outward * bend, cos(angle)));

    // Exactly flat across the card body: gates the bevel off well before the text can move.
    float flatMask = smoothstep(0.0, 0.06, saturate(d / max(bevel, 1e-3)));
    n = normalize(lerp(n, float3(0.0, 0.0, 1.0), flatMask));

    // Written as 1 - f(0..1) rather than f(1..0): smoothstep with a reversed range is
    // undefined behaviour in HLSL, even though every compiler happens to produce a ramp.
    thickness = 1.0 - smootherstep(0.0, 1.0, saturate(-d / max(bevel, 1e-3)));
    return n;
}

// ----------------------------------------------------------------------------------------
//  Approximate visible-spectrum response for a wavelength in nanometres. Three lobes are
//  enough for a card-sized fringe: the eye reads the split as a hue shift, not as a rainbow.
// ----------------------------------------------------------------------------------------
float3 Spectrum(float wavelength)
{
    float3 rgb;
    rgb.r = exp(-0.5 * pow((wavelength - 610.0) / 42.0, 2.0));
    rgb.g = exp(-0.5 * pow((wavelength - 545.0) / 38.0, 2.0));
    rgb.b = exp(-0.5 * pow((wavelength - 465.0) / 34.0, 2.0));
    return saturate(rgb);
}

// ----------------------------------------------------------------------------------------
//  Backdrop lookup in card space, with the offset returned in normalised UV units.
// ----------------------------------------------------------------------------------------
float3 SampleBackdrop(float2 uv)
{
    float2 screenUv = (CardOrigin + uv * CardSize) / max(BackdropSize, 1.0);
    return Backdrop.SampleLevel(BackdropSampler, saturate(screenUv), 0.0).rgb;
}

// ----------------------------------------------------------------------------------------
//  Beer-Lambert: transmittance falls off exponentially with the path length through the
//  tinted medium, so the rim reads denser and more saturated than the flat body.
// ----------------------------------------------------------------------------------------
float3 BeerLambert(float3 tint, float thickness, float density)
{
    float3 sigma = max(1.0 - tint, 1e-3) * density;      // per-channel extinction
    return exp(-sigma * thickness);
}

float Specular(float3 n, float3 lightDir, float power)
{
    float3 h = normalize(lightDir + ViewDir);
    return pow(saturate(dot(n, h)), power);
}

// =========================================================================================
//  Pixel entry
// =========================================================================================
float4 main(float4 pos : SV_POSITION, float2 uv : TEXCOORD0) : SV_TARGET
{
    float2 p = (uv - 0.5) * CardSize;
    float2 halfExtent = CardSize * 0.5;
    float radius = min(CornerRadius, min(halfExtent.x, halfExtent.y));

    float d = SdRoundedRect(p, halfExtent, radius);
    float coverage = saturate(0.5 - d / max(EdgeSoftness, 1e-3));
    if (coverage <= 0.0)
    {
        return float4(0.0, 0.0, 0.0, 0.0);
    }

    float thickness;
    float3 n = BevelNormal(p, halfExtent, radius, BevelWidth, thickness);

    // The pointer tilts the key light slightly, as if the card were a physical lens that
    // leans towards the cursor. One smooth lagged sample is enough at this scale.
    float3 key = normalize(KeyLight + float3((Pointer.x - 0.5) * 0.22, (Pointer.y - 0.5) * 0.22, 0.0));

    float3 normalised = float3(n.xy, max(n.z, 0.0));
    float ndotR = saturate(dot(normalised, ViewDir));
    float fresnel = pow(1.0 - ndotR, 5.0);

    // Spectral dispersion, weighted by how far the pixel is up the bevel: the flat body
    // contributes nothing, so text never gains a colour fringe.
    float bend = saturate(1.0 - thickness);
    float3 accum = 0.0;
    float3 weight = 0.0;

    [unroll]
    for (int i = 0; i < DISP_STEPS; ++i)
    {
        float t = (float)i / (float)(DISP_STEPS - 1);
        float wavelength = lerp(430.0, 680.0, t);
        float3 band = Spectrum(wavelength);
        float2 offset = n.xy * Dispersion * bend * (t - 0.5) * 2.0;
        accum  += SampleBackdrop(uv + offset) * band;
        weight += band;
    }

    float3 base = accum / max(weight, 1e-4);

    // Beer-Lambert tint: denser where the bevel is thick, so edges go rich instead of grey.
    float3 transmit = BeerLambert(Tint.rgb, thickness, Absorb);
    float3 body = lerp(base, base * Tint.rgb, Tint.a);
    body *= lerp(1.0, transmit, thickness * 0.9);

    // Fresnel rim glow.
    body += RimColor.rgb * fresnel * RimColor.a;

    // Three catchlights: a tight key, a sharp contrasting rim, a broad low bounce.
    float keySpec = Specular(normalised, key, 200.0);
    float rimSpec = Specular(normalised, RimLight, 300.0);
    float bounceSpec = Specular(normalised, BounceLight, 30.0);

    body += RimColor.rgb * keySpec * 1.15;
    body += RimColor.rgb * rimSpec * (0.55 + 0.35 * saturate(Pointer.x));
    body += RimColor.rgb * bounceSpec * 0.35;

    // The 1px specular hairline along the outer edge, switchable from Settings.
    float hairline = (1.0 - smoothstep(0.5, 1.35, abs(d))) * Outlines;
    body = lerp(body, body + RimColor.rgb * 0.55, hairline);

    float alpha = saturate(Tint.a + fresnel * 0.35 + hairline * 0.25);
    return float4(saturate(body), alpha * coverage);
}
