// One triangle covering the target, no vertex buffer.
struct Output
{
    float4 Clip : SV_Position;
    [[vk::location(0)]] float2 Uv : TEXCOORD0;
};

Output main(uint id : SV_VertexID)
{
    Output o;
    o.Uv = float2((id << 1) & 2, id & 2);
    o.Clip = float4(o.Uv.x * 2.0 - 1.0, 1.0 - o.Uv.y * 2.0, 0.0, 1.0);
    return o;
}
