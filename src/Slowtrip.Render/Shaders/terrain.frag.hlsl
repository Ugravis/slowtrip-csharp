// SDL_GPU binding model (SPIR-V): fragment uniform buffers live in set 3.
// Layout must match TerrainFragmentUniforms (TerrainView.cs).
[[vk::binding(0, 3)]]
cbuffer Lighting : register(b0, space3)
{
    float4 SunDirection; // xyz: direction towards the sun, normalized. w: ambient.
    float4 CameraPosition; // xyz: world position. w: fog density.
    float4 FogColor; // rgb.
    float4 View; // x: mode (0 normal, 1 biomes, 2 altitude, 3 slope). y: contour interval, 0 = off. z, w: altitude range.
    float4 View2; // x: every how many contours a major (thick) one. y: water level.
    float4 BiomeColors[4]; // rgb, indexed by Biome.
    float4 AltitudeRamp[5]; // rgb, evenly spaced over the altitude range.
    float4 SlopeStops[6]; // rgb, a: angle in degrees. Linear ramp between stops.
    float4 Markings; // x: floor grid spacing, 0 = off. y: spawn outline width. z: spawn outline opacity. w: parking slot count, 0 = off.
    float4 SpawnRect; // xy: centre (world XZ). zw: half size, 0 = off.
    float4 GridOrigin; // xy: world XZ of the grid's axis lines.
    float4 ParkingRect; // xy: centre (world XZ). zw: half size. Split along X into Markings.w equal slots.
};

#include "lighting.hlsli"

// Flat shading: normal and albedo are constant per face (baked by TerrainMesher). No shadows.
struct Input
{
    [[vk::location(0)]] float3 World : TEXCOORD0;
    [[vk::location(1)]] nointerpolation float3 Normal : TEXCOORD1;
    [[vk::location(2)]] nointerpolation float3 Albedo : TEXCOORD2;
    [[vk::location(3)]] float2 Blend : TEXCOORD3;
    [[vk::location(4)]] nointerpolation float2 Face : TEXCOORD4;
};

// One color per face: the face's (provoking vertex) height, not the pixel's.
float3 AltitudeColor(float y)
{
    float t = saturate((y - View.z) / max(View.w - View.z, 1e-3)) * 4.0;
    int i = min((int)t, 3);
    return lerp(AltitudeRamp[i].rgb, AltitudeRamp[i + 1].rgb, t - i);
}

float3 SlopeColor(float normalY)
{
    float degrees = acos(saturate(normalY)) * 57.29578;
    float3 color = SlopeStops[0].rgb;
    for (int i = 1; i < 6; i++)
    {
        float t = saturate((degrees - SlopeStops[i - 1].a) / max(SlopeStops[i].a - SlopeStops[i - 1].a, 1e-3));
        color = lerp(color, SlopeStops[i].rgb, t);
    }

    return color;
}

// Per pixel: borders follow the interpolated weights (lakes: the water level), not face edges.
float3 BiomeColor(float2 blend, float y)
{
    if (y < View2.y)
    {
        return BiomeColors[3].rgb;
    }

    float plains = 1.0 - blend.x - blend.y;
    if (blend.y > blend.x && blend.y > plains)
    {
        return BiomeColors[2].rgb;
    }

    return blend.x > plains ? BiomeColors[1].rgb : BiomeColors[0].rgb;
}

// Coverage of world-space lines every `spacing` meters along X and Z, `width` meters wide.
// Antialiased; at least one pixel wide but dimmed when thinner; fades out as cells shrink
// below ~8 pixels, so distant grids never shimmer.
float GridCoverage(float2 p, float spacing, float width)
{
    float2 fw = max(fwidth(p), 1e-4);
    float2 d = abs(frac(p / spacing + 0.5) - 0.5) * spacing;
    float2 w = max(width, fw);
    float2 lines = saturate((w * 0.5 - d) / fw + 0.5) * saturate(width / fw);
    float fade = saturate(spacing / max(fw.x, fw.y) * 0.25 - 1.0);
    return max(lines.x, lines.y) * fade;
}

// Coverage of a single line at d = 0, `width` meters wide. Never fades: the axes stay visible.
float AxisCoverage(float d, float width)
{
    float fw = max(fwidth(d), 1e-4);
    return saturate((max(width, fw) * 0.5 - abs(d)) / fw + 0.5) * max(saturate(width / fw), 0.5);
}

