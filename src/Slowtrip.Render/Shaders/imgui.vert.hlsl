[[vk::binding(0, 1)]]
cbuffer Transform : register(b0, space1)
{
    float2 Scale;
    float2 Translate;
};

struct Input
{
    [[vk::location(0)]] float2 Position : TEXCOORD0;
    [[vk::location(1)]] float2 Uv : TEXCOORD1;
    [[vk::location(2)]] float4 Color : TEXCOORD2;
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
    o.Clip = float4(input.Position * Scale + Translate, 0.0, 1.0);
    o.Uv = input.Uv;
    o.Color = input.Color;
    return o;
}
