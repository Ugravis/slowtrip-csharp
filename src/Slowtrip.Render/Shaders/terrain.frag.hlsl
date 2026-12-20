// SDL_GPU binding model (SPIR-V): fragment uniform buffers live in set 3.
[[vk::binding(0, 3)]]
cbuffer Lighting : register(b0, space3)
{
    float4 SunDirection; // xyz: direction towards the sun, normalized.
    float4 CameraPosition; // xyz: world position. w: fog density.
    float4 FogColor; // rgb. a: max terrain height, for color banding.
};

struct Input
{
    [[vk::location(0)]] float3 World : TEXCOORD0;
    [[vk::location(1)]] float3 Normal : TEXCOORD1;
};

float4 main(Input input) : SV_Target0
{
    float3 n = normalize(input.Normal);
    float slope = 1.0 - n.y;
    float height01 = saturate(input.World.y / FogColor.a);

    float3 grass = lerp(float3(0.25, 0.42, 0.16), float3(0.42, 0.46, 0.24), height01);
    float3 rock = float3(0.42, 0.38, 0.34);
    float3 albedo = lerp(grass, rock, smoothstep(0.25, 0.45, slope));

    float sun = saturate(dot(n, SunDirection.xyz));
    float3 sky = lerp(float3(0.30, 0.28, 0.25), float3(0.55, 0.65, 0.80), n.y * 0.5 + 0.5);
    float3 color = albedo * (sun * float3(1.0, 0.95, 0.85) + sky * 0.35);

    float dist = length(input.World - CameraPosition.xyz);
    float fog = 1.0 - exp(-dist * CameraPosition.w);
    return float4(lerp(color, FogColor.rgb, fog), 1.0);
}
