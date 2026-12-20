using System.Numerics;
using System.Runtime.InteropServices;
using Hexa.NET.ImGui;
using SDL;
using static SDL.SDL3;

namespace Slowtrip.Render.Gui;

/// <summary>
/// Dear ImGui renderer on SDL_GPU (ImGui 1.92 dynamic textures). Buffers grow on demand
/// and are reused across frames, so steady-state frames do not allocate.
/// </summary>
public sealed unsafe class ImGuiRenderer : IDisposable
{
    private readonly GpuContext _gpu;
    private readonly SDL_GPUGraphicsPipeline* _pipeline;
    private readonly SDL_GPUSampler* _sampler;
    private SDL_GPUBuffer* _vertexBuffer;
    private SDL_GPUBuffer* _indexBuffer;
    private SDL_GPUTransferBuffer* _transfer;
    private uint _vertexCapacity;
    private uint _indexCapacity;
    private uint _transferCapacity;

    public ImGuiRenderer(GpuContext gpu)
    {
        _gpu = gpu;
        var io = ImGui.GetIO();
        io.BackendFlags |= ImGuiBackendFlags.RendererHasTextures | ImGuiBackendFlags.RendererHasVtxOffset;

        _pipeline = CreatePipeline(gpu);
        var samplerInfo = new SDL_GPUSamplerCreateInfo
        {
            min_filter = SDL_GPUFilter.SDL_GPU_FILTER_LINEAR,
            mag_filter = SDL_GPUFilter.SDL_GPU_FILTER_LINEAR,
            mipmap_mode = SDL_GPUSamplerMipmapMode.SDL_GPU_SAMPLERMIPMAPMODE_LINEAR,
            address_mode_u = SDL_GPUSamplerAddressMode.SDL_GPU_SAMPLERADDRESSMODE_CLAMP_TO_EDGE,
            address_mode_v = SDL_GPUSamplerAddressMode.SDL_GPU_SAMPLERADDRESSMODE_CLAMP_TO_EDGE,
            address_mode_w = SDL_GPUSamplerAddressMode.SDL_GPU_SAMPLERADDRESSMODE_CLAMP_TO_EDGE,
        };
        _sampler = SDL_CreateGPUSampler(gpu.Device, &samplerInfo);
    }

    /// <summary>Uploads textures and geometry of the current draw data. Call inside a copy pass.</summary>
    public void Upload(SDL_GPUCopyPass* copyPass, ImDrawDataPtr drawData)
    {
        var textures = drawData.Handle->Textures;
        if (textures != null)
        {
            for (var i = 0; i < textures->Size; i++)
            {
                UpdateTexture(copyPass, textures->Data[i].Handle);
            }
        }

        if (drawData.TotalVtxCount == 0)
        {
            return;
        }

        var vertexBytes = (uint)(drawData.TotalVtxCount * sizeof(ImDrawVert));
        var indexBytes = (uint)(drawData.TotalIdxCount * sizeof(ushort));
        EnsureBuffer(ref _vertexBuffer, ref _vertexCapacity, vertexBytes, SDL_GPUBufferUsageFlags.SDL_GPU_BUFFERUSAGE_VERTEX);
        EnsureBuffer(ref _indexBuffer, ref _indexCapacity, indexBytes, SDL_GPUBufferUsageFlags.SDL_GPU_BUFFERUSAGE_INDEX);
        EnsureTransfer(vertexBytes + indexBytes);

        var mapped = (byte*)SDL_MapGPUTransferBuffer(_gpu.Device, _transfer, true);
        var vtxDst = (ImDrawVert*)mapped;
        var idxDst = (ushort*)(mapped + vertexBytes);
        for (var n = 0; n < drawData.CmdListsCount; n++)
        {
            var list = drawData.CmdLists.Data[n].Handle;
            var vtx = list->VtxBuffer;
            var idx = list->IdxBuffer;
            Buffer.MemoryCopy(vtx.Data, vtxDst, vtx.Size * sizeof(ImDrawVert), vtx.Size * sizeof(ImDrawVert));
            Buffer.MemoryCopy(idx.Data, idxDst, idx.Size * sizeof(ushort), idx.Size * sizeof(ushort));
            vtxDst += vtx.Size;
            idxDst += idx.Size;
        }

        SDL_UnmapGPUTransferBuffer(_gpu.Device, _transfer);
        CopyToBuffer(copyPass, 0, _vertexBuffer, vertexBytes);
        CopyToBuffer(copyPass, vertexBytes, _indexBuffer, indexBytes);
    }

