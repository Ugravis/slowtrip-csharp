using System.Numerics;
using System.Runtime.InteropServices;
using SDL;
using static SDL.SDL3;

namespace Slowtrip.Render.Holograms;

/// <summary>State of a hologram for one frame. Layout must match <c>hologram.hlsli</c>.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct HologramFrame
{
    public Matrix4x4 ViewProjection;

    /// <summary>xyz: eye, w: seconds.</summary>
    public Vector4 EyeTime;

    /// <summary>xyz: where the power comes from, w: how much of its flow shows.</summary>
    public Vector4 Source;

    /// <summary>xy: viewport in pixels, set by the renderer. z: half width of the lines in pixels. w: height up to which it is formed.</summary>
    public Vector4 Screen;

    /// <summary>x: <see cref="HologramPass"/>, set by the renderer.</summary>
    internal Vector4 Pass;
}

/// <summary>State of one part. Layout must match <c>hologram_parts.hlsli</c>.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct HologramPart
{
    public Matrix4x4 World;

    /// <summary>rgb, and how much it shows.</summary>
    public Vector4 Color;

    /// <summary>x: pointed at, y: carries the engine's power, z: opacity of its faces, w: 1 for the floor, <see cref="Hides"/> or <see cref="Clear"/> for a part.</summary>
    public Vector4 State;

    /// <summary>In <see cref="HologramTheme.Clean"/>, lines behind the part are faint...</summary>
    public const float Hides = -1f;

    /// <summary>...or not: it holds other parts.</summary>
    public const float Clear = -2f;
}

/// <summary>How holograms look.</summary>
public enum HologramTheme
{
    /// <summary>Glowing faces and lines, all adding up, scan lines.</summary>
    Hologram,

    /// <summary>Plain lines only, faint where a part hides them.</summary>
    Clean,
}

/// <summary>What is being drawn of a hologram. Values as in <c>hologram.hlsli</c>.</summary>
internal enum HologramPass
{
    /// <summary>All of it, without depth.</summary>
    Glow = 0,

    /// <summary>Clean: the depth of the faces only...</summary>
    Depth = 1,

    /// <summary>...every line, faint...</summary>
    Hidden = 2,

    /// <summary>...then the lines in sight, the beams and the smoke.</summary>
    Visible = 3,
}

/// <summary>
/// One hologram. The geometry stays on the GPU until <see cref="SetMesh"/>; moving, hiding or lighting a part only
/// changes its <see cref="HologramPart"/>. Created by <see cref="HologramRenderer"/>.
/// </summary>
public sealed unsafe class Hologram
{
    private readonly HologramPart[] _parts = new HologramPart[HologramRenderer.MaxParts];
    private HologramFrame _frame;
    private SDL_GPUBuffer* _faces;
    private SDL_GPUBuffer* _lines;
    private uint _faceCapacity; // Bytes.
    private uint _lineCapacity;
    private uint _faceCount;
    private uint _lineCount;
    private HologramMesh? _pending; // Until it is uploaded.

    internal Hologram()
    {
    }

    /// <summary>False: not drawn.</summary>
    public bool Visible { get; set; }

    /// <summary>Part of the window it may cover, shares from the top left: left, top, right, bottom.</summary>
    public Vector4 Clip { get; set; } = new(0f, 0f, 1f, 1f);

    /// <summary>State of the parts, by index; refill as needed.</summary>
    public Span<HologramPart> Parts => _parts;

    public ref HologramFrame Frame => ref _frame;

    /// <summary>Shows other geometry from the next frame on; <paramref name="mesh"/> must not change until then.</summary>
    public void SetMesh(HologramMesh mesh) => _pending = mesh;

    internal void Upload(SDL_GPUDevice* device, SDL_GPUCopyPass* copyPass)
    {
        if (_pending is not { } mesh)
        {
            return;
        }

        _pending = null;
        _faceCount = (uint)mesh.Faces.Length;
        _lineCount = (uint)mesh.Lines.Length;
        fixed (HologramVertex* faces = mesh.Faces)
        fixed (HologramLine* lines = mesh.Lines)
        {
            Send(device, copyPass, ref _faces, ref _faceCapacity, faces, _faceCount * HologramVertex.Size);
            Send(device, copyPass, ref _lines, ref _lineCapacity, lines, _lineCount * HologramLine.Size);
        }
    }