// Coverage of the spawn rectangle outline, centred on its edges. Chebyshev distance: square
// corners inside and out.
float SpawnOutline(float2 p)
{
    float2 q = abs(p - SpawnRect.xy) - SpawnRect.zw;
    float sd = max(q.x, q.y);
    float fw = max(fwidth(sd), 1e-4);
    float width = Markings.y;
    return saturate((max(width, fw) * 0.5 - abs(sd)) / fw + 0.5) * saturate(width / fw);
}

// Coverage of the parking row: its outline plus the lines between slots, drawn like the spawn outline.
float ParkingLines(float2 p)
{
    float2 local = p - ParkingRect.xy;
    float2 q = abs(local) - ParkingRect.zw;
    float slot = 2.0 * ParkingRect.z / Markings.w;
    float divider = (abs(frac((local.x + ParkingRect.z) / slot + 0.5) - 0.5) * slot) * (q.y <= 0.0 ? 1.0 : 1e4);
    float sd = min(abs(max(q.x, q.y)), max(divider, q.x));
    float fw = max(fwidth(sd), 1e-4);
    float width = Markings.y;
    return saturate((max(width, fw) * 0.5 - sd) / fw + 0.5) * saturate(width / fw);
}

float4 main(Input input) : SV_Target0
{
    float3 n = normalize(input.Normal); // SNORM8 quantization.
    bool water = input.Face.y > 0.5;
    int mode = (int)View.x;

    float sun = saturate(dot(n, SunDirection.xyz) * 0.5 + 0.5); // Half-Lambert: faces turned away are not black.
    float3 color;
    if (mode == 0 || (water && mode != 1))
    {
        float3 sky = lerp(float3(0.30, 0.28, 0.25), float3(0.55, 0.65, 0.80), n.y * 0.5 + 0.5);
        color = input.Albedo * (sun * FogColor.w * float3(1.0, 0.95, 0.85) + sky * SunDirection.w + SpotLighting(input.World, n));
    }
    else
    {
        float3 flat = mode == 1 ? (water ? BiomeColors[3].rgb : BiomeColor(input.Blend, input.World.y))
            : mode == 2 ? AltitudeColor(input.Face.x)
            : SlopeColor(n.y);
        color = flat * (0.6 + 0.4 * sun); // Mild lighting keeps the relief readable.
    }

    // Floor grid (Lab): thin lines every cell, thicker every 10th, axes through the origin in
    // color: red along X, blue along Z.
    if (Markings.x > 0.0 && !water)
    {
        float2 p = input.World.xz - GridOrigin.xy;
        float minor = GridCoverage(p, Markings.x, 0.03);
        float major = GridCoverage(p, Markings.x * 10.0, 0.08);
        color = lerp(color, float3(0.22, 0.23, 0.25), max(0.45 * minor, 0.7 * major));
        color = lerp(color, float3(0.85, 0.15, 0.12), AxisCoverage(p.y, 0.12)); // Line z = origin: X axis.
        color = lerp(color, float3(0.15, 0.35, 0.90), AxisCoverage(p.x, 0.12)); // Line x = origin: Z axis.
    }

    // Contour lines, constant screen width at any distance; every View2.x-th one is a thick
    // major (index) contour, as on topographic maps. Not on the water plane.
    if (View.y > 0.0 && !water)
    {
        float h = input.World.y / View.y;
        float pixels = abs(frac(h - 0.5) - 0.5) / max(fwidth(h), 1e-4);
        float major = View2.x * View.y;
        float hm = input.World.y / major;
        float majorPixels = abs(frac(hm - 0.5) - 0.5) / max(fwidth(hm), 1e-4);
        float minorLine = 1.0 - saturate(pixels - 0.25);
        float majorLine = 1.0 - saturate(majorPixels - 1.25);
        color = lerp(color, float3(1.0, 1.0, 1.0), 0.6 * max(minorLine, majorLine)); // White lines.
    }

    if (SpawnRect.z > 0.0)
    {
        color = lerp(color, float3(1.0, 1.0, 1.0), Markings.z * SpawnOutline(input.World.xz));
    }

    if (Markings.w > 0.0)
    {
        color = lerp(color, float3(1.0, 1.0, 1.0), Markings.z * ParkingLines(input.World.xz));
    }

    float dist = length(input.World - CameraPosition.xyz);
    float fog = 1.0 - exp(-dist * CameraPosition.w);
    return float4(lerp(color, FogColor.rgb, fog), 1.0);
}