    /// <summary>Records draw commands. Call inside the render pass, after the 3D scene.</summary>
    public void Draw(SDL_GPUCommandBuffer* cmd, SDL_GPURenderPass* pass, ImDrawDataPtr drawData)
    {
        var fbWidth = drawData.DisplaySize.X * drawData.FramebufferScale.X;
        var fbHeight = drawData.DisplaySize.Y * drawData.FramebufferScale.Y;
        if (drawData.TotalVtxCount == 0 || fbWidth <= 0 || fbHeight <= 0)
        {
            return;
        }

        SDL_BindGPUGraphicsPipeline(pass, _pipeline);
        var vb = new SDL_GPUBufferBinding { buffer = _vertexBuffer };
        var ib = new SDL_GPUBufferBinding { buffer = _indexBuffer };
        SDL_BindGPUVertexBuffers(pass, 0, &vb, 1);
        SDL_BindGPUIndexBuffer(pass, &ib, SDL_GPUIndexElementSize.SDL_GPU_INDEXELEMENTSIZE_16BIT);

        var viewport = new SDL_GPUViewport { w = fbWidth, h = fbHeight, max_depth = 1f };
        SDL_SetGPUViewport(pass, &viewport);

        // Maps ImGui display coordinates to clip space.
        var scale = new Vector2(2f / drawData.DisplaySize.X, -2f / drawData.DisplaySize.Y);
        var transform = new Vector4(
            scale.X,
            scale.Y,
            -1f - (drawData.DisplayPos.X * scale.X),
            1f - (drawData.DisplayPos.Y * scale.Y));
        SDL_PushGPUVertexUniformData(cmd, 0, (IntPtr)(&transform), (uint)sizeof(Vector4));

        var clipOffset = drawData.DisplayPos;
        var clipScale = drawData.FramebufferScale;
        var globalVtx = 0;
        var globalIdx = 0;
        for (var n = 0; n < drawData.CmdListsCount; n++)
        {
            var list = drawData.CmdLists.Data[n].Handle;
            for (var c = 0; c < list->CmdBuffer.Size; c++)
            {
                var drawCmd = &list->CmdBuffer.Data[c];
                var min = new Vector2(
                    MathF.Max((drawCmd->ClipRect.X - clipOffset.X) * clipScale.X, 0f),
                    MathF.Max((drawCmd->ClipRect.Y - clipOffset.Y) * clipScale.Y, 0f));
                var max = new Vector2(
                    MathF.Min((drawCmd->ClipRect.Z - clipOffset.X) * clipScale.X, fbWidth),
                    MathF.Min((drawCmd->ClipRect.W - clipOffset.Y) * clipScale.Y, fbHeight));
                if (max.X <= min.X || max.Y <= min.Y)
                {
                    continue;
                }

                var scissor = new SDL_Rect { x = (int)min.X, y = (int)min.Y, w = (int)(max.X - min.X), h = (int)(max.Y - min.Y) };
                SDL_SetGPUScissor(pass, &scissor);

                var binding = new SDL_GPUTextureSamplerBinding
                {
                    texture = (SDL_GPUTexture*)ImGui.GetTexID(drawCmd).Handle,
                    sampler = _sampler,
                };
                SDL_BindGPUFragmentSamplers(pass, 0, &binding, 1);
                SDL_DrawGPUIndexedPrimitives(
                    pass,
                    drawCmd->ElemCount,
                    1,
                    (uint)(globalIdx + (int)drawCmd->IdxOffset),
                    globalVtx + (int)drawCmd->VtxOffset,
                    0);
            }

            globalVtx += list->VtxBuffer.Size;
            globalIdx += list->IdxBuffer.Size;
        }
    }

