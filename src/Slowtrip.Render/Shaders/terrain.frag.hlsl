// SDL_GPU binding model (SPIR-V): fragment uniform buffers live in set 3.
// Layout must match TerrainFragmentUniforms (TerrainView.cs).
[[vk::binding(0, 3)]]
cbuffer Lighting : register(b0, space3)
{
    float4 SunDirection; // xyz: direction towards the sun, normalized.
    float4 CameraPosition; // xyz: world position. w: fog density.
    float4 FogColor; // rgb.
    float4 View; // x: mode (0 normal, 1 biomes, 2 altitude, 3 slope). y: contour interval, 0 = off. z, w: altitude range.
    float4 View2; // x: every how many contours a major (thick) one. y: water level.
    float4 BiomeColors[4]; // rgb, indexed by Biome.
    float4 AltitudeRamp[5]; // rgb, evenly spaced over the altitude range.
    float4 SlopeStops[6]; // rgb, a: angle in degrees. Linear ramp between stops.
};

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

float4 main(Input input) : SV_Target0
{
    float3 n = normalize(input.Normal); // SNORM8 quantization.
    bool water = input.Face.y > 0.5;
    int mode = (int)View.x;

    float sun = saturate(dot(n, SunDirection.xyz));
    float3 color;
    if (mode == 0 || (water && mode != 1))
    {
        float3 sky = lerp(float3(0.30, 0.28, 0.25), float3(0.55, 0.65, 0.80), n.y * 0.5 + 0.5);
        color = input.Albedo * (sun * float3(1.0, 0.95, 0.85) + sky * 0.35);
    }
    else
    {
        float3 flat = mode == 1 ? (water ? BiomeColors[3].rgb : BiomeColor(input.Blend, input.World.y))
            : mode == 2 ? AltitudeColor(input.Face.x)
            : SlopeColor(n.y);
        color = flat * (0.6 + 0.4 * sun); // Mild lighting keeps the relief readable.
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

    float dist = length(input.World - CameraPosition.xyz);
    float fog = 1.0 - exp(-dist * CameraPosition.w);
    return float4(lerp(color, FogColor.rgb, fog), 1.0);
}