    /// <param name="fill">Null: no faces.</param>
    /// <param name="line">Null: no lines.</param>
    internal void Draw(SDL_GPUCommandBuffer* cmd, SDL_GPURenderPass* pass, uint width, uint height, HologramPass step, SDL_GPUGraphicsPipeline* fill, SDL_GPUGraphicsPipeline* line)
    {
        var left = (int)(Math.Clamp(Clip.X, 0f, 1f) * width);
        var top = (int)(Math.Clamp(Clip.Y, 0f, 1f) * height);
        var scissor = new SDL_Rect { x = left, y = top, w = (int)(Math.Clamp(Clip.Z, 0f, 1f) * width) - left, h = (int)(Math.Clamp(Clip.W, 0f, 1f) * height) - top };
        if (_faceCount + _lineCount == 0 || scissor.w <= 0 || scissor.h <= 0)
        {
            return;
        }

        SDL_SetGPUScissor(pass, &scissor);
        var frame = _frame;
        frame.Screen.X = width;
        frame.Screen.Y = height;
        frame.Pass.X = (float)step;
        SDL_PushGPUVertexUniformData(cmd, 0, (IntPtr)(&frame), (uint)sizeof(HologramFrame));
        SDL_PushGPUFragmentUniformData(cmd, 0, (IntPtr)(&frame), (uint)sizeof(HologramFrame));
        fixed (HologramPart* parts = _parts)
        {
            SDL_PushGPUVertexUniformData(cmd, 1, (IntPtr)parts, (uint)(_parts.Length * sizeof(HologramPart)));
        }

        var binding = new SDL_GPUBufferBinding { buffer = _faces };
        if (_faceCount > 0 && fill != null)
        {
            SDL_BindGPUGraphicsPipeline(pass, fill);
            SDL_BindGPUVertexBuffers(pass, 0, &binding, 1);
            SDL_DrawGPUPrimitives(pass, _faceCount, 1, 0, 0);
        }

        if (_lineCount == 0 || line == null)
        {
            return;
        }

        SDL_BindGPUGraphicsPipeline(pass, line);
        binding.buffer = _lines;
        SDL_BindGPUVertexBuffers(pass, 0, &binding, 1);
        SDL_DrawGPUPrimitives(pass, 6, _lineCount, 0, 0);
    }

    internal void Release(SDL_GPUDevice* device)
    {
        SDL_ReleaseGPUBuffer(device, _faces);
        SDL_ReleaseGPUBuffer(device, _lines);
    }

    private static void Send(SDL_GPUDevice* device, SDL_GPUCopyPass* copyPass, ref SDL_GPUBuffer* buffer, ref uint capacity, void* data, uint size)
    {
        if (size == 0)
        {
            return; // Only lines, or only faces.
        }

        if (size > capacity)
        {
            SDL_ReleaseGPUBuffer(device, buffer); // Freed once no frame uses it.
            var info = new SDL_GPUBufferCreateInfo { usage = SDL_GPUBufferUsageFlags.SDL_GPU_BUFFERUSAGE_VERTEX, size = size };
            buffer = SDL_CreateGPUBuffer(device, &info);
            capacity = size;
        }

        var transferInfo = new SDL_GPUTransferBufferCreateInfo { usage = SDL_GPUTransferBufferUsage.SDL_GPU_TRANSFERBUFFERUSAGE_UPLOAD, size = size };
        var transfer = SDL_CreateGPUTransferBuffer(device, &transferInfo);
        Buffer.MemoryCopy(data, (void*)SDL_MapGPUTransferBuffer(device, transfer, false), size, size);
        SDL_UnmapGPUTransferBuffer(device, transfer);
        var source = new SDL_GPUTransferBufferLocation { transfer_buffer = transfer };
        var region = new SDL_GPUBufferRegion { buffer = buffer, size = size };
        SDL_UploadToGPUBuffer(copyPass, &source, &region, true);
        SDL_ReleaseGPUTransferBuffer(device, transfer); // Freed once the copy is done.
    }
}

