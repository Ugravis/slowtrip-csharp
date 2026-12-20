// SDL_GPU binding model (SPIR-V): fragment uniform buffers live in set 3.
// Layout must match TerrainFragmentUniforms (TerrainRenderer.cs).
[[vk::binding(0, 3)]]
cbuffer Lighting : register(b0, space3)
{
    float4 SunDirection; // xyz: direction towards the sun, normalized.
    float4 CameraPosition; // xyz: world position. w: fog density.
    float4 FogColor; // rgb.
    float4 View; // x: mode (0 normal, 1 biomes, 2 altitude, 3 slope). y: contour interval, 0 = off. z, w: altitude range.
    float4 BiomeColors[4]; // rgb, indexed by Biome.
    float4 AltitudeRamp[5]; // rgb, evenly spaced over the altitude range.
    float4 SlopeBins[6]; // rgb, a: upper bound of the bin in degrees.
};

// Flat shading: normal and albedo are constant per face (baked by TerrainMesher). No shadows.
struct Input
{
    [[vk::location(0)]] float3 World : TEXCOORD0;
    [[vk::location(1)]] nointerpolation float4 Normal : TEXCOORD1; // w: biome id / 127, 1 = water surface.
    [[vk::location(2)]] nointerpolation float3 Albedo : TEXCOORD2;
};

float3 AltitudeColor(float y)
{
    float t = saturate((y - View.z) / max(View.w - View.z, 1e-3)) * 4.0;
    int i = min((int)t, 3);
    return lerp(AltitudeRamp[i].rgb, AltitudeRamp[i + 1].rgb, t - i);
}

float3 SlopeColor(float normalY)
{
    float degrees = acos(saturate(normalY)) * 57.29578;
    for (int i = 0; i < 5; i++)
    {
        if (degrees < SlopeBins[i].a)
        {
            return SlopeBins[i].rgb;
        }
    }

    return SlopeBins[5].rgb;
}

float4 main(Input input) : SV_Target0
{
    float3 n = normalize(input.Normal.xyz); // SNORM8 quantization.
    int id = (int)round(input.Normal.w * 127.0);
    bool water = id == 127;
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
        float3 flat = mode == 1 ? BiomeColors[water ? 3 : clamp(id, 0, 3)].rgb
            : mode == 2 ? AltitudeColor(input.World.y)
            : SlopeColor(n.y);
        color = flat * (0.6 + 0.4 * sun); // Mild lighting keeps the relief readable.
    }

    // Contour lines, one screen pixel wide whatever the distance. Not on the water plane.
    if (View.y > 0.0 && !water)
    {
        float h = input.World.y / View.y;
        float edge = abs(frac(h - 0.5) - 0.5) / max(fwidth(h), 1e-4);
        color = lerp(color * 0.35, color, saturate(edge));
    }

    float dist = length(input.World - CameraPosition.xyz);
    float fog = 1.0 - exp(-dist * CameraPosition.w);
    return float4(lerp(color, FogColor.rgb, fog), 1.0);
}
