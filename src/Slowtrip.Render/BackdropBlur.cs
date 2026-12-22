using System.Numerics;
using SDL;
using static SDL.SDL3;

namespace Slowtrip.Render;

/// <summary>
/// Blurred copy of the scene, for translucent UI panels. The swapchain cannot be sampled: the scene
/// is drawn into <see cref="Scene"/> instead, shrunk to a quarter, then blurred there by a Gaussian
/// (across, then down). Textures are created on first use.
/// </summary>
public sealed unsafe class BackdropBlur : IDisposable
{
    private readonly GpuContext _gpu;
    private readonly SDL_GPUGraphicsPipeline* _pipeline;
    private readonly SDL_GPUSampler* _sampler;
    private SDL_GPUTexture* _half;
    private SDL_GPUTexture* _across;

    public BackdropBlur(GpuContext gpu)
    {
        _gpu = gpu;
        _pipeline = CreatePipeline(gpu);
        var info = new SDL_GPUSamplerCreateInfo
        {
            min_filter = SDL_GPUFilter.SDL_GPU_FILTER_LINEAR,
            mag_filter = SDL_GPUFilter.SDL_GPU_FILTER_LINEAR,
            address_mode_u = SDL_GPUSamplerAddressMode.SDL_GPU_SAMPLERADDRESSMODE_CLAMP_TO_EDGE,
            address_mode_v = SDL_GPUSamplerAddressMode.SDL_GPU_SAMPLERADDRESSMODE_CLAMP_TO_EDGE,
            address_mode_w = SDL_GPUSamplerAddressMode.SDL_GPU_SAMPLERADDRESSMODE_CLAMP_TO_EDGE,
        };
        _sampler = SDL_CreateGPUSampler(gpu.Device, &info);
    }

    /// <summary>Full-size target the scene is drawn into.</summary>
    public SDL_GPUTexture* Scene { get; private set; }

    /// <summary>The blurred scene, a quarter of its size.</summary>
    public SDL_GPUTexture* Result { get; private set; }

    /// <summary>0 (sharp, at a quarter of the resolution) to 1 (sigma of 12 scene pixels).</summary>
    public float Strength { get; set; } = 1f;

    public uint Width { get; private set; }

    public uint Height { get; private set; }

    private uint QuarterWidth => Math.Max(Width / 4, 1u);

    private uint QuarterHeight => Math.Max(Height / 4, 1u);

    /// <summary>Creates the textures, or again when the size changed.</summary>
    public void Resize(uint width, uint height)
    {
        width = Math.Max(width, 1u);
        height = Math.Max(height, 1u);
        if (width == Width && height == Height)
        {
            return;
        }

        Release();
        Width = width;
        Height = height;
        Scene = CreateTarget(width, height);
        _half = CreateTarget(Math.Max(width / 2, 1u), Math.Max(height / 2, 1u));
        _across = CreateTarget(QuarterWidth, QuarterHeight);
        Result = CreateTarget(QuarterWidth, QuarterHeight);
    }

    /// <summary>Records the blur of <see cref="Scene"/> into <see cref="Result"/>. Call outside any pass.</summary>
    public void Record(SDL_GPUCommandBuffer* cmd)
    {
        // By halves: each linear sample averages 2 x 2 texels, so no detail is skipped.
        var halfWidth = Math.Max(Width / 2, 1u);
        var halfHeight = Math.Max(Height / 2, 1u);
        Blit(cmd, Scene, Width, Height, _half, halfWidth, halfHeight);
        Blit(cmd, _half, halfWidth, halfHeight, Result, QuarterWidth, QuarterHeight);
        var spread = Math.Clamp(Strength, 0f, 1f); // Wider, the samples would leave gaps.
        Blur(cmd, Result, _across, new Vector2(spread / QuarterWidth, 0f));
        Blur(cmd, _across, Result, new Vector2(0f, spread / QuarterHeight));
    }

    /// <summary>Copies the sharp <see cref="Scene"/> over the whole of <paramref name="target"/>. Call outside any pass.</summary>
    public void CopyScene(SDL_GPUCommandBuffer* cmd, SDL_GPUTexture* target, uint width, uint height) =>
        Blit(cmd, Scene, Width, Height, target, width, height);

    public void Dispose()
    {
        Release();
        SDL_ReleaseGPUSampler(_gpu.Device, _sampler);
        SDL_ReleaseGPUGraphicsPipeline(_gpu.Device, _pipeline);
    }

