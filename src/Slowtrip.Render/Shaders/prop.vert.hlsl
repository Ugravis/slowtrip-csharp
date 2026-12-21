// SDL_GPU binding model (SPIR-V): vertex uniform buffers live in set 1.
[[vk::binding(0, 1)]]
cbuffer Frame : register(b0, space1)
{
    float4x4 ViewProj; // Uploaded from System.Numerics (row-vector); see Camera.cs.
};

struct Input
{
    [[vk::location(0)]] float3 Position : TEXCOORD0; // World space: props are baked in place.
    [[vk::location(1)]] float4 Normal : TEXCOORD1; // BYTE4_NORM. Per face on boxes, per vertex on smooth shapes. w: 1 emissive, 0.5 gridded.
    [[vk::location(2)]] float4 Albedo : TEXCOORD2; // UBYTE4_NORM, per face. a: opacity (translucent pipeline only).
};

struct Output
{
    float4 Clip : SV_Position;
    [[vk::location(0)]] float3 World : TEXCOORD0;
    [[vk::location(1)]] float3 Normal : TEXCOORD1;
    [[vk::location(2)]] nointerpolation float4 Albedo : TEXCOORD2;
    [[vk::location(3)]] nointerpolation float Flags : TEXCOORD3; // Normal w.
};

Output main(Input input)
{
    Output o;
    o.Clip = mul(ViewProj, float4(input.Position, 1.0));
    o.World = input.Position;
    o.Normal = input.Normal.xyz;
    o.Albedo = input.Albedo;
    o.Flags = input.Normal.w;
    return o;
}
