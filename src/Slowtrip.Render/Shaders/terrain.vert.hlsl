// SDL_GPU binding model (SPIR-V): vertex uniform buffers live in set 1.
[[vk::binding(0, 1)]]
cbuffer Frame : register(b0, space1)
{
    float4x4 ViewProj; // Uploaded from System.Numerics (row-vector); see Camera.cs.
};

struct Input
{
    [[vk::location(0)]] float3 Position : TEXCOORD0;
    [[vk::location(1)]] float3 Normal : TEXCOORD1;
};

struct Output
{
    float4 Clip : SV_Position;
    [[vk::location(0)]] float3 World : TEXCOORD0;
    [[vk::location(1)]] float3 Normal : TEXCOORD1;
};

Output main(Input input)
{
    Output o;
    o.Clip = mul(ViewProj, float4(input.Position, 1.0));
    o.World = input.Position;
    o.Normal = input.Normal;
    return o;
}
