using System.Diagnostics;
using System.Numerics;
using Hexa.NET.ImGui;
using SDL;
using Slowtrip.Render.Debug;
using Slowtrip.Render.Gui;
using Slowtrip.Render.Lighting;
using Slowtrip.Render.Props;
using Slowtrip.Render.Terrain;
using Slowtrip.Render.Text;
using Slowtrip.Render.Vehicles;
using static SDL.SDL3;

namespace Slowtrip.Render;

/// <summary>CPU-side timings of one rendered frame, in milliseconds.</summary>
public readonly record struct RenderTimings(double RecordMs, double SwapchainWaitMs, double SubmitMs);

/// <summary>Builds and submits one frame: uploads, then a single render pass (scene, then UI).</summary>
public sealed unsafe class FrameRenderer
{
    private static readonly Vector3 FogColor = new(0.62f, 0.72f, 0.82f);
    private static readonly Vector3 BackgroundColor = new(0.06f, 0.07f, 0.09f); // Behind the UI when no scene is drawn.
    public const float DefaultFogDensity = 0.0025f;

    /// <summary>Towards the sun: behind a viewer facing +Z (the spawn's front), so the spawn is front-lit.</summary>
    private static readonly Vector3 SunDirection = Vector3.Normalize(new Vector3(-0.4f, 0.8f, -0.3f));

    private readonly GpuContext _gpu;
    private TerrainRenderer? _terrain;
    private readonly ImGuiRenderer _gui;
    private DebugLineRenderer[] _debugLines = [];
    private LabelRenderer? _labels;
    private PropRenderer? _props;
    private VehicleDevRenderer? _vehicles;
    private PropRenderer? _course;
    private LabelRenderer? _groundText;
    private SceneLights _lights;

    /// <summary>Draws the UI only until a scene is bound (<see cref="Bind"/>, <see cref="BindOverlays"/>).</summary>
    public FrameRenderer(GpuContext gpu, ImGuiRenderer gui)
    {
        _gpu = gpu;
        _gui = gui;
    }

    /// <summary>Debug lines and world labels drawn over the scene.</summary>
    public void BindOverlays(DebugLineRenderer[] debugLines, LabelRenderer labels)
    {
        _debugLines = debugLines;
        _labels = labels;
    }

    /// <summary>
    /// Draws another scene from the next frame on, e.g. after a map switch. <paramref name="course"/>:
    /// static course geometry and markings; <paramref name="groundText"/>: text painted on the ground.
    /// </summary>
    public void Bind(TerrainRenderer terrain, PropRenderer props, VehicleDevRenderer? vehicles, PropRenderer? course = null, LabelRenderer? groundText = null)
    {
        _terrain = terrain;
        _props = props;
        _vehicles = vehicles;
        _course = course;
        _groundText = groundText;
    }

    /// <summary>Dynamic lights of the next frame; refill every frame (e.g. <see cref="VehicleDevRenderer.Build"/>).</summary>
    public ref SceneLights Lights => ref _lights;

    /// <summary>Exponential fog density per meter. 0 disables fog.</summary>
    public float FogDensity { get; set; } = DefaultFogDensity;

    /// <summary>False: only the UI is drawn, on a plain background (menus without a world).</summary>
    public bool DrawScene { get; set; }

    private bool SceneShown => DrawScene && _terrain != null;

