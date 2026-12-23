// Light and fog on props, vehicles and shafts: fragment uniform buffers 0 (this one) and 1 (lighting.hlsli).
// Layout must match TerrainLighting (TerrainRenderer.cs): props are lit like the terrain.
[[vk::binding(0, 3)]]
cbuffer Lighting : register(b0, space3)
{
    float4 SunDirection; // xyz: direction towards the sun, normalized. w: ambient.
    float4 CameraPosition; // xyz: world position. w: fog density.
    float4 FogColor; // rgb.
};

#include "lighting.hlsli"

// Sun, sky and spots on a surface. No shadows.
float3 LitSurface(float3 albedo, float3 world, float3 n)
{
    float sun = saturate(dot(n, SunDirection.xyz) * 0.5 + 0.5); // Half-Lambert: faces turned away are not black.
    float3 sky = lerp(float3(0.30, 0.28, 0.25), float3(0.55, 0.65, 0.80), n.y * 0.5 + 0.5);
    return albedo * (sun * FogColor.w * float3(1.0, 0.95, 0.85) + sky * SunDirection.w + SpotLighting(world, n));
}

float3 WithFog(float3 color, float3 world)
{
    float dist = length(world - CameraPosition.xyz);
    float fog = 1.0 - exp(-dist * CameraPosition.w);
    return lerp(color, FogColor.rgb, fog);
}
