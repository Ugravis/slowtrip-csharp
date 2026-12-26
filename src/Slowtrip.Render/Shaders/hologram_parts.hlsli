// Vertex stage only. SDL_GPU binding model (SPIR-V): vertex uniform buffers in set 1.
[[vk::binding(0, 1)]]
cbuffer Frame : register(b0, space1)
{
    HologramFrame frame;
};

// Layout must match HologramPart (HologramRenderer.cs).
struct Part
{
    float4x4 World;
    float4 Color; // rgb. a: how much it shows.
    float4 State; // x: pointed at. y: carries the engine's power. z: opacity of its faces. w: 1 for the floor, -1 for a part that hides what is behind it in the clean theme, -2 for one that does not.
};

[[vk::binding(1, 1)]]
cbuffer Parts : register(b1, space1)
{
    Part parts[96]; // HologramRenderer.MaxParts.
};
