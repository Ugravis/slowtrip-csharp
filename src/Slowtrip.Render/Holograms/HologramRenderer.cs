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
}

/// <summary>State of one part. Layout must match <c>hologram_parts.hlsli</c>.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct HologramPart
{
    public Matrix4x4 World;

    /// <summary>rgb, and how much it shows.</summary>
    public Vector4 Color;

    /// <summary>x: pointed at, y: carries the engine's power, z: opacity of its faces, w: 1 for the floor.</summary>
    public Vector4 State;
}

/// <summary>
/// Draws one hologram: light added over the background, so in any order and without depth. The geometry stays on the
/// GPU until <see cref="SetMesh"/>; moving, hiding or lighting a part only changes its <see cref="HologramPart"/>. Two draws.
/// </summary>
public sealed unsafe class HologramRenderer : IDisposable
{
    /// <summary>As in <c>hologram_parts.hlsli</c>.</summary>
    public const int MaxParts = 96;

    /// <summary>Behind it: dark navy, as a blueprint.</summary>
    public static readonly Vector3 Background = new(0.020f, 0.043f, 0.086f);

    private readonly GpuContext _gpu;
    private readonly SDL_GPUGraphicsPipeline* _fillPipeline;
    private readonly SDL_GPUGraphicsPipeline* _linePipeline;
    private readonly HologramPart[] _parts = new HologramPart[MaxParts];
    private SDL_GPUBuffer* _faces;
    private SDL_GPUBuffer* _lines;
    private uint _faceCapacity; // Bytes.
    private uint _lineCapacity;
    private uint _faceCount;
    private uint _lineCount;
    private HologramMesh? _pending; // Until it is uploaded.

    public HologramRenderer(GpuContext gpu)
    {
        _gpu = gpu;
        _fillPipeline = CreatePipeline(gpu, lines: false);
        _linePipeline = CreatePipeline(gpu, lines: true);
    }

    /// <summary>False: nothing is drawn.</summary>
    public bool Visible { get; set; }

    /// <summary>State of the parts, by index; refill as needed.</summary>
    public Span<HologramPart> Parts => _parts;

    public ref HologramFrame Frame => ref _frame;

    private HologramFrame _frame;

    /// <summary>Shows other geometry from the next frame on; <paramref name="mesh"/> must not change until then.</summary>
    public void SetMesh(HologramMesh mesh) => _pending = mesh;

    public void Upload(SDL_GPUCopyPass* copyPass)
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
            Send(copyPass, ref _faces, ref _faceCapacity, faces, _faceCount * HologramVertex.Size);
            Send(copyPass, ref _lines, ref _lineCapacity, lines, _lineCount * HologramLine.Size);
        }
    }

    public void Draw(SDL_GPUCommandBuffer* cmd, SDL_GPURenderPass* pass, uint width, uint height)
    {
        if (_faceCount == 0 || _lineCount == 0)
        {
            return;
        }

        var frame = _frame;
        frame.Screen.X = width;
        frame.Screen.Y = height;
        SDL_PushGPUVertexUniformData(cmd, 0, (IntPtr)(&frame), (uint)sizeof(HologramFrame));
        SDL_PushGPUFragmentUniformData(cmd, 0, (IntPtr)(&frame), (uint)sizeof(HologramFrame));
        fixed (HologramPart* parts = _parts)
        {
            SDL_PushGPUVertexUniformData(cmd, 1, (IntPtr)parts, (uint)(MaxParts * sizeof(HologramPart)));
        }

        SDL_BindGPUGraphicsPipeline(pass, _fillPipeline);
        var binding = new SDL_GPUBufferBinding { buffer = _faces };
        SDL_BindGPUVertexBuffers(pass, 0, &binding, 1);
        SDL_DrawGPUPrimitives(pass, _faceCount, 1, 0, 0);

        SDL_BindGPUGraphicsPipeline(pass, _linePipeline);
        binding.buffer = _lines;
        SDL_BindGPUVertexBuffers(pass, 0, &binding, 1);
        SDL_DrawGPUPrimitives(pass, 6, _lineCount, 0, 0);
    }

    public void Dispose()
    {
        SDL_ReleaseGPUBuffer(_gpu.Device, _faces);
        SDL_ReleaseGPUBuffer(_gpu.Device, _lines);
        SDL_ReleaseGPUGraphicsPipeline(_gpu.Device, _fillPipeline);
        SDL_ReleaseGPUGraphicsPipeline(_gpu.Device, _linePipeline);
    }

    private void Send(SDL_GPUCopyPass* copyPass, ref SDL_GPUBuffer* buffer, ref uint capacity, void* data, uint size)
    {
        if (size > capacity)
        {
            SDL_ReleaseGPUBuffer(_gpu.Device, buffer); // Freed once no frame uses it.
            var info = new SDL_GPUBufferCreateInfo { usage = SDL_GPUBufferUsageFlags.SDL_GPU_BUFFERUSAGE_VERTEX, size = size };
            buffer = SDL_CreateGPUBuffer(_gpu.Device, &info);
            capacity = size;
        }

        var transferInfo = new SDL_GPUTransferBufferCreateInfo { usage = SDL_GPUTransferBufferUsage.SDL_GPU_TRANSFERBUFFERUSAGE_UPLOAD, size = size };
        var transfer = SDL_CreateGPUTransferBuffer(_gpu.Device, &transferInfo);
        Buffer.MemoryCopy(data, (void*)SDL_MapGPUTransferBuffer(_gpu.Device, transfer, false), size, size);
        SDL_UnmapGPUTransferBuffer(_gpu.Device, transfer);
        var source = new SDL_GPUTransferBufferLocation { transfer_buffer = transfer };
        var region = new SDL_GPUBufferRegion { buffer = buffer, size = size };
        SDL_UploadToGPUBuffer(copyPass, &source, &region, true);
        SDL_ReleaseGPUTransferBuffer(_gpu.Device, transfer); // Freed once the copy is done.
    }

    private static SDL_GPUGraphicsPipeline* CreatePipeline(GpuContext gpu, bool lines)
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
                dst_color_blendfactor = SDL_GPUBlendFactor.SDL_GPU_BLENDFACTOR_ONE,
                color_blend_op = SDL_GPUBlendOp.SDL_GPU_BLENDOP_ADD,
                src_alpha_blendfactor = SDL_GPUBlendFactor.SDL_GPU_BLENDFACTOR_ONE,
                dst_alpha_blendfactor = SDL_GPUBlendFactor.SDL_GPU_BLENDFACTOR_ONE,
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
