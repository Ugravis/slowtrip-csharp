// SDL_GPU binding model (SPIR-V): fragment uniform buffers live in set 3.
// Layout must match TerrainLighting (TerrainRenderer.cs): props are lit like the terrain.
[[vk::binding(0, 3)]]
cbuffer Lighting : register(b0, space3)
{
    float4 SunDirection; // xyz: direction towards the sun, normalized. w: ambient.
    float4 CameraPosition; // xyz: world position. w: fog density.
    float4 FogColor; // rgb.
};

#include "lighting.hlsli"

// Normal interpolated: flat where a face's vertices share it (boxes), smooth on spheres. No shadows.
struct Input
{
    [[vk::location(0)]] float3 World : TEXCOORD0;
    [[vk::location(1)]] float3 Normal : TEXCOORD1;
    [[vk::location(2)]] nointerpolation float4 Albedo : TEXCOORD2; // a: opacity, blended by the translucent pipeline.
    [[vk::location(3)]] nointerpolation float Flags : TEXCOORD3; // 1: glows at its albedo, unlit (lamps). 0.5: 1 m grid. -1: faceted (wheels).
};

// Share of a pixel covered by grid lines of a spacing and width, in meters. Lines keep at least
// a pixel and fade out where the cells get smaller than a few pixels.
float GridCoverage(float2 p, float spacing, float width)
{
    float2 fw = max(fwidth(p), 1e-4);
    float2 d = abs(frac(p / spacing + 0.5) - 0.5) * spacing;
    float2 w = max(width, fw);
    float2 lines = saturate((w * 0.5 - d) / fw + 0.5) * saturate(width / fw);
    float fade = saturate(spacing / max(fw.x, fw.y) * 0.25 - 1.0);
    return max(lines.x, lines.y) * fade;
}

// Lab-floor grid on any face: world coordinates of the plane the face is closest to.
float SurfaceGrid(float3 world, float3 n)
{
    float3 a = abs(n);
    float2 p = a.y >= a.x && a.y >= a.z ? world.xz : a.x >= a.z ? world.zy : world.xy;
    return max(0.45 * GridCoverage(p, 1.0, 0.03), 0.7 * GridCoverage(p, 10.0, 0.08));
}

float4 main(Input input) : SV_Target0
{
    float3 n = normalize(input.Normal); // SNORM8 quantization, interpolation.
    if (input.Flags < -0.5)
    {
        // Faces bent by the vertex shader: their true slope, on the side the vertex normal gives.
        float3 face = normalize(cross(ddx(input.World), ddy(input.World)));
        n = dot(face, n) < 0.0 ? -face : face;
    }

    bool emissive = input.Flags > 0.75;
    float3 albedo = input.Albedo.rgb;
    if (input.Flags > 0.25 && !emissive)
    {
        albedo *= 1.0 - 0.45 * SurfaceGrid(input.World, n); // Darker lines in the surface's own color.
    }

    float sun = saturate(dot(n, SunDirection.xyz) * 0.5 + 0.5); // Half-Lambert: faces turned away are not black.
    float3 sky = lerp(float3(0.30, 0.28, 0.25), float3(0.55, 0.65, 0.80), n.y * 0.5 + 0.5);
    float3 color = emissive
        ? albedo
        : albedo * (sun * FogColor.w * float3(1.0, 0.95, 0.85) + sky * SunDirection.w + SpotLighting(input.World, n));

    float dist = length(input.World - CameraPosition.xyz);
    float fog = 1.0 - exp(-dist * CameraPosition.w);
    return float4(lerp(color, FogColor.rgb, fog), input.Albedo.a);
}
