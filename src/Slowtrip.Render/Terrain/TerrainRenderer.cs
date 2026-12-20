using System.Numerics;
using System.Runtime.InteropServices;
using SDL;
using Slowtrip.Sim.Terrain;
using static SDL.SDL3;

namespace Slowtrip.Render.Terrain;

/// <summary>Draws a <see cref="TerrainMap"/>: one vertex buffer per chunk, one shared index buffer.</summary>
public sealed unsafe class TerrainRenderer : IDisposable
{
    /// <summary>Caps mesh uploads per frame so bulk edits spread over several frames.</summary>
    private const int MaxUploadsPerFrame = 16;

    private readonly GpuContext _gpu;
    private readonly TerrainMap _map;
    private readonly SDL_GPUGraphicsPipeline* _pipeline;
    private readonly SDL_GPUBuffer* _indexBuffer;
    private readonly SDL_GPUBuffer*[] _vertexBuffers;
    private readonly int[] _uploadedVersions;
    private readonly int[] _batch = new int[MaxUploadsPerFrame];
    private readonly SDL_GPUTransferBuffer* _transfer;
    private readonly uint _chunkVertexBytes;
    private readonly uint _indexBytes;
    private readonly uint _indexCount;
    private bool _indicesUploaded;

    public TerrainRenderer(GpuContext gpu, TerrainMap map)
    {
        _gpu = gpu;
        _map = map;
        var s = map.Settings;
        if (TerrainMesher.VertexCount(s) > ushort.MaxValue)
        {
            throw new ArgumentException("Chunk too large for 16-bit indices.", nameof(map));
        }

        _indexCount = (uint)TerrainMesher.IndexCount(s);
        _indexBytes = _indexCount * sizeof(ushort);
        _chunkVertexBytes = (uint)TerrainMesher.VertexCount(s) * TerrainVertex.Size;

        _pipeline = CreatePipeline(gpu);
        _indexBuffer = CreateBuffer(SDL_GPUBufferUsageFlags.SDL_GPU_BUFFERUSAGE_INDEX, _indexBytes);
        _vertexBuffers = new SDL_GPUBuffer*[map.Chunks.Length];
        _uploadedVersions = new int[map.Chunks.Length];
        for (var i = 0; i < _vertexBuffers.Length; i++)
        {
            _vertexBuffers[i] = CreateBuffer(SDL_GPUBufferUsageFlags.SDL_GPU_BUFFERUSAGE_VERTEX, _chunkVertexBytes);
        }

        var transferInfo = new SDL_GPUTransferBufferCreateInfo
        {
            usage = SDL_GPUTransferBufferUsage.SDL_GPU_TRANSFERBUFFERUSAGE_UPLOAD,
            size = Math.Max(_indexBytes, _chunkVertexBytes * MaxUploadsPerFrame),
        };
        _transfer = SDL_CreateGPUTransferBuffer(gpu.Device, &transferInfo);
    }

    public int DrawCalls { get; private set; }

    public int Triangles { get; private set; }

    public int PendingUploads { get; private set; }

    /// <summary>Uploads meshes of chunks whose heights changed since their last upload.</summary>
    public void Upload(SDL_GPUCopyPass* copyPass)
    {
        if (!_indicesUploaded)
        {
            var indices = (ushort*)SDL_MapGPUTransferBuffer(_gpu.Device, _transfer, false);
            TerrainMesher.BuildIndices(_map.Settings, new Span<ushort>(indices, (int)_indexCount));
            SDL_UnmapGPUTransferBuffer(_gpu.Device, _transfer);
            Copy(copyPass, 0, _indexBuffer, _indexBytes);
            _indicesUploaded = true;
            return; // The transfer buffer is busy for this frame's copy; meshes start next frame.
        }

        var chunks = _map.Chunks;
        var count = 0;
        var pending = 0;
        byte* mapped = null;
        for (var i = 0; i < chunks.Length; i++)
        {
            if (chunks[i].Version == _uploadedVersions[i])
            {
                continue;
            }

            if (count == MaxUploadsPerFrame)
            {
                pending++;
                continue;
            }

            if (mapped == null)
            {
                mapped = (byte*)SDL_MapGPUTransferBuffer(_gpu.Device, _transfer, true);
            }

            var vertices = new Span<TerrainVertex>(mapped + (count * _chunkVertexBytes), TerrainMesher.VertexCount(_map.Settings));
            TerrainMesher.BuildVertices(_map, chunks[i], vertices);
            _uploadedVersions[i] = chunks[i].Version;
            _batch[count++] = i;
        }

        PendingUploads = pending;
        if (mapped == null)
        {
            return;
        }

        SDL_UnmapGPUTransferBuffer(_gpu.Device, _transfer);
        for (var n = 0; n < count; n++)
        {
            Copy(copyPass, (uint)n * _chunkVertexBytes, _vertexBuffers[_batch[n]], _chunkVertexBytes);
        }
    }