    private void Blur(SDL_GPUCommandBuffer* cmd, SDL_GPUTexture* source, SDL_GPUTexture* target, Vector2 step)
    {
        var color = new SDL_GPUColorTargetInfo
        {
            texture = target,
            load_op = SDL_GPULoadOp.SDL_GPU_LOADOP_DONT_CARE,
            store_op = SDL_GPUStoreOp.SDL_GPU_STOREOP_STORE,
        };
        var pass = SDL_BeginGPURenderPass(cmd, &color, 1, null);
        SDL_BindGPUGraphicsPipeline(pass, _pipeline);
        var binding = new SDL_GPUTextureSamplerBinding { texture = source, sampler = _sampler };
        SDL_BindGPUFragmentSamplers(pass, 0, &binding, 1);
        var direction = new Vector4(step, 0f, 0f);
        SDL_PushGPUFragmentUniformData(cmd, 0, (IntPtr)(&direction), (uint)sizeof(Vector4));
        SDL_DrawGPUPrimitives(pass, 3, 1, 0, 0);
        SDL_EndGPURenderPass(pass);
    }

    private static SDL_GPUGraphicsPipeline* CreatePipeline(GpuContext gpu)
    {
        var vs = gpu.LoadShader("fullscreen.vert", SDL_GPUShaderStage.SDL_GPU_SHADERSTAGE_VERTEX, uniformBuffers: 0, samplers: 0);
        var fs = gpu.LoadShader("blur.frag", SDL_GPUShaderStage.SDL_GPU_SHADERSTAGE_FRAGMENT, uniformBuffers: 1, samplers: 1);
        var target = new SDL_GPUColorTargetDescription { format = gpu.SwapchainFormat };
        var info = new SDL_GPUGraphicsPipelineCreateInfo
        {
            vertex_shader = vs,
            fragment_shader = fs,
            primitive_type = SDL_GPUPrimitiveType.SDL_GPU_PRIMITIVETYPE_TRIANGLELIST,
            target_info = new SDL_GPUGraphicsPipelineTargetInfo { color_target_descriptions = &target, num_color_targets = 1 },
        };
        var pipeline = SDL_CreateGPUGraphicsPipeline(gpu.Device, &info);
        SDL_ReleaseGPUShader(gpu.Device, vs);
        SDL_ReleaseGPUShader(gpu.Device, fs);
        return pipeline != null
            ? pipeline
            : throw new InvalidOperationException($"Blur pipeline creation failed: {SDL_GetError()}");
    }

    private static void Blit(SDL_GPUCommandBuffer* cmd, SDL_GPUTexture* source, uint sourceWidth, uint sourceHeight, SDL_GPUTexture* target, uint width, uint height)
    {
        var info = new SDL_GPUBlitInfo
        {
            source = new SDL_GPUBlitRegion { texture = source, w = sourceWidth, h = sourceHeight },
            destination = new SDL_GPUBlitRegion { texture = target, w = width, h = height },
            load_op = SDL_GPULoadOp.SDL_GPU_LOADOP_DONT_CARE,
            filter = SDL_GPUFilter.SDL_GPU_FILTER_LINEAR,
        };
        SDL_BlitGPUTexture(cmd, &info);
    }

    private SDL_GPUTexture* CreateTarget(uint width, uint height)
    {
        var info = new SDL_GPUTextureCreateInfo
        {
            type = SDL_GPUTextureType.SDL_GPU_TEXTURETYPE_2D,
            format = _gpu.SwapchainFormat, // Same pipelines as when drawing to the window.
            usage = SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_COLOR_TARGET | SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_SAMPLER,
            width = width,
            height = height,
            layer_count_or_depth = 1,
            num_levels = 1,
            sample_count = SDL_GPUSampleCount.SDL_GPU_SAMPLECOUNT_1,
        };
        var texture = SDL_CreateGPUTexture(_gpu.Device, &info);
        return texture != null
            ? texture
            : throw new InvalidOperationException($"Backdrop texture creation failed: {SDL_GetError()}");
    }

    private void Release()
    {
        if (Scene == null)
        {
            return;
        }

        // Deferred by SDL until the GPU is done with them.
        SDL_ReleaseGPUTexture(_gpu.Device, Scene);
        SDL_ReleaseGPUTexture(_gpu.Device, _half);
        SDL_ReleaseGPUTexture(_gpu.Device, _across);
        SDL_ReleaseGPUTexture(_gpu.Device, Result);
        Scene = _half = _across = Result = null;
    }
}
