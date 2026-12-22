using System.Numerics;
using System.Runtime.InteropServices;
using SDL;
using static SDL.SDL3;

namespace Slowtrip.Render.Debug;

[StructLayout(LayoutKind.Sequential)]
public struct DebugVertex
{
    public Vector3 Position;
    public uint Color; // RGBA8, R in the lowest byte.

    public static readonly unsafe uint Size = (uint)sizeof(DebugVertex);
}

/// <summary>
/// Immediate-mode world-space line batch for debug views. Fill it with <see cref="AddLine"/>
/// between <see cref="Clear"/> calls; it is only re-uploaded when its content changed.
/// Fixed capacity, no allocation after construction. Depth-tested, never writes depth, unless built as an
/// <see cref="Overlay"/>: then drawn over everything.
/// </summary>
public sealed unsafe class DebugLineRenderer : IDisposable
{
    private readonly GpuContext _gpu;
    private readonly SDL_GPUGraphicsPipeline* _pipeline;
    private readonly SDL_GPUBuffer* _vertexBuffer;
    private readonly SDL_GPUTransferBuffer* _transfer;
    private readonly DebugVertex[] _vertices;
    private int _count;
    private int _uploadedCount;
    private bool _dirty;

    public DebugLineRenderer(GpuContext gpu, int maxLines = 32_768, bool overlay = false)
    {
        _gpu = gpu;
        Overlay = overlay;
        _vertices = new DebugVertex[maxLines * 2];
        var bytes = (uint)_vertices.Length * DebugVertex.Size;

        var bufferInfo = new SDL_GPUBufferCreateInfo { usage = SDL_GPUBufferUsageFlags.SDL_GPU_BUFFERUSAGE_VERTEX, size = bytes };
        _vertexBuffer = SDL_CreateGPUBuffer(gpu.Device, &bufferInfo);
        var transferInfo = new SDL_GPUTransferBufferCreateInfo { usage = SDL_GPUTransferBufferUsage.SDL_GPU_TRANSFERBUFFERUSAGE_UPLOAD, size = bytes };
        _transfer = SDL_CreateGPUTransferBuffer(gpu.Device, &transferInfo);
        _pipeline = CreatePipeline(gpu, overlay);
    }

    public int LineCount => _count / 2;

    /// <summary>No depth test: lines show through every surface. Draw after all other geometry.</summary>
    public bool Overlay { get; }

    public static uint Rgba(byte r, byte g, byte b, byte a = 255) => r | ((uint)g << 8) | ((uint)b << 16) | ((uint)a << 24);

    /// <summary>Vertices (two per line) added so far.</summary>
    public int VertexCount => _count;

    public void Clear() => Truncate(0);

    /// <summary>Keeps the first <paramref name="vertexCount"/> vertices; lines added next follow them.</summary>
    public void Truncate(int vertexCount)
    {
        _count = Math.Clamp(vertexCount, 0, _count) & ~1;
        _dirty = true;
    }

    /// <summary>Adds a segment. Silently dropped once capacity is reached.</summary>
    public void AddLine(Vector3 a, Vector3 b, uint color)
    {
        if (_count + 2 > _vertices.Length)
        {
            return;
        }

        _vertices[_count++] = new DebugVertex { Position = a, Color = color };
        _vertices[_count++] = new DebugVertex { Position = b, Color = color };
    }

    public void Upload(SDL_GPUCopyPass* copyPass)
    {
        if (!_dirty)
        {
            return;
        }

        _dirty = false;
        _uploadedCount = _count;
        if (_count == 0)
        {
            return;
        }

        var size = (uint)_count * DebugVertex.Size;
        var mapped = (void*)SDL_MapGPUTransferBuffer(_gpu.Device, _transfer, true);
        fixed (DebugVertex* src = _vertices)
        {
            Buffer.MemoryCopy(src, mapped, size, size);
        }

        SDL_UnmapGPUTransferBuffer(_gpu.Device, _transfer);
        var source = new SDL_GPUTransferBufferLocation { transfer_buffer = _transfer };
        var region = new SDL_GPUBufferRegion { buffer = _vertexBuffer, size = size };
        SDL_UploadToGPUBuffer(copyPass, &source, &region, true);
    }

