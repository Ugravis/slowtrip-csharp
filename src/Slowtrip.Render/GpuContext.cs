using System.Reflection;
using SDL;
using static SDL.SDL3;

namespace Slowtrip.Render;

/// <summary>Owns the SDL_GPU device, the window's swapchain and the shared depth buffer.</summary>
public sealed unsafe class GpuContext : IDisposable
{
    private SDL_GPUTexture* _depth;
    private uint _depthWidth;
    private uint _depthHeight;

    public GpuContext(SDL_Window* window, bool debug)
    {
        Window = window;
        Device = SDL_CreateGPUDevice(
            SDL_GPUShaderFormat.SDL_GPU_SHADERFORMAT_SPIRV | SDL_GPUShaderFormat.SDL_GPU_SHADERFORMAT_MSL,
            debug,
            (byte*)null);
        if (Device == null)
        {
            throw new InvalidOperationException($"SDL_CreateGPUDevice failed: {SDL_GetError()}");
        }

        if (!SDL_ClaimWindowForGPUDevice(Device, window))
        {
            throw new InvalidOperationException($"SDL_ClaimWindowForGPUDevice failed: {SDL_GetError()}");
        }

        DriverName = SDL_GetGPUDeviceDriver(Device) ?? "unknown";
        ShaderFormat = (SDL_GetGPUShaderFormats(Device) & SDL_GPUShaderFormat.SDL_GPU_SHADERFORMAT_MSL) != 0
            ? SDL_GPUShaderFormat.SDL_GPU_SHADERFORMAT_MSL
            : SDL_GPUShaderFormat.SDL_GPU_SHADERFORMAT_SPIRV;
        SwapchainFormat = SDL_GetGPUSwapchainTextureFormat(Device, window);
        DepthFormat = SDL_GPUTextureSupportsFormat(
            Device,
            SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_D32_FLOAT,
            SDL_GPUTextureType.SDL_GPU_TEXTURETYPE_2D,
            SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_DEPTH_STENCIL_TARGET)
            ? SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_D32_FLOAT
            : SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_D24_UNORM;
    }

    public SDL_GPUDevice* Device { get; }

    public SDL_Window* Window { get; }

    public string DriverName { get; }

    public SDL_GPUShaderFormat ShaderFormat { get; }

    public SDL_GPUTextureFormat SwapchainFormat { get; }

    public SDL_GPUTextureFormat DepthFormat { get; }

    public bool VSync { get; private set; } = true;

    /// <summary>Switches between VSYNC and the lowest-latency uncapped mode the window supports.</summary>
    public void SetVSync(bool enabled)
    {
        var mode = SDL_GPUPresentMode.SDL_GPU_PRESENTMODE_VSYNC;
        if (!enabled)
        {
            mode = SDL_WindowSupportsGPUPresentMode(Device, Window, SDL_GPUPresentMode.SDL_GPU_PRESENTMODE_IMMEDIATE)
                ? SDL_GPUPresentMode.SDL_GPU_PRESENTMODE_IMMEDIATE
                : SDL_GPUPresentMode.SDL_GPU_PRESENTMODE_MAILBOX;
            if (!SDL_WindowSupportsGPUPresentMode(Device, Window, mode))
            {
                return;
            }
        }

        if (SDL_SetGPUSwapchainParameters(Device, Window, SDL_GPUSwapchainComposition.SDL_GPU_SWAPCHAINCOMPOSITION_SDR, mode))
        {
            VSync = enabled;
        }
    }

    /// <summary>Returns a depth texture matching the swapchain size, recreating it on resize.</summary>
    public SDL_GPUTexture* GetDepthTarget(uint width, uint height)
    {
        if (_depth != null && _depthWidth == width && _depthHeight == height)
        {
            return _depth;
        }

        if (_depth != null)
        {
            SDL_ReleaseGPUTexture(Device, _depth);
        }

        var info = new SDL_GPUTextureCreateInfo
        {
            type = SDL_GPUTextureType.SDL_GPU_TEXTURETYPE_2D,
            format = DepthFormat,
            usage = SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_DEPTH_STENCIL_TARGET,
            width = width,
            height = height,
            layer_count_or_depth = 1,
            num_levels = 1,
            sample_count = SDL_GPUSampleCount.SDL_GPU_SAMPLECOUNT_1,
        };
        _depth = SDL_CreateGPUTexture(Device, &info);
        _depthWidth = width;
        _depthHeight = height;
        return _depth;
    }

    /// <summary>Loads a precompiled shader (see scripts/compile-shaders.sh) for the device's format.</summary>
    public SDL_GPUShader* LoadShader(string name, SDL_GPUShaderStage stage, uint uniformBuffers, uint samplers)
    {
        var msl = ShaderFormat == SDL_GPUShaderFormat.SDL_GPU_SHADERFORMAT_MSL;
        var resource = $"Shaders/{name}.{(msl ? "msl" : "spv")}";
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException($"Missing embedded shader '{resource}'.");

        // MSL is source text: SDL hands it to the Metal compiler, which needs a terminator.
        var code = new byte[stream.Length + (msl ? 1 : 0)];
        stream.ReadExactly(code, 0, (int)stream.Length);

        // spirv-cross renames the MSL entry point to main0.
        var entry = msl ? "main0\0"u8 : "main\0"u8;
        fixed (byte* codePtr = code)
        fixed (byte* entryPtr = entry)
        {
            var info = new SDL_GPUShaderCreateInfo
            {
                code = codePtr,
                code_size = (nuint)code.Length,
                entrypoint = entryPtr,
                format = ShaderFormat,
                stage = stage,
                num_uniform_buffers = uniformBuffers,
                num_samplers = samplers,
            };
            var shader = SDL_CreateGPUShader(Device, &info);
            return shader != null
                ? shader
                : throw new InvalidOperationException($"SDL_CreateGPUShader({name}) failed: {SDL_GetError()}");
        }
    }

    public void Dispose()
    {
        if (_depth != null)
        {
            SDL_ReleaseGPUTexture(Device, _depth);
            _depth = null;
        }

        SDL_ReleaseWindowFromGPUDevice(Device, Window);
        SDL_DestroyGPUDevice(Device);
    }
}
