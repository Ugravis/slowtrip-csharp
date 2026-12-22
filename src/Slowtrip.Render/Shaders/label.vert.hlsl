// SDL_GPU binding model (SPIR-V): vertex uniform buffers live in set 1.
// World-space text quads (LabelRenderer.cs), shaded by imgui.frag: color times the font atlas.
[[vk::binding(0, 1)]]
cbuffer Frame : register(b0, space1)
{
    float4x4 ViewProj; // Uploaded from System.Numerics (row-vector); see Camera.cs.
};

struct Input
{
    [[vk::location(0)]] float3 Position : TEXCOORD0; // World space, already facing the camera.
    [[vk::location(1)]] float2 Uv : TEXCOORD1; // Font atlas.
    [[vk::location(2)]] float4 Color : TEXCOORD2; // UBYTE4_NORM.
};

struct Output
{
    float4 Clip : SV_Position;
    [[vk::location(0)]] float2 Uv : TEXCOORD0;
    [[vk::location(1)]] float4 Color : TEXCOORD1;
};

Output main(Input input)
{
    Output o;
    o.Clip = mul(ViewProj, float4(input.Position, 1.0));
    o.Uv = input.Uv;
    o.Color = input.Color;
    return o;
}
