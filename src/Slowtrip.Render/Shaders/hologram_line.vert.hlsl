// One instance per line, widened to a strip of constant width on the screen.
#include "hologram.hlsli"
#include "hologram_parts.hlsli"

struct Input
{
    [[vk::location(0)]] float3 Start : TEXCOORD0;
    [[vk::location(1)]] uint4 Meta : TEXCOORD1; // x: part. y: 1 dashed. z: brightness, 0..255.
    [[vk::location(2)]] float3 End : TEXCOORD2;
    uint Vertex : SV_VertexID;
};

struct Output
{
    float4 Clip : SV_Position;
    [[vk::location(0)]] float3 World : TEXCOORD0;
    [[vk::location(1)]] noperspective float Side : TEXCOORD1; // px from the line.
    [[vk::location(2)]] float Along : TEXCOORD2; // m from its start.
    [[vk::location(3)]] nointerpolation float4 Color : TEXCOORD3;
    [[vk::location(4)]] nointerpolation float4 State : TEXCOORD4;
    [[vk::location(5)]] nointerpolation float2 Kind : TEXCOORD5; // x: dashed. y: brightness.
};

Output main(Input input)
{
    // Two triangles: (start, end, start), (start, end, end).
    bool atEnd = input.Vertex == 1 || input.Vertex == 4 || input.Vertex == 5;
    float side = (input.Vertex == 0 || input.Vertex == 1 || input.Vertex == 4) ? -1.0 : 1.0;

    Part part = parts[input.Meta.x];
    float3 start = mul(part.World, float4(input.Start, 1.0)).xyz;
    float3 end = mul(part.World, float4(input.End, 1.0)).xyz;
    float4 a = mul(frame.ViewProj, float4(start, 1.0));
    float4 b = mul(frame.ViewProj, float4(end, 1.0));
    float2 across = (b.xy / max(b.w, 0.01) - a.xy / max(a.w, 0.01)) * frame.Screen.xy;
    float size = length(across);
    float2 normal = size > 1e-4 ? float2(-across.y, across.x) / size : float2(1.0, 0.0);
    float reach = (frame.Screen.z * (1.0 + 0.8 * part.State.x) + 1.0) * side; // One pixel more to fade out.

    Output o;
    o.Clip = atEnd ? b : a;
    o.Clip.xy += normal * reach * 2.0 / frame.Screen.xy * o.Clip.w;
    if (frame.Pass.x >= DepthPass)
    {
        o.Clip.z *= 1.0 + 0.012 / max(o.Clip.w, 0.05); // 12 mm nearer than the faces it borders (reversed-Z).
        o.Clip.z = CleanDepth(o.Clip, part.State);
    }

    o.World = atEnd ? end : start;
    o.Side = reach;
    o.Along = atEnd ? distance(start, end) : 0.0;
    o.Color = part.Color;
    o.State = part.State;
    o.Kind = float2(input.Meta.y, input.Meta.z / 255.0);
    return o;
}