    public void Dispose()
    {
        var textures = ImGui.GetPlatformIO().Textures;
        for (var i = 0; i < textures.Size; i++)
        {
            var tex = textures.Data[i].Handle;
            if (tex->TexID.Handle != 0)
            {
                SDL_ReleaseGPUTexture(_gpu.Device, (SDL_GPUTexture*)tex->TexID.Handle);
                ImGui.SetTexID(tex, default);
                ImGui.SetStatus(tex, ImTextureStatus.Destroyed);
            }
        }

        SDL_ReleaseGPUBuffer(_gpu.Device, _vertexBuffer);
        SDL_ReleaseGPUBuffer(_gpu.Device, _indexBuffer);
        SDL_ReleaseGPUTransferBuffer(_gpu.Device, _transfer);
        SDL_ReleaseGPUSampler(_gpu.Device, _sampler);
        SDL_ReleaseGPUGraphicsPipeline(_gpu.Device, _pipeline);
    }

    private void UpdateTexture(SDL_GPUCopyPass* copyPass, ImTextureData* tex)
    {
        switch (tex->Status)
        {
            case ImTextureStatus.WantCreate:
                {
                    var info = new SDL_GPUTextureCreateInfo
                    {
                        type = SDL_GPUTextureType.SDL_GPU_TEXTURETYPE_2D,
                        format = SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_R8G8B8A8_UNORM,
                        usage = SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_SAMPLER,
                        width = (uint)tex->Width,
                        height = (uint)tex->Height,
                        layer_count_or_depth = 1,
                        num_levels = 1,
                    };
                    var texture = SDL_CreateGPUTexture(_gpu.Device, &info);
                    ImGui.SetTexID(tex, new ImTextureID((ulong)texture));
                    UploadPixels(copyPass, tex, texture);
                    break;
                }

            case ImTextureStatus.WantUpdates:
                // Re-uploads the whole atlas: font atlas updates are rare (new glyphs or sizes).
                UploadPixels(copyPass, tex, (SDL_GPUTexture*)tex->TexID.Handle);
                break;

            case ImTextureStatus.WantDestroy when tex->UnusedFrames > 0:
                SDL_ReleaseGPUTexture(_gpu.Device, (SDL_GPUTexture*)tex->TexID.Handle);
                ImGui.SetTexID(tex, default);
                ImGui.SetStatus(tex, ImTextureStatus.Destroyed);
                break;
        }
    }

    private void UploadPixels(SDL_GPUCopyPass* copyPass, ImTextureData* tex, SDL_GPUTexture* texture)
    {
        if (tex->Format != ImTextureFormat.Rgba32)
        {
            throw new NotSupportedException($"ImGui texture format {tex->Format} is not supported.");
        }

        var size = (uint)(tex->Width * tex->Height * 4);
        var info = new SDL_GPUTransferBufferCreateInfo
        {
            usage = SDL_GPUTransferBufferUsage.SDL_GPU_TRANSFERBUFFERUSAGE_UPLOAD,
            size = size,
        };

        // One-off transfer buffer: texture uploads only happen when the atlas changes.
        var transfer = SDL_CreateGPUTransferBuffer(_gpu.Device, &info);
        var mapped = (void*)SDL_MapGPUTransferBuffer(_gpu.Device, transfer, false);
        Buffer.MemoryCopy(tex->Pixels, mapped, size, size);
        SDL_UnmapGPUTransferBuffer(_gpu.Device, transfer);

        var source = new SDL_GPUTextureTransferInfo { transfer_buffer = transfer };
        var region = new SDL_GPUTextureRegion { texture = texture, w = (uint)tex->Width, h = (uint)tex->Height, d = 1 };
        SDL_UploadToGPUTexture(copyPass, &source, &region, false);
        SDL_ReleaseGPUTransferBuffer(_gpu.Device, transfer); // Deferred by SDL until the copy completes.
        ImGui.SetStatus(tex, ImTextureStatus.Ok);
    }

