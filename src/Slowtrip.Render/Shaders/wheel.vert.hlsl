// One wheel, from a unit mesh (WheelMesh.cs): the tire is squashed here, against the ground distances
// measured round it (TireShape.cs). SDL_GPU binding model (SPIR-V): vertex uniform buffers in set 1.
[[vk::binding(0, 1)]]
cbuffer Frame : register(b0, space1)
{
    float4x4 ViewProj; // Uploaded from System.Numerics (row-vector); see Camera.cs.
};

// Layout must match WheelInstance (WheelRenderer.cs).
[[vk::binding(1, 1)]]
cbuffer Wheel : register(b1, space1)
{
    float4x4 Knuckle; // Hub to world, axle along X, without the spin.
    float4 Size; // x: radius, y: half width, z: rim flange radius, w: least radius the tire is squashed to.
    float4 Motion; // x: spin angle, y: lug depth.
    float4 TireColor; // rgb.
    float4 RimColor; // rgb.
    float4 Ground[16]; // TireShape: 3 lines of 21 distances from the hub.
};

static const int SAMPLES = 21;
static const float STEP = 0.20943951; // TireShape.Step.
static const float SHOULDER = 0.9; // TireShape.Shoulder.
static const float PI = 3.14159265;
static const float BULGE = 0.85; // Sidewall bulge per metre of squash above it...
static const float MAX_BULGE = 0.38; // ...at most this share of the half width.
static const float REST_BULGE = 0.05; // Sidewall roundness when nothing presses.

struct Input
{
    [[vk::location(0)]] float4 Place : TEXCOORD0; // x: across, in half widths. y: angle. z: height, see w. w: 0 rim, 1 tire.
    [[vk::location(1)]] float4 Normal : TEXCOORD1; // Rough outward direction, wheel frame. The faces are lit flat, from their true slope.
    [[vk::location(2)]] float4 Color : TEXCOORD2; // Multiplies the rim's or the tire's color.
};

struct Output
{
    float4 Clip : SV_Position;
    [[vk::location(0)]] float3 World : TEXCOORD0;
    [[vk::location(1)]] float3 Normal : TEXCOORD1;
    [[vk::location(2)]] nointerpolation float4 Albedo : TEXCOORD2;
    [[vk::location(3)]] nointerpolation float Flags : TEXCOORD3; // prop.frag: -1, faceted.
};

float Sample(int l, int k)
{
    int i = l * SAMPLES + k;
    return Ground[i >> 2][i & 3];
}

// Outer radius of the tire at an angle from straight down, on a line across the tread (0 to 2).
float Reach(float fromDown, float across)
{
    float u = fromDown / STEP + (SAMPLES - 1) * 0.5;
    if (u <= 0.0 || u >= SAMPLES - 1)
    {
        return Size.x;
    }

    int k = (int)u;
    int l = min((int)across, 1);
    float2 near = float2(Sample(l, k), Sample(l, k + 1));
    float2 far = float2(Sample(l + 1, k), Sample(l + 1, k + 1));
    float2 d = lerp(near, far, across - l);
    return clamp(lerp(d.x, d.y, u - k), Size.w, Size.x);
}

Output main(Input input)
{
    float angle = input.Place.y + Motion.x; // About the axle: 0 up, a quarter turn forward (-Z).
    float x = input.Place.x * Size.y;
    float radius = input.Place.z * Size.z;
    float3 albedo = RimColor.rgb;
    if (input.Place.w > 0.5)
    {
        // Straight down is half a turn: 0 there, positive towards the front.
        float turn = angle / (2.0 * PI);
        float fromDown = PI - (turn - floor(turn)) * 2.0 * PI;
        float across = clamp(input.Place.x / SHOULDER + 1.0, 0.0, 2.0);
        float outer = Reach(fromDown, across);
        float tread = outer - Motion.y;
        float height = input.Place.z; // 0 at the rim, 1 on the tread, 2 on top of a lug.
        radius = height > 1.5 ? outer : lerp(Size.z, tread, height);
        if (height < 1.0)
        {
            // What the squash takes from the sidewall's height goes into its width, spread round a little.
            float squash = Size.x - (outer * 2.0 + Reach(fromDown - STEP, across) + Reach(fromDown + STEP, across)) * 0.25;
            float bulge = min(BULGE * squash, MAX_BULGE * Size.y) + REST_BULGE * Size.y;
            x += sign(x) * bulge * 4.0 * height * (1.0 - height);
        }

        albedo = TireColor.rgb;
    }

    float s, c;
    sincos(angle, s, c);
    float spinSin, spinCos;
    sincos(Motion.x, spinSin, spinCos);
    float3 n = input.Normal.xyz;
    float3 normal = float3(n.x, n.y * spinCos + n.z * spinSin, n.z * spinCos - n.y * spinSin);

    Output o;
    float4 world = mul(Knuckle, float4(x, c * radius, -s * radius, 1.0));
    o.Clip = mul(ViewProj, float4(world.xyz, 1.0));
    o.World = world.xyz;
    o.Normal = mul(Knuckle, float4(normal, 0.0)).xyz;
    o.Albedo = float4(albedo * input.Color.rgb, 1.0);
    o.Flags = -1.0;
    return o;
}
