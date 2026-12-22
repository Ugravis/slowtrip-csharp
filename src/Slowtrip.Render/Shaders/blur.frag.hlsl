// One direction of a separable Gaussian blur, sigma 3 texels, 17 wide: each sample between two texels
// reads both at once (linear filtering).
[[vk::binding(0, 2)]]
Texture2D<float4> Source : register(t0, space2);
SamplerState SourceSampler : register(s0, space2);

[[vk::binding(0, 3)]]
cbuffer Direction : register(b0, space3)
{
    float2 Step; // One texel along the blur, in texture coordinates.
    float2 Unused;
};

static const float Weights[5] = { 0.133571, 0.233308, 0.135928, 0.051383, 0.012595 };
static const float Offsets[5] = { 0.000000, 1.458430, 3.403985, 5.351806, 7.302941 };

float4 main([[vk::location(0)]] float2 uv : TEXCOORD0) : SV_Target0
{
    float3 color = Source.Sample(SourceSampler, uv).rgb * Weights[0];
    for (int i = 1; i < 5; i++)
    {
        color += Source.Sample(SourceSampler, uv + Step * Offsets[i]).rgb * Weights[i];
        color += Source.Sample(SourceSampler, uv - Step * Offsets[i]).rgb * Weights[i];
    }

    return float4(color, 1.0);
}
