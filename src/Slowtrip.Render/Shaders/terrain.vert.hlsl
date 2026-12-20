// SDL_GPU binding model (SPIR-V): vertex uniform buffers live in set 1.
[[vk::binding(0, 1)]]
cbuffer Frame : register(b0, space1)
{
    float4x4 ViewProj; // Uploaded from System.Numerics (row-vector); see Camera.cs.
};

struct Input
{
    [[vk::location(0)]] float3 Position : TEXCOORD0;
    [[vk::location(1)]] float4 Normal : TEXCOORD1; // BYTE4_NORM, per face. w: hills weight, -1 on water.
    [[vk::location(2)]] float4 Albedo : TEXCOORD2; // UBYTE4_NORM, per face. a: mountains weight.
};

struct Output
{
    float4 Clip : SV_Position;
    [[vk::location(0)]] float3 World : TEXCOORD0;
    [[vk::location(1)]] nointerpolation float3 Normal : TEXCOORD1;
    [[vk::location(2)]] nointerpolation float3 Albedo : TEXCOORD2;
    [[vk::location(3)]] float2 Blend : TEXCOORD3; // Hills, mountains: interpolated for smooth biome borders.
    [[vk::location(4)]] nointerpolation float2 Face : TEXCOORD4; // x: height of the provoking vertex. y: 1 on water.
};

Output main(Input input)
{
    Output o;
    o.Clip = mul(ViewProj, float4(input.Position, 1.0));
    o.World = input.Position;
    o.Normal = input.Normal.xyz;
    o.Albedo = input.Albedo.rgb;
    o.Blend = float2(max(input.Normal.w, 0.0), input.Albedo.a);
    o.Face = float2(input.Position.y, input.Normal.w < -0.5 ? 1.0 : 0.0);
    return o;
}