    private void EnsureBuffer(ref SDL_GPUBuffer* buffer, ref uint capacity, uint size, SDL_GPUBufferUsageFlags usage)
    {
        if (size <= capacity)
        {
            return;
        }

        if (buffer != null)
        {
            SDL_ReleaseGPUBuffer(_gpu.Device, buffer);
        }

        capacity = Math.Max(size, capacity * 2);
        var info = new SDL_GPUBufferCreateInfo { usage = usage, size = capacity };
        buffer = SDL_CreateGPUBuffer(_gpu.Device, &info);
    }

    private void EnsureTransfer(uint size)
    {
        if (size <= _transferCapacity)
        {
            return;
        }

        if (_transfer != null)
        {
            SDL_ReleaseGPUTransferBuffer(_gpu.Device, _transfer);
        }

        _transferCapacity = Math.Max(size, _transferCapacity * 2);
        var info = new SDL_GPUTransferBufferCreateInfo
        {
            usage = SDL_GPUTransferBufferUsage.SDL_GPU_TRANSFERBUFFERUSAGE_UPLOAD,
            size = _transferCapacity,
        };
        _transfer = SDL_CreateGPUTransferBuffer(_gpu.Device, &info);
    }

    private void CopyToBuffer(SDL_GPUCopyPass* copyPass, uint offset, SDL_GPUBuffer* destination, uint size)
    {
        var source = new SDL_GPUTransferBufferLocation { transfer_buffer = _transfer, offset = offset };
        var region = new SDL_GPUBufferRegion { buffer = destination, size = size };
        SDL_UploadToGPUBuffer(copyPass, &source, &region, true);
    }

    private static SDL_GPUGraphicsPipeline* CreatePipeline(GpuContext gpu)
    {
        var vs = gpu.LoadShader("imgui.vert", SDL_GPUShaderStage.SDL_GPU_SHADERSTAGE_VERTEX, uniformBuffers: 1, samplers: 0);
        var fs = gpu.LoadShader("imgui.frag", SDL_GPUShaderStage.SDL_GPU_SHADERSTAGE_FRAGMENT, uniformBuffers: 0, samplers: 1);

        var bufferDesc = new SDL_GPUVertexBufferDescription
        {
            slot = 0,
            pitch = (uint)sizeof(ImDrawVert),
            input_rate = SDL_GPUVertexInputRate.SDL_GPU_VERTEXINPUTRATE_VERTEX,
        };
        var attributes = stackalloc SDL_GPUVertexAttribute[3];
        attributes[0] = new SDL_GPUVertexAttribute
        {
            location = 0,
            format = SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_FLOAT2,
            offset = (uint)Marshal.OffsetOf<ImDrawVert>(nameof(ImDrawVert.Pos)),
        };
        attributes[1] = new SDL_GPUVertexAttribute
        {
            location = 1,
            format = SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_FLOAT2,
            offset = (uint)Marshal.OffsetOf<ImDrawVert>(nameof(ImDrawVert.Uv)),
        };
        attributes[2] = new SDL_GPUVertexAttribute
        {
            location = 2,
            format = SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_UBYTE4_NORM,
            offset = (uint)Marshal.OffsetOf<ImDrawVert>(nameof(ImDrawVert.Col)),
        };

        var colorTarget = new SDL_GPUColorTargetDescription
        {
            format = gpu.SwapchainFormat,
            blend_state = new SDL_GPUColorTargetBlendState
            {
                enable_blend = true,
                src_color_blendfactor = SDL_GPUBlendFactor.SDL_GPU_BLENDFACTOR_SRC_ALPHA,
                dst_color_blendfactor = SDL_GPUBlendFactor.SDL_GPU_BLENDFACTOR_ONE_MINUS_SRC_ALPHA,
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
                cull_mode = SDL_GPUCullMode.SDL_GPU_CULLMODE_NONE,
            },
            // Same render pass as the scene: declare the depth target but never test or write it.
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
            : throw new InvalidOperationException($"ImGui pipeline creation failed: {SDL_GetError()}");
    }
}
