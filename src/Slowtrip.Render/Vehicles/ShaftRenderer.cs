using System.Numerics;
using System.Runtime.InteropServices;
using SDL;
using Slowtrip.Render.Lighting;
using Slowtrip.Render.Terrain;
using static SDL.SDL3;

namespace Slowtrip.Render.Vehicles;

/// <summary>What the shader needs to draw one shaft. Layout must match the Shaft buffer of <c>shaft.vert.hlsl</c>.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct ShaftInstance
{
    /// <summary>Shaft to world: along Z, from its start at the origin.</summary>
    public Matrix4x4 World;

    /// <summary>x: radius, y: length, z: angle turned, w: how much of the stripes shows.</summary>
    public Vector4 Shape;

    public Vector4 BaseColor;
    public Vector4 StripeColor;
}

/// <summary>Draws turning shafts: one static mesh, one small uniform block each, stretched and turned on the GPU.</summary>
public sealed unsafe class ShaftRenderer : IDisposable
{
    private readonly GpuContext _gpu;
    private readonly SDL_GPUGraphicsPipeline* _pipeline;
    private readonly SDL_GPUBuffer* _vertexBuffer;
    private readonly uint _vertexCount;
    private ShaftVertex[]? _pending; // The mesh until it is uploaded.

    public ShaftRenderer(GpuContext gpu)
    {
        _gpu = gpu;
        _pending = ShaftMesh.Build();
        _vertexCount = (uint)_pending.Length;
        var info = new SDL_GPUBufferCreateInfo { usage = SDL_GPUBufferUsageFlags.SDL_GPU_BUFFERUSAGE_VERTEX, size = _vertexCount * ShaftVertex.Size };
        _vertexBuffer = SDL_CreateGPUBuffer(gpu.Device, &info);
        _pipeline = CreatePipeline(gpu);
    }

    public int TrianglesPerShaft => (int)_vertexCount / 3;

    public void Upload(SDL_GPUCopyPass* copyPass)
    {
        if (_pending == null)
        {
            return;
        }

        var size = _vertexCount * ShaftVertex.Size;
        var info = new SDL_GPUTransferBufferCreateInfo { usage = SDL_GPUTransferBufferUsage.SDL_GPU_TRANSFERBUFFERUSAGE_UPLOAD, size = size };
        var transfer = SDL_CreateGPUTransferBuffer(_gpu.Device, &info);
        var mapped = (void*)SDL_MapGPUTransferBuffer(_gpu.Device, transfer, false);
        fixed (ShaftVertex* src = _pending)
        {
            Buffer.MemoryCopy(src, mapped, size, size);
        }

        SDL_UnmapGPUTransferBuffer(_gpu.Device, transfer);
        var source = new SDL_GPUTransferBufferLocation { transfer_buffer = transfer };
        var region = new SDL_GPUBufferRegion { buffer = _vertexBuffer, size = size };
        SDL_UploadToGPUBuffer(copyPass, &source, &region, false);
        SDL_ReleaseGPUTransferBuffer(_gpu.Device, transfer); // Freed once the copy is done.
        _pending = null;
    }

    /// <summary>Binds what every shaft shares. Then <see cref="Draw"/> each.</summary>
    public void Begin(SDL_GPUCommandBuffer* cmd, SDL_GPURenderPass* pass, in Matrix4x4 viewProjection, in TerrainLighting lighting, in SceneLights lights)
    {
        var vp = viewProjection;
        var light = lighting;
        var spots = lights;
        SDL_PushGPUVertexUniformData(cmd, 0, (IntPtr)(&vp), (uint)sizeof(Matrix4x4));
        SDL_PushGPUFragmentUniformData(cmd, 0, (IntPtr)(&light), (uint)sizeof(TerrainLighting));
        SDL_PushGPUFragmentUniformData(cmd, 1, (IntPtr)(&spots), (uint)sizeof(SceneLights));
        SDL_BindGPUGraphicsPipeline(pass, _pipeline);
        var binding = new SDL_GPUBufferBinding { buffer = _vertexBuffer };
        SDL_BindGPUVertexBuffers(pass, 0, &binding, 1);
    }

    public void Draw(SDL_GPUCommandBuffer* cmd, SDL_GPURenderPass* pass, ReadOnlySpan<ShaftInstance> shafts)
    {
        fixed (ShaftInstance* first = shafts)
        {
            for (var i = 0; i < shafts.Length; i++)
            {
                SDL_PushGPUVertexUniformData(cmd, 1, (IntPtr)(first + i), (uint)sizeof(ShaftInstance));
                SDL_DrawGPUPrimitives(pass, _vertexCount, 1, 0, 0);
            }
        }
    }

    public void Dispose()
    {
        SDL_ReleaseGPUBuffer(_gpu.Device, _vertexBuffer);
        SDL_ReleaseGPUGraphicsPipeline(_gpu.Device, _pipeline);
    }

    private static SDL_GPUGraphicsPipeline* CreatePipeline(GpuContext gpu)
    {
        var vs = gpu.LoadShader("shaft.vert", SDL_GPUShaderStage.SDL_GPU_SHADERSTAGE_VERTEX, uniformBuffers: 2, samplers: 0);
        var fs = gpu.LoadShader("shaft.frag", SDL_GPUShaderStage.SDL_GPU_SHADERSTAGE_FRAGMENT, uniformBuffers: 2, samplers: 0);
        var bufferDesc = new SDL_GPUVertexBufferDescription
        {
            slot = 0,
            pitch = ShaftVertex.Size,
            input_rate = SDL_GPUVertexInputRate.SDL_GPU_VERTEXINPUTRATE_VERTEX,
        };
        var attributes = stackalloc SDL_GPUVertexAttribute[2];
        for (var i = 0u; i < 2; i++)
        {
            attributes[i] = new SDL_GPUVertexAttribute
            {
                location = i,
                format = SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_FLOAT4,
                offset = i * (uint)sizeof(Vector4),
            };
        }

        var colorTarget = new SDL_GPUColorTargetDescription { format = gpu.SwapchainFormat };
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
                num_vertex_attributes = 2,
            },
            rasterizer_state = new SDL_GPURasterizerState
            {
                fill_mode = SDL_GPUFillMode.SDL_GPU_FILLMODE_FILL,
                cull_mode = SDL_GPUCullMode.SDL_GPU_CULLMODE_BACK,
                front_face = SDL_GPUFrontFace.SDL_GPU_FRONTFACE_COUNTER_CLOCKWISE,
            },
            depth_stencil_state = new SDL_GPUDepthStencilState
            {
                compare_op = SDL_GPUCompareOp.SDL_GPU_COMPAREOP_GREATER_OR_EQUAL, // Reversed-Z.
                enable_depth_test = true,
                enable_depth_write = true,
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
            : throw new InvalidOperationException($"Shaft pipeline creation failed: {SDL_GetError()}");
    }
}
