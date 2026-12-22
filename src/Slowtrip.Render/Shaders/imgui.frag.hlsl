// SDL_GPU binding model (SPIR-V): fragment samplers live in set 2 as combined image samplers.
// compile-shaders.sh passes --auto-sampled-textures so the texture/sampler pair is combined.
[[vk::binding(0, 2)]]
Texture2D<float4> Atlas : register(t0, space2);
SamplerState AtlasSampler : register(s0, space2);

struct Input
{
    [[vk::location(0)]] float2 Uv : TEXCOORD0;
    [[vk::location(1)]] float4 Color : TEXCOORD1;
};

float4 main(Input input) : SV_Target0
{
    return input.Color * Atlas.Sample(AtlasSampler, input.Uv);
}
