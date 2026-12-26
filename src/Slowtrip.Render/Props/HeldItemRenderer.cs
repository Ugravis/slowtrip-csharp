using System.Numerics;
using SDL;
using Slowtrip.Render.Lighting;
using Slowtrip.Render.Terrain;
using Slowtrip.Render.Vehicles;

namespace Slowtrip.Render.Props;

/// <summary>What someone seen through their own eyes holds.</summary>
public enum HeldItem
{
    None,
    Flashlight,
    TowBar,
}

/// <summary>
/// The item in the right hand of whoever sees through the camera, without the hand: a few dev solids that follow the view. Never goes
/// into walls: it is drawn in a slice of the depth range kept nearer than the scene. Nothing is built or drawn while there is none.
/// No allocation after construction.
/// </summary>
public sealed unsafe class HeldItemRenderer(GpuContext gpu) : IDisposable
{
    private const float NearestDepth = 0.9f; // Reversed-Z: the scene gets there less than a near plane and a ninth from the eye.
    private const int Sides = 12;

    // View space, m: X right, Y up, Z towards the viewer.
    private static readonly Vector3 TorchTail = new(0.23f, -0.20f, -0.42f);
    private static readonly Vector3 TorchLens = new(0.19f, -0.155f, -0.68f); // Turned a little inwards, to where the beam goes.
    private static readonly Vector3 BarTip = new(0.22f, -0.22f, -1.55f);
    private static readonly Vector3 BarLeft = new(0.24f, -0.42f, -0.5f);
    private static readonly Vector3 BarRight = new(0.62f, -0.34f, -0.5f);

    private static readonly Vector3 Grip = new(0f, -0.25f, -0.45f); // What items pitch about.

    private static readonly Vector3 TorchColor = new(0.16f, 0.17f, 0.19f);
    private static readonly Vector3 TorchBandColor = new(0.95f, 0.42f, 0.06f);
    private static readonly Vector3 LensColor = new(1f, 0.98f, 0.9f);
    private static readonly Vector3 UnlitLensColor = new(0.45f, 0.46f, 0.48f);

    private readonly PropRenderer _solid = new(gpu, Math.Max(4 * PropMeshBuilder.RodVertexCount(Sides), TowBarMesh.VertexCount));

    /// <summary>Every frame, with the camera drawn.</summary>
    /// <param name="lit">The flashlight shines.</param>
    /// <param name="offset">From its place in hand, view space (X right, Y up, Z towards the viewer), m.</param>
    /// <param name="pitch">Radians, positive points up.</param>
    public void Build(HeldItem item, bool lit, in Camera camera, Vector3 offset = default, float pitch = 0f)
    {
        if (item == HeldItem.None && _solid.Count == 0)
        {
            return;
        }

        var solid = _solid.BeginMesh();
        var forward = camera.Forward;
        var right = Vector3.Normalize(Vector3.Cross(forward, camera.Up)); // Roll included.
        var up = Vector3.Cross(right, forward);
        var view = new Matrix4x4(
            right.X, right.Y, right.Z, 0f,
            up.X, up.Y, up.Z, 0f,
            -forward.X, -forward.Y, -forward.Z, 0f,
            camera.Position.X, camera.Position.Y, camera.Position.Z, 1f);
        view = Matrix4x4.CreateRotationX(pitch, Grip) * Matrix4x4.CreateTranslation(offset) * view;
        if (item == HeldItem.Flashlight)
        {
            AddTorch(ref solid, view, lit);
        }
        else if (item == HeldItem.TowBar)
        {
            TowBarMesh.Add(ref solid, Vector3.Transform(BarTip, view), Vector3.Transform(BarLeft, view), Vector3.Transform(BarRight, view));
        }

        _solid.EndMesh(solid);
    }

    public void Upload(SDL_GPUCopyPass* copyPass) => _solid.Upload(copyPass);

    /// <summary>After the opaque scene, on the whole of a <paramref name="width"/> by <paramref name="height"/> target.</summary>
    public void Draw(SDL_GPUCommandBuffer* cmd, SDL_GPURenderPass* pass, uint width, uint height, in Matrix4x4 viewProjection, in TerrainLighting lighting, in SceneLights lights)
    {
        if (_solid.Count == 0)
        {
            return;
        }

        var viewport = new SDL_GPUViewport { w = width, h = height, min_depth = NearestDepth, max_depth = 1f };
        SDL3.SDL_SetGPUViewport(pass, &viewport);
        _solid.Draw(cmd, pass, viewProjection, lighting, lights);
        viewport.min_depth = 0f;
        SDL3.SDL_SetGPUViewport(pass, &viewport);
    }

    public void Dispose() => _solid.Dispose();

    private static void AddTorch(ref PropMeshBuilder solid, in Matrix4x4 view, bool lit)
    {
        var tail = Vector3.Transform(TorchTail, view);
        var lens = Vector3.Transform(TorchLens, view);
        var span = lens - tail;
        solid.AddRod(tail, tail + (span * 0.74f), 0.015f, Sides, TorchColor);
        solid.AddRod(tail + (span * 0.70f), tail + (span * 0.74f), 0.018f, Sides, TorchBandColor);
        solid.AddRod(tail + (span * 0.74f), lens, 0.024f, Sides, TorchColor);
        solid.Emissive = lit;
        solid.AddRod(lens, lens + (span * 0.01f), 0.021f, Sides, lit ? LensColor : UnlitLensColor);
        solid.Emissive = false;
    }
}
