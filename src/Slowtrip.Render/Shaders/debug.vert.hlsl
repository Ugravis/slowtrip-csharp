[[vk::binding(0, 1)]]
cbuffer Frame : register(b0, space1)
{
    float4x4 ViewProj;
};

struct Input
{
    [[vk::location(0)]] float3 Position : TEXCOORD0;
    [[vk::location(1)]] float4 Color : TEXCOORD1;
};

struct Output
{
    float4 Clip : SV_Position;
    [[vk::location(0)]] float4 Color : TEXCOORD0;
};

Output main(Input input)
{
    Output o;
    o.Clip = mul(ViewProj, float4(input.Position, 1.0));
    o.Color = input.Color;
    return o;
}