/// <summary>
/// Draws holograms: light added over the background, so in any order and without depth. Each has its own geometry,
/// view and part of the window. Two draws per hologram at most, four in <see cref="HologramTheme.Clean"/>, which has depth.
/// </summary>
public sealed unsafe class HologramRenderer : IDisposable
{
    /// <summary>Per hologram, as in <c>hologram_parts.hlsli</c>.</summary>
    public const int MaxParts = 96;

    /// <summary>Behind them: dark navy, as a blueprint.</summary>
    public static readonly Vector3 Background = new(0.020f, 0.043f, 0.086f);

    private readonly GpuContext _gpu;
    private readonly SDL_GPUGraphicsPipeline* _fillPipeline;
    private readonly SDL_GPUGraphicsPipeline* _linePipeline;
    private readonly SDL_GPUGraphicsPipeline* _depthPipeline;
    private readonly SDL_GPUGraphicsPipeline* _visibleFillPipeline;
    private readonly SDL_GPUGraphicsPipeline* _visibleLinePipeline;
    private readonly Hologram[] _holograms;

    public HologramRenderer(GpuContext gpu, int count = 1)
    {
        _gpu = gpu;
        _fillPipeline = CreatePipeline(gpu, lines: false, HologramPass.Glow);
        _linePipeline = CreatePipeline(gpu, lines: true, HologramPass.Glow);
        _depthPipeline = CreatePipeline(gpu, lines: false, HologramPass.Depth);
        _visibleFillPipeline = CreatePipeline(gpu, lines: false, HologramPass.Visible);
        _visibleLinePipeline = CreatePipeline(gpu, lines: true, HologramPass.Visible);
        _holograms = new Hologram[count];
        for (var i = 0; i < count; i++)
        {
            _holograms[i] = new Hologram();
        }
    }

    /// <summary>False: none is drawn, whatever their own setting.</summary>
    public bool Visible { get; set; }

    /// <summary>Of them all.</summary>
    public HologramTheme Theme { get; set; }

    public Hologram this[int index] => _holograms[index];

    public void Upload(SDL_GPUCopyPass* copyPass)
    {
        foreach (var hologram in _holograms)
        {
            hologram.Upload(_gpu.Device, copyPass);
        }
    }

    public void Draw(SDL_GPUCommandBuffer* cmd, SDL_GPURenderPass* pass, uint width, uint height)
    {
        if (Theme == HologramTheme.Clean)
        {
            // Pass after pass, for all: one may hide another.
            DrawAll(cmd, pass, width, height, HologramPass.Depth, _depthPipeline, null);
            DrawAll(cmd, pass, width, height, HologramPass.Hidden, null, _linePipeline);
            DrawAll(cmd, pass, width, height, HologramPass.Visible, _visibleFillPipeline, _visibleLinePipeline);
        }
        else
        {
            DrawAll(cmd, pass, width, height, HologramPass.Glow, _fillPipeline, _linePipeline);
        }

        var whole = new SDL_Rect { w = (int)width, h = (int)height };
        SDL_SetGPUScissor(pass, &whole);
    }

    private void DrawAll(SDL_GPUCommandBuffer* cmd, SDL_GPURenderPass* pass, uint width, uint height, HologramPass step, SDL_GPUGraphicsPipeline* fill, SDL_GPUGraphicsPipeline* line)
    {
        foreach (var hologram in _holograms)
        {
            if (hologram.Visible)
            {
                hologram.Draw(cmd, pass, width, height, step, fill, line);
            }
        }
    }

    public void Dispose()
    {
        foreach (var hologram in _holograms)
        {
            hologram.Release(_gpu.Device);
        }

        SDL_ReleaseGPUGraphicsPipeline(_gpu.Device, _fillPipeline);
        SDL_ReleaseGPUGraphicsPipeline(_gpu.Device, _linePipeline);
        SDL_ReleaseGPUGraphicsPipeline(_gpu.Device, _depthPipeline);
        SDL_ReleaseGPUGraphicsPipeline(_gpu.Device, _visibleFillPipeline);
        SDL_ReleaseGPUGraphicsPipeline(_gpu.Device, _visibleLinePipeline);
    }