    public RenderTimings Render(in Camera camera, ImDrawDataPtr drawData)
    {
        var start = Stopwatch.GetTimestamp();
        var cmd = SDL_AcquireGPUCommandBuffer(_gpu.Device);
        if (cmd == null)
        {
            return default;
        }

        var copy = SDL_BeginGPUCopyPass(cmd);
        if (SceneShown)
        {
            _terrain!.Upload(copy);
            _props!.Upload(copy);
            _course?.Upload(copy);
            _groundText?.Upload(copy);
            _vehicles?.Upload(copy);
            foreach (var lines in _debugLines)
            {
                lines.Upload(copy);
            }

            _labels?.Upload(copy);
        }

        _gui.Upload(copy, drawData);
        SDL_EndGPUCopyPass(copy);

        // Blocks while the swapchain is saturated: with VSync on, this is where frame pacing waits.
        var waitStart = Stopwatch.GetTimestamp();
        SDL_GPUTexture* swapchain;
        uint width, height;
        var acquired = SDL_WaitAndAcquireGPUSwapchainTexture(cmd, _gpu.Window, &swapchain, &width, &height);
        var waitMs = Stopwatch.GetElapsedTime(waitStart).TotalMilliseconds;

        if (acquired && swapchain != null)
        {
            RecordPass(cmd, swapchain, width, height, camera, drawData);
        }

        var submitStart = Stopwatch.GetTimestamp();
        SDL_SubmitGPUCommandBuffer(cmd);
        var end = Stopwatch.GetTimestamp();

        var totalMs = Stopwatch.GetElapsedTime(start, end).TotalMilliseconds;
        var submitMs = Stopwatch.GetElapsedTime(submitStart, end).TotalMilliseconds;
        return new RenderTimings(totalMs - waitMs - submitMs, waitMs, submitMs);
    }

    private void RecordPass(SDL_GPUCommandBuffer* cmd, SDL_GPUTexture* swapchain, uint width, uint height, in Camera camera, ImDrawDataPtr drawData)
    {
        var scene = SceneShown;
        var clear = scene ? FogColor : BackgroundColor;
        var color = new SDL_GPUColorTargetInfo
        {
            texture = swapchain,
            clear_color = new SDL_FColor { r = clear.X, g = clear.Y, b = clear.Z, a = 1f },
            load_op = SDL_GPULoadOp.SDL_GPU_LOADOP_CLEAR,
            store_op = SDL_GPUStoreOp.SDL_GPU_STOREOP_STORE,
        };
        var depth = new SDL_GPUDepthStencilTargetInfo
        {
            texture = _gpu.GetDepthTarget(width, height),
            clear_depth = 0f, // Reversed-Z: 0 is infinitely far.
            load_op = SDL_GPULoadOp.SDL_GPU_LOADOP_CLEAR,
            store_op = SDL_GPUStoreOp.SDL_GPU_STOREOP_DONT_CARE,
            stencil_load_op = SDL_GPULoadOp.SDL_GPU_LOADOP_DONT_CARE,
            stencil_store_op = SDL_GPUStoreOp.SDL_GPU_STOREOP_DONT_CARE,
        };

        var pass = SDL_BeginGPURenderPass(cmd, &color, 1, &depth);
        if (scene)
        {
            RecordScene(cmd, pass, width, height, camera);
        }

        _gui.Draw(cmd, pass, drawData);
        SDL_EndGPURenderPass(pass);
    }

    private void RecordScene(SDL_GPUCommandBuffer* cmd, SDL_GPURenderPass* pass, uint width, uint height, in Camera camera)
    {
        var lighting = new TerrainLighting
        {
            SunDirection = new Vector4(SunDirection, 0f),
            CameraPositionAndFogDensity = new Vector4(camera.Position, FogDensity),
            FogColor = new Vector4(FogColor, 1f),
        };
        var viewProjection = camera.ViewProjection(width / (float)height);
        _terrain!.Draw(cmd, pass, viewProjection, lighting, _lights);
        _props!.Draw(cmd, pass, viewProjection, lighting, _lights);
        _course?.Draw(cmd, pass, viewProjection, lighting, _lights);
        _vehicles?.DrawOpaque(cmd, pass, viewProjection, lighting, _lights);
        _groundText?.Draw(cmd, pass, viewProjection); // On the ground, under the translucent parts: after every opaque draw.
        DrawLines(cmd, pass, viewProjection, overlay: false);
        _vehicles?.DrawTranslucent(cmd, pass, viewProjection, lighting, _lights); // After every opaque draw.
        DrawLines(cmd, pass, viewProjection, overlay: true); // Over the whole scene.
        _labels?.Draw(cmd, pass, viewProjection); // After the UI upload: the font atlas is up to date.
    }

    private void DrawLines(SDL_GPUCommandBuffer* cmd, SDL_GPURenderPass* pass, in Matrix4x4 viewProjection, bool overlay)
    {
        foreach (var lines in _debugLines)
        {
            if (lines.Overlay == overlay)
            {
                lines.Draw(cmd, pass, viewProjection);
            }
        }
    }
}