    public void Draw(SDL_GPUCommandBuffer* cmd, SDL_GPURenderPass* pass, in Matrix4x4 viewProjection)
    {
        if (_uploadedCount == 0)
        {
            return;
        }

        var vp = viewProjection;
        SDL_PushGPUVertexUniformData(cmd, 0, (IntPtr)(&vp), (uint)sizeof(Matrix4x4));
        SDL_BindGPUGraphicsPipeline(pass, _pipeline);
        var binding = new SDL_GPUBufferBinding { buffer = _vertexBuffer };
        SDL_BindGPUVertexBuffers(pass, 0, &binding, 1);
        SDL_DrawGPUPrimitives(pass, (uint)_uploadedCount, 1, 0, 0);
    }

    public void Dispose()
    {
        SDL_ReleaseGPUBuffer(_gpu.Device, _vertexBuffer);
        SDL_ReleaseGPUTransferBuffer(_gpu.Device, _transfer);
        SDL_ReleaseGPUGraphicsPipeline(_gpu.Device, _pipeline);
    }

    private static SDL_GPUGraphicsPipeline* CreatePipeline(GpuContext gpu, bool overlay)
    {
        var vs = gpu.LoadShader("debug.vert", SDL_GPUShaderStage.SDL_GPU_SHADERSTAGE_VERTEX, uniformBuffers: 1, samplers: 0);
        var fs = gpu.LoadShader("debug.frag", SDL_GPUShaderStage.SDL_GPU_SHADERSTAGE_FRAGMENT, uniformBuffers: 0, samplers: 0);

        var bufferDesc = new SDL_GPUVertexBufferDescription
        {
            slot = 0,
            pitch = DebugVertex.Size,
            input_rate = SDL_GPUVertexInputRate.SDL_GPU_VERTEXINPUTRATE_VERTEX,
        };
        var attributes = stackalloc SDL_GPUVertexAttribute[2];
        attributes[0] = new SDL_GPUVertexAttribute
        {
            location = 0,
            format = SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_FLOAT3,
            offset = (uint)Marshal.OffsetOf<DebugVertex>(nameof(DebugVertex.Position)),
        };
        attributes[1] = new SDL_GPUVertexAttribute
        {
            location = 1,
            format = SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_UBYTE4_NORM,
            offset = (uint)Marshal.OffsetOf<DebugVertex>(nameof(DebugVertex.Color)),
        };
        var colorTarget = new SDL_GPUColorTargetDescription { format = gpu.SwapchainFormat };

        var info = new SDL_GPUGraphicsPipelineCreateInfo
        {
            vertex_shader = vs,
            fragment_shader = fs,
            primitive_type = SDL_GPUPrimitiveType.SDL_GPU_PRIMITIVETYPE_LINELIST,
            vertex_input_state = new SDL_GPUVertexInputState
            {
                vertex_buffer_descriptions = &bufferDesc,
                num_vertex_buffers = 1,
                vertex_attributes = attributes,
                num_vertex_attributes = 2,
            },
            rasterizer_state = new SDL_GPURasterizerState
            {
                fill_mode = SDL_GPUFillMode.SDL_GPU_FILLMODE_FILL,
                cull_mode = SDL_GPUCullMode.SDL_GPU_CULLMODE_NONE,
            },
            depth_stencil_state = new SDL_GPUDepthStencilState
            {
                compare_op = SDL_GPUCompareOp.SDL_GPU_COMPAREOP_GREATER_OR_EQUAL, // Reversed-Z.
                enable_depth_test = !overlay,
                enable_depth_write = false,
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
            : throw new InvalidOperationException($"Debug line pipeline creation failed: {SDL_GetError()}");
    }
}
