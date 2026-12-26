#include "hologram.hlsli"
#include "hologram_parts.hlsli"

struct Input
{
    [[vk::location(0)]] float3 Position : TEXCOORD0;
    [[vk::location(1)]] float4 Normal : TEXCOORD1;
    [[vk::location(2)]] uint Part : TEXCOORD2;
};

struct Output
{
    float4 Clip : SV_Position;
    [[vk::location(0)]] float3 World : TEXCOORD0;
    [[vk::location(1)]] float3 Normal : TEXCOORD1;
    [[vk::location(2)]] nointerpolation float4 Color : TEXCOORD2;
    [[vk::location(3)]] nointerpolation float4 State : TEXCOORD3;
    [[vk::location(4)]] float Fade : TEXCOORD4; // 0 in full, 1 gone.
};

Output main(Input input)
{
    Part part = parts[input.Part];
    float4 world = mul(part.World, float4(input.Position, 1.0));
    Output o;
    o.Clip = mul(frame.ViewProj, float4(world.xyz, 1.0));
    o.Clip.z = frame.Pass.x >= DepthPass ? CleanDepth(o.Clip, part.State) : o.Clip.z;
    o.World = world.xyz;
    o.Normal = mul(part.World, float4(input.Normal.xyz, 0.0)).xyz;
    o.Color = part.Color;
    o.State = part.State;
    o.Fade = input.Normal.w;
    return o;
}
