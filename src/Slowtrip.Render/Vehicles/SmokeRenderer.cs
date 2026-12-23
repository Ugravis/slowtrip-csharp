using System.Numerics;
using SDL;
using Slowtrip.Render.Terrain;
using Slowtrip.Render.Text;
using Slowtrip.Vehicles.Display;
using static SDL.SDL3;

namespace Slowtrip.Render.Vehicles;

/// <summary>
/// Draws <see cref="ExhaustSmoke"/>: one soft disc per puff, facing the eye, in one draw call. Depth-tested,
/// alpha-blended, no depth write: draw it last. Shares the labels' shaders, with its own small texture. No upload nor
/// draw without smoke. Fixed capacity, no allocation after construction.
/// </summary>
internal sealed unsafe class SmokeRenderer : IDisposable
{
    private const int VerticesPerPuff = 6;
    private const int TextureSize = 32;
    private const float FadeIn = 0.12f; // Share of a puff's life.
    private const float NearStart = 0.4f; // m from the eye: puffs vanish before they fill the view...
    private const float NearEnd = 1.8f; // ...and are whole from here.
    private const float SunShare = 0.75f; // Light on the smoke from the sun...
    private const float SkyShare = 0.6f; // ...and from the sky.

    private readonly GpuContext _gpu;
    private readonly SDL_GPUGraphicsPipeline* _pipeline;
    private readonly SDL_GPUSampler* _sampler;
    private readonly SDL_GPUTexture* _texture;
    private readonly SDL_GPUBuffer* _vertexBuffer;
    private readonly SDL_GPUTransferBuffer* _transfer;
    private readonly LabelVertex[] _vertices;
    private int _count;
    private int _uploadedCount;
    private bool _texturePending = true;
    private float _light = 0.85f; // Of the last frame drawn: colours are set before the light is known.

    public SmokeRenderer(GpuContext gpu, int maxPuffs)
    {
        _gpu = gpu;
        _vertices = new LabelVertex[maxPuffs * VerticesPerPuff];
        var bytes = (uint)_vertices.Length * LabelVertex.Size;
        var bufferInfo = new SDL_GPUBufferCreateInfo { usage = SDL_GPUBufferUsageFlags.SDL_GPU_BUFFERUSAGE_VERTEX, size = bytes };
        _vertexBuffer = SDL_CreateGPUBuffer(gpu.Device, &bufferInfo);
        var transferInfo = new SDL_GPUTransferBufferCreateInfo { usage = SDL_GPUTransferBufferUsage.SDL_GPU_TRANSFERBUFFERUSAGE_UPLOAD, size = bytes };
        _transfer = SDL_CreateGPUTransferBuffer(gpu.Device, &transferInfo);
        var samplerInfo = new SDL_GPUSamplerCreateInfo
        {
            min_filter = SDL_GPUFilter.SDL_GPU_FILTER_LINEAR,
            mag_filter = SDL_GPUFilter.SDL_GPU_FILTER_LINEAR,
            address_mode_u = SDL_GPUSamplerAddressMode.SDL_GPU_SAMPLERADDRESSMODE_CLAMP_TO_EDGE,
            address_mode_v = SDL_GPUSamplerAddressMode.SDL_GPU_SAMPLERADDRESSMODE_CLAMP_TO_EDGE,
            address_mode_w = SDL_GPUSamplerAddressMode.SDL_GPU_SAMPLERADDRESSMODE_CLAMP_TO_EDGE,
        };
        _sampler = SDL_CreateGPUSampler(gpu.Device, &samplerInfo);
        var textureInfo = new SDL_GPUTextureCreateInfo
        {
            type = SDL_GPUTextureType.SDL_GPU_TEXTURETYPE_2D,
            format = SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_R8G8B8A8_UNORM,
            usage = SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_SAMPLER,
            width = TextureSize,
            height = TextureSize,
            layer_count_or_depth = 1,
            num_levels = 1,
        };
        _texture = SDL_CreateGPUTexture(gpu.Device, &textureInfo);
        _pipeline = LabelRenderer.CreatePipeline(gpu);
    }

    public int Triangles => _uploadedCount / 3;

    /// <summary>Discs of the living puffs, turned towards <paramref name="eye"/>.</summary>
    public void Build(ExhaustSmoke smoke, Vector3 eye)
    {
        _count = 0;
        if (!smoke.Any)
        {
            return;
        }

        foreach (ref readonly var puff in smoke.Puffs)
        {
            if (puff.Age >= puff.Life)
            {
                continue;
            }

            var toEye = eye - puff.Position;
            var distance = toEye.Length();
            if (distance <= NearStart)
            {
                continue;
            }

            var age = puff.Age / puff.Life;
            var alpha = puff.Opacity * MathF.Min(age / FadeIn, 1f) * (1f - age) * Math.Clamp((distance - NearStart) / (NearEnd - NearStart), 0f, 1f);
            var radius = puff.Radius + (puff.Growth * MathF.Sqrt(age)); // Swells fast, then slowly.
            var facing = toEye / distance;
            var right = Vector3.Cross(MathF.Abs(facing.Y) < 0.99f ? Vector3.UnitY : Vector3.UnitX, facing);
            right *= radius / right.Length();
            var up = Vector3.Cross(facing, right);
            var grey = (uint)MathF.Round(255f * MathF.Min(puff.Shade * _light, 1f));
            AddDisc(puff.Position, right, up, ((uint)MathF.Round(255f * alpha) << 24) | (grey << 16) | (grey << 8) | grey);
        }
    }

