// One turning shaft, from a unit mesh (ShaftMesh.cs) stretched between its two joints.
// SDL_GPU binding model (SPIR-V): vertex uniform buffers in set 1.
[[vk::binding(0, 1)]]
cbuffer Frame : register(b0, space1)
{
    float4x4 ViewProj; // Uploaded from System.Numerics (row-vector); see Camera.cs.
};

// Layout must match ShaftInstance (ShaftRenderer.cs).
[[vk::binding(1, 1)]]
cbuffer Shaft : register(b1, space1)
{
    float4x4 World; // Shaft to world: along Z, from the origin.
    float4 Shape; // x: radius, y: length, z: angle turned, w: how much of the stripes shows.
    float4 Base; // rgb.
    float4 Stripe; // rgb.
};

struct Input
{
    [[vk::location(0)]] float4 Place : TEXCOORD0; // xyz: from the end, in radii. w: which end, 0 or 1.
    [[vk::location(1)]] float4 Normal : TEXCOORD1; // xyz. w: turns round the axis for the stripes, -1 on the joints.
};

struct Output
{
    float4 Clip : SV_Position;
    [[vk::location(0)]] float3 World : TEXCOORD0;
    [[vk::location(1)]] float3 Normal : TEXCOORD1;
    [[vk::location(2)]] float2 Wind : TEXCOORD2; // x: turns round the axis. y: metres along it.
    [[vk::location(3)]] nointerpolation float4 Base : TEXCOORD3; // a: how much of the stripes shows, 0 on the joints.
    [[vk::location(4)]] nointerpolation float3 Stripe : TEXCOORD4;
};

float3 Turn(float3 v, float s, float c)
{
    return float3(v.x * c - v.y * s, v.x * s + v.y * c, v.z);
}

Output main(Input input)
{
    float s, c;
    sincos(Shape.z, s, c);
    bool joint = input.Normal.w < -0.5;
    float3 local = Turn(input.Place.xyz * Shape.x, s, c);
    local.z += input.Place.w * Shape.y;

    Output o;
    float4 world = mul(World, float4(local, 1.0));
    o.Clip = mul(ViewProj, float4(world.xyz, 1.0));
    o.World = world.xyz;
    o.Normal = mul(World, float4(Turn(input.Normal.xyz, s, c), 0.0)).xyz;
    o.Wind = float2(input.Normal.w, local.z);
    o.Base = joint ? float4(0.40, 0.42, 0.46, 0.0) : float4(Base.rgb, Shape.w);
    o.Stripe = joint ? o.Base.rgb : Stripe.rgb;
    return o;
}
