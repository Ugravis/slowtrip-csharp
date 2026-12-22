using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using SDL;
using Slowtrip.Render.Lighting;
using Slowtrip.Render.Terrain;
using Slowtrip.Vehicles.Display;
using static SDL.SDL3;

namespace Slowtrip.Render.Vehicles;

/// <summary>Ground distances round one tire (<see cref="TireShape"/>), as the shader reads them.</summary>
[InlineArray(TireShape.Length)]
public struct TireGround
{
    private float _first;
}

/// <summary>What the shader needs to draw one wheel. Layout must match the Wheel buffer of <c>wheel.vert.hlsl</c>.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct WheelInstance
{
    /// <summary>Hub to world, axle along X, without the spin.</summary>
    public Matrix4x4 Knuckle;

    /// <summary>x: radius, y: half width, z: rim flange radius, w: least radius the tire is squashed to.</summary>
    public Vector4 Size;

    /// <summary>x: spin angle, y: lug depth.</summary>
    public Vector4 Motion;

    public Vector4 TireColor;
    public Vector4 RimColor;
    public TireGround Ground;
}

/// <summary>Draws wheels: one static mesh, one small uniform block each, squashed on the GPU.</summary>
public sealed unsafe class WheelRenderer : IDisposable
{
    private readonly GpuContext _gpu;
    private readonly SDL_GPUGraphicsPipeline* _pipeline;
    private readonly SDL_GPUBuffer* _vertexBuffer;
    private readonly uint _vertexCount;
    private WheelVertex[]? _pending; // The mesh until it is uploaded.

    public WheelRenderer(GpuContext gpu)
    {
        _gpu = gpu;
        _pending = WheelMesh.Build();
        _vertexCount = (uint)_pending.Length;
        var info = new SDL_GPUBufferCreateInfo { usage = SDL_GPUBufferUsageFlags.SDL_GPU_BUFFERUSAGE_VERTEX, size = _vertexCount * WheelVertex.Size };
        _vertexBuffer = SDL_CreateGPUBuffer(gpu.Device, &info);
        _pipeline = CreatePipeline(gpu);
    }

    public int TrianglesPerWheel => (int)_vertexCount / 3;

    public void Upload(SDL_GPUCopyPass* copyPass)
    {
        if (_pending == null)
        {
            return;
        }

        var size = _vertexCount * WheelVertex.Size;
        var info = new SDL_GPUTransferBufferCreateInfo { usage = SDL_GPUTransferBufferUsage.SDL_GPU_TRANSFERBUFFERUSAGE_UPLOAD, size = size };
        var transfer = SDL_CreateGPUTransferBuffer(_gpu.Device, &info);
        var mapped = (void*)SDL_MapGPUTransferBuffer(_gpu.Device, transfer, false);
        fixed (WheelVertex* src = _pending)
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

    /// <summary>Binds what every wheel shares. Then <see cref="Draw"/> each.</summary>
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

    public void Draw(SDL_GPUCommandBuffer* cmd, SDL_GPURenderPass* pass, ReadOnlySpan<WheelInstance> wheels)
    {
        fixed (WheelInstance* first = wheels)
        {
            for (var i = 0; i < wheels.Length; i++)
            {
                SDL_PushGPUVertexUniformData(cmd, 1, (IntPtr)(first + i), (uint)sizeof(WheelInstance));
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
        var vs = gpu.LoadShader("wheel.vert", SDL_GPUShaderStage.SDL_GPU_SHADERSTAGE_VERTEX, uniformBuffers: 2, samplers: 0);
        var fs = gpu.LoadShader("prop.frag", SDL_GPUShaderStage.SDL_GPU_SHADERSTAGE_FRAGMENT, uniformBuffers: 2, samplers: 0);
        var bufferDesc = new SDL_GPUVertexBufferDescription
        {
            slot = 0,
            pitch = WheelVertex.Size,
            input_rate = SDL_GPUVertexInputRate.SDL_GPU_VERTEXINPUTRATE_VERTEX,
        };
        var attributes = stackalloc SDL_GPUVertexAttribute[3];
        for (var i = 0u; i < 3; i++)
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
                num_vertex_attributes = 3,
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
            : throw new InvalidOperationException($"Wheel pipeline creation failed: {SDL_GetError()}");
    }
}
