#include "hologram.hlsli"

[[vk::binding(0, 3)]]
cbuffer Frame : register(b0, space3)
{
    HologramFrame frame;
};

struct Input
{
    float4 Pixel : SV_Position;
    [[vk::location(0)]] float3 World : TEXCOORD0;
    [[vk::location(1)]] noperspective float Side : TEXCOORD1;
    [[vk::location(2)]] float Along : TEXCOORD2;
    [[vk::location(3)]] nointerpolation float4 Color : TEXCOORD3;
    [[vk::location(4)]] nointerpolation float4 State : TEXCOORD4;
    [[vk::location(5)]] nointerpolation float2 Kind : TEXCOORD5;
};

float4 main(Input input) : SV_Target0
{
    bool ground = input.State.w > 0.5; // The projector's floor: always there.
    float edge = ground ? 0.0 : FormingEdge(input.World.y, frame.Screen.w);
    if (edge < 0.0 || (input.Kind.x > 0.5 && frac(input.Along * 9.0) > 0.55))
    {
        discard;
    }

    float cover = saturate(frame.Screen.z * (1.0 + 0.8 * input.State.x) + 0.5 - abs(input.Side));
    float glow = input.Kind.y * (1.0 + 0.8 * input.State.x) + Flow(input.World, frame, input.State.y) * 0.7 + edge * 0.8;
    float3 color = lerp(input.Color.rgb, 1.0, saturate(edge * 0.6 + input.State.x * 0.35));
    return float4(color * input.Color.a * glow * cover, 0.0);
}