    private static SDL_GPUGraphicsPipeline* CreatePipeline(GpuContext gpu, bool lines, HologramPass step)
    {
        var name = lines ? "hologram_line" : "hologram_fill";
        var vs = gpu.LoadShader($"{name}.vert", SDL_GPUShaderStage.SDL_GPU_SHADERSTAGE_VERTEX, uniformBuffers: 2, samplers: 0);
        var fs = gpu.LoadShader($"{name}.frag", SDL_GPUShaderStage.SDL_GPU_SHADERSTAGE_FRAGMENT, uniformBuffers: 1, samplers: 0);
        var bufferDesc = new SDL_GPUVertexBufferDescription
        {
            slot = 0,
            pitch = lines ? HologramLine.Size : HologramVertex.Size,
            input_rate = lines ? SDL_GPUVertexInputRate.SDL_GPU_VERTEXINPUTRATE_INSTANCE : SDL_GPUVertexInputRate.SDL_GPU_VERTEXINPUTRATE_VERTEX,
        };
        var attributes = stackalloc SDL_GPUVertexAttribute[3];
        attributes[0] = new SDL_GPUVertexAttribute { location = 0, format = SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_FLOAT3 };
        attributes[1] = new SDL_GPUVertexAttribute
        {
            location = 1,
            format = lines ? SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_UBYTE4 : SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_BYTE4_NORM,
            offset = 12,
        };
        attributes[2] = new SDL_GPUVertexAttribute
        {
            location = 2,
            format = lines ? SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_FLOAT3 : SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_UINT,
            offset = 16,
        };

        var colorTarget = new SDL_GPUColorTargetDescription
        {
            format = gpu.SwapchainFormat,
            blend_state = new SDL_GPUColorTargetBlendState
            {
                enable_blend = true,
                src_color_blendfactor = SDL_GPUBlendFactor.SDL_GPU_BLENDFACTOR_ONE,
                dst_color_blendfactor = SDL_GPUBlendFactor.SDL_GPU_BLENDFACTOR_ONE_MINUS_SRC_ALPHA, // Light has no alpha: it adds up.
                color_blend_op = SDL_GPUBlendOp.SDL_GPU_BLENDOP_ADD,
                src_alpha_blendfactor = SDL_GPUBlendFactor.SDL_GPU_BLENDFACTOR_ONE,
                dst_alpha_blendfactor = SDL_GPUBlendFactor.SDL_GPU_BLENDFACTOR_ONE_MINUS_SRC_ALPHA,
                alpha_blend_op = SDL_GPUBlendOp.SDL_GPU_BLENDOP_ADD,
            },
        };
        var info = new SDL_GPUGraphicsPipelineCreateInfo
        {
            vertex_shader = vs,
            fragment_shader = fs,
            primitive_type = SDL_GPUPrimitiveType.SDL_GPU_PRIMITIVETYPE_TRIANGLELIST,
            vertex_input_state = new SDL_GPUVertexInputState
            {
                vertex_buffer_descriptions = &bufferDesc,
                num_vertex_buffers = 1,
                vertex_attributes = attributes,
                num_vertex_attributes = 3,
            },
            rasterizer_state = new SDL_GPURasterizerState
            {
                fill_mode = SDL_GPUFillMode.SDL_GPU_FILLMODE_FILL,
                cull_mode = SDL_GPUCullMode.SDL_GPU_CULLMODE_NONE, // The far side shows through.
            },
            depth_stencil_state = new SDL_GPUDepthStencilState
            {
                compare_op = SDL_GPUCompareOp.SDL_GPU_COMPAREOP_GREATER_OR_EQUAL, // Reversed-Z.
                enable_depth_test = step != HologramPass.Glow,
                enable_depth_write = step == HologramPass.Depth,
            },
            target_info = new SDL_GPUGraphicsPipelineTargetInfo
            {
                color_target_descriptions = &colorTarget,
                num_color_targets = 1,
                depth_stencil_format = gpu.DepthFormat,
                has_depth_stencil_target = true,
            },
        };

        var pipeline = SDL_CreateGPUGraphicsPipeline(gpu.Device, &info);
        SDL_ReleaseGPUShader(gpu.Device, vs);
        SDL_ReleaseGPUShader(gpu.Device, fs);
        return pipeline != null
            ? pipeline
            : throw new InvalidOperationException($"Hologram pipeline creation failed: {SDL_GetError()}");
    }
}