    public void Draw(SDL_GPUCommandBuffer* cmd, SDL_GPURenderPass* pass, in Matrix4x4 viewProjection, in TerrainLighting lighting)
    {
        DrawCalls = 0;
        Triangles = 0;
        if (!_indicesUploaded)
        {
            return;
        }

        var vp = viewProjection;
        var light = lighting;
        SDL_PushGPUVertexUniformData(cmd, 0, (IntPtr)(&vp), (uint)sizeof(Matrix4x4));
        SDL_PushGPUFragmentUniformData(cmd, 0, (IntPtr)(&light), (uint)sizeof(TerrainLighting));

        SDL_BindGPUGraphicsPipeline(pass, _pipeline);
        var indexBinding = new SDL_GPUBufferBinding { buffer = _indexBuffer };
        SDL_BindGPUIndexBuffer(pass, &indexBinding, SDL_GPUIndexElementSize.SDL_GPU_INDEXELEMENTSIZE_16BIT);

        for (var i = 0; i < _vertexBuffers.Length; i++)
        {
            if (_uploadedVersions[i] == 0)
            {
                continue; // Not meshed yet.
            }

            var vertexBinding = new SDL_GPUBufferBinding { buffer = _vertexBuffers[i] };
            SDL_BindGPUVertexBuffers(pass, 0, &vertexBinding, 1);
            SDL_DrawGPUIndexedPrimitives(pass, _indexCount, 1, 0, 0, 0);
            DrawCalls++;
            Triangles += (int)(_indexCount / 3);
        }
    }

    public void Dispose()
    {
        foreach (var buffer in _vertexBuffers)
        {
            SDL_ReleaseGPUBuffer(_gpu.Device, buffer);
        }

        SDL_ReleaseGPUBuffer(_gpu.Device, _indexBuffer);
        SDL_ReleaseGPUTransferBuffer(_gpu.Device, _transfer);
        SDL_ReleaseGPUGraphicsPipeline(_gpu.Device, _pipeline);
    }

    private void Copy(SDL_GPUCopyPass* copyPass, uint sourceOffset, SDL_GPUBuffer* destination, uint size)
    {
        var source = new SDL_GPUTransferBufferLocation { transfer_buffer = _transfer, offset = sourceOffset };
        var region = new SDL_GPUBufferRegion { buffer = destination, size = size };
        SDL_UploadToGPUBuffer(copyPass, &source, &region, false);
    }

    private SDL_GPUBuffer* CreateBuffer(SDL_GPUBufferUsageFlags usage, uint size)
    {
        var info = new SDL_GPUBufferCreateInfo { usage = usage, size = size };
        return SDL_CreateGPUBuffer(_gpu.Device, &info);
    }

    private static SDL_GPUGraphicsPipeline* CreatePipeline(GpuContext gpu)
    {
        var vs = gpu.LoadShader("terrain.vert", SDL_GPUShaderStage.SDL_GPU_SHADERSTAGE_VERTEX, uniformBuffers: 1, samplers: 0);
        var fs = gpu.LoadShader("terrain.frag", SDL_GPUShaderStage.SDL_GPU_SHADERSTAGE_FRAGMENT, uniformBuffers: 1, samplers: 0);

        var bufferDesc = new SDL_GPUVertexBufferDescription
        {
            slot = 0,
            pitch = TerrainVertex.Size,
            input_rate = SDL_GPUVertexInputRate.SDL_GPU_VERTEXINPUTRATE_VERTEX,
        };
        var attributes = stackalloc SDL_GPUVertexAttribute[2];
        attributes[0] = new SDL_GPUVertexAttribute
        {
            location = 0,
            format = SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_FLOAT3,
            offset = (uint)Marshal.OffsetOf<TerrainVertex>(nameof(TerrainVertex.Position)),
        };
        attributes[1] = new SDL_GPUVertexAttribute
        {
            location = 1,
            format = SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_FLOAT3,
            offset = (uint)Marshal.OffsetOf<TerrainVertex>(nameof(TerrainVertex.Normal)),
        };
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
            : throw new InvalidOperationException($"Terrain pipeline creation failed: {SDL_GetError()}");
    }
}

/// <summary>Fragment uniforms of terrain.frag.hlsl. Layout must match the HLSL cbuffer.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct TerrainLighting
{
    public Vector4 SunDirection;
    public Vector4 CameraPositionAndFogDensity;
    public Vector4 FogColorAndMaxHeight;
}