    public void Upload(SDL_GPUCopyPass* copyPass)
    {
        _uploadedCount = _count;
        if (_count == 0)
        {
            return;
        }

        if (_texturePending)
        {
            _texturePending = false;
            UploadTexture(copyPass);
        }

        var size = (uint)_count * LabelVertex.Size;
        var mapped = (void*)SDL_MapGPUTransferBuffer(_gpu.Device, _transfer, true);
        fixed (LabelVertex* src = _vertices)
        {
            Buffer.MemoryCopy(src, mapped, size, size);
        }

        SDL_UnmapGPUTransferBuffer(_gpu.Device, _transfer);
        var source = new SDL_GPUTransferBufferLocation { transfer_buffer = _transfer };
        var region = new SDL_GPUBufferRegion { buffer = _vertexBuffer, size = size };
        SDL_UploadToGPUBuffer(copyPass, &source, &region, true);
    }

    public void Draw(SDL_GPUCommandBuffer* cmd, SDL_GPURenderPass* pass, in Matrix4x4 viewProjection, in TerrainLighting lighting)
    {
        _light = (SunShare * lighting.FogColor.W) + (SkyShare * lighting.SunDirection.W);
        if (_uploadedCount == 0)
        {
            return;
        }

        var vp = viewProjection;
        SDL_PushGPUVertexUniformData(cmd, 0, (IntPtr)(&vp), (uint)sizeof(Matrix4x4));
        SDL_BindGPUGraphicsPipeline(pass, _pipeline);
        var binding = new SDL_GPUBufferBinding { buffer = _vertexBuffer };
        SDL_BindGPUVertexBuffers(pass, 0, &binding, 1);
        var sampler = new SDL_GPUTextureSamplerBinding { texture = _texture, sampler = _sampler };
        SDL_BindGPUFragmentSamplers(pass, 0, &sampler, 1);
        SDL_DrawGPUPrimitives(pass, (uint)_uploadedCount, 1, 0, 0);
    }

    public void Dispose()
    {
        SDL_ReleaseGPUBuffer(_gpu.Device, _vertexBuffer);
        SDL_ReleaseGPUTransferBuffer(_gpu.Device, _transfer);
        SDL_ReleaseGPUTexture(_gpu.Device, _texture);
        SDL_ReleaseGPUSampler(_gpu.Device, _sampler);
        SDL_ReleaseGPUGraphicsPipeline(_gpu.Device, _pipeline);
    }

    private void AddDisc(Vector3 center, Vector3 right, Vector3 up, uint color)
    {
        var a = new LabelVertex { Position = center - right + up, Uv = Vector2.Zero, Color = color };
        var b = new LabelVertex { Position = center + right + up, Uv = Vector2.UnitX, Color = color };
        var c = new LabelVertex { Position = center + right - up, Uv = Vector2.One, Color = color };
        var d = new LabelVertex { Position = center - right - up, Uv = Vector2.UnitY, Color = color };
        _vertices[_count++] = a;
        _vertices[_count++] = b;
        _vertices[_count++] = c;
        _vertices[_count++] = a;
        _vertices[_count++] = c;
        _vertices[_count++] = d;
    }

    /// <summary>White, fading out smoothly from the centre to nothing at the edge. Once, with the first smoke.</summary>
    private void UploadTexture(SDL_GPUCopyPass* copyPass)
    {
        const uint Bytes = TextureSize * TextureSize * 4;
        var info = new SDL_GPUTransferBufferCreateInfo { usage = SDL_GPUTransferBufferUsage.SDL_GPU_TRANSFERBUFFERUSAGE_UPLOAD, size = Bytes };
        var transfer = SDL_CreateGPUTransferBuffer(_gpu.Device, &info);
        var pixels = (uint*)SDL_MapGPUTransferBuffer(_gpu.Device, transfer, false);
        const float Middle = (TextureSize - 1) * 0.5f;
        for (var y = 0; y < TextureSize; y++)
        {
            for (var x = 0; x < TextureSize; x++)
            {
                var inside = MathF.Max(1f - (new Vector2(x - Middle, y - Middle).Length() / Middle), 0f);
                var alpha = inside * inside * (3f - (2f * inside));
                pixels[(y * TextureSize) + x] = 0x00FFFFFFu | ((uint)MathF.Round(255f * alpha) << 24);
            }
        }

        SDL_UnmapGPUTransferBuffer(_gpu.Device, transfer);
        var source = new SDL_GPUTextureTransferInfo { transfer_buffer = transfer };
        var region = new SDL_GPUTextureRegion { texture = _texture, w = TextureSize, h = TextureSize, d = 1 };
        SDL_UploadToGPUTexture(copyPass, &source, &region, false);
        SDL_ReleaseGPUTransferBuffer(_gpu.Device, transfer); // Deferred by SDL until the copy completes.
    }
}
