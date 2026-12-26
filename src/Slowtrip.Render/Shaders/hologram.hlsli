// Shared by the hologram's shaders. Layout must match HologramFrame (HologramRenderer.cs).
struct HologramFrame
{
    float4x4 ViewProj; // Uploaded from System.Numerics (row-vector); see Camera.cs.
    float4 EyeTime; // xyz: eye. w: seconds.
    float4 Source; // xyz: where the power comes from. w: how much of its flow shows.
    float4 Screen; // xy: viewport, px. z: half width of the lines, px. w: height up to which the hologram is formed, m.
    float4 Pass; // x: HologramPass (HologramRenderer.cs).
};

static const float DepthPass = 1.0; // From here on, the clean theme.
static const float HiddenPass = 2.0;

// Depth in the clean theme: a part that is pointed at comes before all the others, whatever hides it. Reversed-Z, the others stay well below 0.5.
float CleanDepth(float4 clip, float4 state)
{
    return state.x > 0.5 ? 0.5 * (clip.z + clip.w) : clip.z;
}

// The hologram appears from the ground up, under a bright edge. Returns its glow, below 0 where nothing shows yet.
float FormingEdge(float height, float formed)
{
    float below = formed - height;
    return below < 0.0 ? -1.0 : exp(-below * 14.0);
}

// Pulses leaving the engine and reaching the wheels.
float Flow(float3 world, HologramFrame frame, float carries)
{
    float wave = 0.5 + 0.5 * cos(6.2831853 * (distance(world, frame.Source.xyz) * 0.6 - frame.EyeTime.w * 0.9));
    return carries * frame.Source.w * pow(wave, 6.0);
}
