// Light, added to what is behind: faces turned away from the eye glow most, scan lines run down the screen.
// In the clean theme, parts have no faces: these only hide the lines behind them, and light up the part pointed at.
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
    [[vk::location(1)]] float3 Normal : TEXCOORD1;
    [[vk::location(2)]] nointerpolation float4 Color : TEXCOORD2;
    [[vk::location(3)]] nointerpolation float4 State : TEXCOORD3;
    [[vk::location(4)]] float Fade : TEXCOORD4;
};

float4 Clean(Input input)
{
    bool isPart = input.State.w < -0.5;
    if (frame.Pass.x < HiddenPass)
    {
        if (!isPart || input.State.w < -1.5 || input.Color.a < 0.5)
        {
            discard;
        }

        return 0.0; // Only its depth is kept.
    }

    float left = 1.0 - input.Fade;
    float glow = isPart ? 0.10 * input.State.x : 0.45 * input.State.z; // Else beams, smoke.
    return float4(input.Color.rgb * input.Color.a * glow * left * left, 0.0);
}

float4 main(Input input) : SV_Target0
{
    if (frame.Pass.x >= DepthPass)
    {
        return Clean(input);
    }

    float edge = FormingEdge(input.World.y, frame.Screen.w);
    if (edge < 0.0)
    {
        discard;
    }

    float3 view = normalize(frame.EyeTime.xyz - input.World);
    float facing = abs(dot(normalize(input.Normal), view));
    float rim = pow(1.0 - facing, 2.5);
    float scan = 0.82 + 0.18 * sin(input.Pixel.y * 1.5708 / frame.Screen.z - frame.EyeTime.w * 5.0);
    float glow = input.State.z * (0.35 + 1.6 * rim) * (1.0 + 2.2 * input.State.x) * scan;
    glow += Flow(input.World, frame, input.State.y) * (0.12 + 0.3 * rim);
    glow += edge * 0.35 * input.State.z;
    float left = 1.0 - input.Fade;
    return float4(input.Color.rgb * input.Color.a * glow * left * left, 0.0);
}
