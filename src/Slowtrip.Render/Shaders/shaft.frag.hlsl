// Shafts: two bands wound round them, so their rotation shows. Drawn per pixel, sized in metres.
#include "surface.hlsli"

static const float AROUND = 2.0; // Bands round the shaft.
static const float PER_METRE = 5.0;

struct Input
{
    [[vk::location(0)]] float3 World : TEXCOORD0;
    [[vk::location(1)]] float3 Normal : TEXCOORD1;
    [[vk::location(2)]] float2 Wind : TEXCOORD2; // x: turns round the axis. y: metres along it.
    [[vk::location(3)]] nointerpolation float4 Base : TEXCOORD3; // a: how much of the stripes shows.
    [[vk::location(4)]] nointerpolation float3 Stripe : TEXCOORD4;
};

float4 main(Input input) : SV_Target0
{
    float phase = input.Wind.x * AROUND + input.Wind.y * PER_METRE;
    float width = max(fwidth(phase), 1e-4);
    float edge = abs(frac(phase) - 0.5) - 0.25; // Negative within a band, half the pitch wide.
    float band = saturate(0.5 - edge / width);
    band = lerp(0.5, band, input.Base.a * saturate(1.5 - width)); // Turning fast or far away: their mean.
    float3 n = normalize(input.Normal);
    float3 color = LitSurface(lerp(input.Base.rgb, input.Stripe, band), input.World, n);
    return float4(WithFog(color, input.World), 1.0);
}
