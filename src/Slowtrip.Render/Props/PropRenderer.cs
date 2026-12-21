using System.Numerics;
using System.Runtime.InteropServices;
using SDL;
using Slowtrip.Render.Lighting;
using Slowtrip.Render.Terrain;
using static SDL.SDL3;

namespace Slowtrip.Render.Props;

/// <summary>
/// Draws world-space, flat-shaded props as one vertex buffer and one draw call. The mesh is rebuilt
/// between <see cref="BeginMesh"/> and <see cref="EndMesh"/> when props move (every frame for moving
/// ones), and uploaded on the next frame. Translucent: alpha-blended, both faces, no depth write;
/// draw it after opaque geometry. Fixed capacity, no allocation after construction.
/// </summary>
public sealed unsafe class PropRenderer : IDisposable
{
    private readonly GpuContext _gpu;
    private readonly SDL_GPUGraphicsPipeline* _pipeline;
    private readonly SDL_GPUBuffer* _vertexBuffer;
    private readonly SDL_GPUTransferBuffer* _transfer;
    private readonly PropVertex[] _vertices;
    private int _count;
    private int _uploadedCount;
    private bool _dirty;

    public PropRenderer(GpuContext gpu, int maxVertices, bool translucent = false)
    {
        _gpu = gpu;
        _vertices = new PropVertex[maxVertices];
        var bytes = (uint)maxVertices * PropVertex.Size;
        var bufferInfo = new SDL_GPUBufferCreateInfo { usage = SDL_GPUBufferUsageFlags.SDL_GPU_BUFFERUSAGE_VERTEX, size = bytes };
        _vertexBuffer = SDL_CreateGPUBuffer(gpu.Device, &bufferInfo);
        var transferInfo = new SDL_GPUTransferBufferCreateInfo { usage = SDL_GPUTransferBufferUsage.SDL_GPU_TRANSFERBUFFERUSAGE_UPLOAD, size = bytes };
        _transfer = SDL_CreateGPUTransferBuffer(gpu.Device, &transferInfo);
        _pipeline = CreatePipeline(gpu, translucent);
    }

    public int Capacity => _vertices.Length;

    public int Triangles => _uploadedCount / 3;

    /// <summary>Vertices of the last mesh ended.</summary>
    public int Count => _count;

    /// <summary>
    /// Starts a new mesh over the whole capacity, keeping the first <paramref name="keep"/> vertices
    /// of the previous one (at most <see cref="Count"/>). Finish with <see cref="EndMesh"/>.
    /// </summary>
    public PropMeshBuilder BeginMesh(int keep = 0) => new(_vertices, Math.Clamp(keep, 0, _count));

    public void EndMesh(in PropMeshBuilder builder)
    {
        _count = builder.Count;
        _dirty = true;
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

        var size = (uint)_count * PropVertex.Size;
        var mapped = (void*)SDL_MapGPUTransferBuffer(_gpu.Device, _transfer, true);
        fixed (PropVertex* src = _vertices)
        {
            Buffer.MemoryCopy(src, mapped, size, size);
        }

        SDL_UnmapGPUTransferBuffer(_gpu.Device, _transfer);
        var source = new SDL_GPUTransferBufferLocation { transfer_buffer = _transfer };
        var region = new SDL_GPUBufferRegion { buffer = _vertexBuffer, size = size };
        SDL_UploadToGPUBuffer(copyPass, &source, &region, true);
    }

    public void Draw(SDL_GPUCommandBuffer* cmd, SDL_GPURenderPass* pass, in Matrix4x4 viewProjection, in TerrainLighting lighting, in SceneLights lights)
    {
        if (_uploadedCount == 0)
        {
            return;
        }

        var vp = viewProjection;
        var light = lighting;
        var spots = lights;
        SDL_PushGPUVertexUniformData(cmd, 0, (IntPtr)(&vp), (uint)sizeof(Matrix4x4));
        SDL_PushGPUFragmentUniformData(cmd, 0, (IntPtr)(&light), (uint)sizeof(TerrainLighting));
        SDL_PushGPUFragmentUniformData(cmd, 1, (IntPtr)(&spots), (uint)sizeof(SceneLights));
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

    private static SDL_GPUGraphicsPipeline* CreatePipeline(GpuContext gpu, bool translucent)
    {
        var vs = gpu.LoadShader("prop.vert", SDL_GPUShaderStage.SDL_GPU_SHADERSTAGE_VERTEX, uniformBuffers: 1, samplers: 0);
        var fs = gpu.LoadShader("prop.frag", SDL_GPUShaderStage.SDL_GPU_SHADERSTAGE_FRAGMENT, uniformBuffers: 2, samplers: 0);

        var bufferDesc = new SDL_GPUVertexBufferDescription
        {
            slot = 0,
            pitch = PropVertex.Size,
            input_rate = SDL_GPUVertexInputRate.SDL_GPU_VERTEXINPUTRATE_VERTEX,
        };
        var attributes = stackalloc SDL_GPUVertexAttribute[3];
        attributes[0] = new SDL_GPUVertexAttribute
        {
            location = 0,
            format = SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_FLOAT3,
            offset = (uint)Marshal.OffsetOf<PropVertex>(nameof(PropVertex.Position)),
        };
        attributes[1] = new SDL_GPUVertexAttribute
        {
            location = 1,
            format = SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_BYTE4_NORM,
            offset = (uint)Marshal.OffsetOf<PropVertex>(nameof(PropVertex.Normal)),
        };
        attributes[2] = new SDL_GPUVertexAttribute
        {
            location = 2,
            format = SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_UBYTE4_NORM,
            offset = (uint)Marshal.OffsetOf<PropVertex>(nameof(PropVertex.Color)),
        };
        var colorTarget = new SDL_GPUColorTargetDescription { format = gpu.SwapchainFormat };
        if (translucent)
        {
            colorTarget.blend_state = new SDL_GPUColorTargetBlendState
            {
                enable_blend = true,
                src_color_blendfactor = SDL_GPUBlendFactor.SDL_GPU_BLENDFACTOR_SRC_ALPHA,
                dst_color_blendfactor = SDL_GPUBlendFactor.SDL_GPU_BLENDFACTOR_ONE_MINUS_SRC_ALPHA,
                color_blend_op = SDL_GPUBlendOp.SDL_GPU_BLENDOP_ADD,
                src_alpha_blendfactor = SDL_GPUBlendFactor.SDL_GPU_BLENDFACTOR_ONE,
                dst_alpha_blendfactor = SDL_GPUBlendFactor.SDL_GPU_BLENDFACTOR_ONE_MINUS_SRC_ALPHA,
                alpha_blend_op = SDL_GPUBlendOp.SDL_GPU_BLENDOP_ADD,
            };
        }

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
                cull_mode = translucent ? SDL_GPUCullMode.SDL_GPU_CULLMODE_NONE : SDL_GPUCullMode.SDL_GPU_CULLMODE_BACK,
                front_face = SDL_GPUFrontFace.SDL_GPU_FRONTFACE_COUNTER_CLOCKWISE,
            },
            depth_stencil_state = new SDL_GPUDepthStencilState
            {
                compare_op = SDL_GPUCompareOp.SDL_GPU_COMPAREOP_GREATER_OR_EQUAL, // Reversed-Z.
                enable_depth_test = true,
                enable_depth_write = !translucent,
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
            : throw new InvalidOperationException($"Prop pipeline creation failed: {SDL_GetError()}");
    }
}
