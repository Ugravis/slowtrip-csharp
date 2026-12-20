struct Input
{
    [[vk::location(0)]] float4 Color : TEXCOORD0;
};

float4 main(Input input) : SV_Target0
{
    return input.Color;
}
