using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using Hexa.NET.ImGui;
using SDL;
using static SDL.SDL3;

namespace Slowtrip.Render.Text;

/// <summary>World-space label vertex: atlas UV and RGBA8 color (R in the lowest byte).</summary>
[StructLayout(LayoutKind.Sequential)]
public struct LabelVertex
{
    public Vector3 Position;
    public Vector2 Uv;
    public uint Color;

    public static readonly unsafe uint Size = (uint)sizeof(LabelVertex);
}

/// <summary>
/// Floating signs in the scene: one line of text on a dark panel, upright and turned towards the
/// camera about the vertical axis. Glyphs come from the ImGui font atlas (baked at
/// <see cref="BakeSize"/> pixels), so any UI font and language works. Depth-tested, alpha-blended,
/// no depth write: draw after the opaque and translucent geometry, before the UI.
/// Rebuilt every frame from <see cref="Begin"/> on (a few hundred vertices), or kept across frames
/// (text painted on the ground, <see cref="AddFlat"/>) and uploaded only when changed; fixed
/// capacity, no allocation after construction.
/// </summary>
public sealed unsafe class LabelRenderer : IDisposable
{
    /// <summary>Glyph raster size in pixels: crisp up close, without growing the atlas much.</summary>
    public const float BakeSize = 48f;

    private const int VerticesPerQuad = 6;
    private const float PaddingX = 0.45f; // Panel padding, in text heights.
    private const float PaddingY = 0.3f;
    private const float FadeStart = 50f; // Meters: labels fade out between these distances.
    private const float FadeEnd = 80f;
    private const float PanelAlpha = 0.35f;
    private const float TextAlpha = 0.8f;

    private readonly GpuContext _gpu;
    private readonly SDL_GPUGraphicsPipeline* _pipeline;
    private readonly SDL_GPUSampler* _sampler;
    private readonly SDL_GPUBuffer* _vertexBuffer;
    private readonly SDL_GPUTransferBuffer* _transfer;
    private readonly LabelVertex[] _vertices;
    private int _count;
    private int _uploadedCount;
    private bool _dirty;
    private Vector2 _atlasUvScale;
    private Vector3 _camera;
    private ImFontPtr _font;
    private ImFontBakedPtr _baked;

    public LabelRenderer(GpuContext gpu, int maxGlyphs = 1024)
    {
        _gpu = gpu;
        _vertices = new LabelVertex[maxGlyphs * VerticesPerQuad];
        var bytes = (uint)_vertices.Length * LabelVertex.Size;
        var bufferInfo = new SDL_GPUBufferCreateInfo { usage = SDL_GPUBufferUsageFlags.SDL_GPU_BUFFERUSAGE_VERTEX, size = bytes };
        _vertexBuffer = SDL_CreateGPUBuffer(gpu.Device, &bufferInfo);
        var transferInfo = new SDL_GPUTransferBufferCreateInfo { usage = SDL_GPUTransferBufferUsage.SDL_GPU_TRANSFERBUFFERUSAGE_UPLOAD, size = bytes };
        _transfer = SDL_CreateGPUTransferBuffer(gpu.Device, &transferInfo);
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
        _pipeline = CreatePipeline(gpu);
    }

    /// <summary>
    /// Starts this frame's labels, seen from <paramref name="cameraPosition"/>. Call inside the
    /// ImGui frame (glyphs may be baked into the atlas on first use).
    /// </summary>
    public void Begin(Vector3 cameraPosition, ImFontPtr font)
    {
        _count = 0;
        _dirty = true;
        _camera = cameraPosition;
        _font = font;
        _baked = font.GetFontBaked(BakeSize);
        _atlasUvScale = font.ContainerAtlas.TexUvScale;
    }

    /// <summary>
    /// True when labels built since <see cref="Begin"/> no longer match the font atlas (it was
    /// resized, so glyph coordinates moved), or <paramref name="font"/> is another one: rebuild them.
    /// For renderers kept across frames.
    /// </summary>
    public bool IsStale(ImFontPtr font) =>
        _font.Handle != font.Handle || _font.ContainerAtlas.TexUvScale != _atlasUvScale;

    /// <summary>
    /// Text lying in the plane of <paramref name="right"/> and <paramref name="up"/> (on the ground, say),
    /// centred on <paramref name="anchor"/>, without a panel or fading: <paramref name="textHeight"/>
    /// meters tall, shrunk to fit <paramref name="maxWidth"/>. Dropped when the capacity is reached.
    /// </summary>
    public void AddFlat(Vector3 anchor, Vector3 right, Vector3 up, ReadOnlySpan<byte> utf8, float textHeight, float maxWidth, uint textColor)
    {
        if (_baked.Handle == null || _count + (utf8.Length * VerticesPerQuad) > _vertices.Length)
        {
            return;
        }

        var width = TextWidth(utf8);
        var scale = textHeight / BakeSize;
        if (width * scale > maxWidth && maxWidth > 0f)
        {
            scale = maxWidth / width;
        }

        AddGlyphs(anchor, right, up, utf8, scale, width, textColor);
        _dirty = true;
    }

    /// <summary>
    /// One sign centred on <paramref name="anchor"/>: <paramref name="textHeight"/> meters tall
    /// text, shrunk to fit <paramref name="maxWidth"/> meters (panel included). Dropped when the
    /// capacity is reached or the camera is past <see cref="FadeEnd"/>.
    /// </summary>
    public void Add(Vector3 anchor, ReadOnlySpan<byte> utf8, float textHeight, float maxWidth, uint textColor = 0xFFFFFFFFu, uint panelColor = 0xFF1E1A17u)
    {
        var toCamera = _camera - anchor;
        var distance = toCamera.Length();
        if (distance >= FadeEnd || _baked.Handle == null)
        {
            return;
        }

        // Upright, turned about Y to face the camera; straight above or below, any heading works.
        var flat = new Vector2(toCamera.X, toCamera.Z);
        var right = flat.LengthSquared() > 1e-6f ? Vector3.Normalize(new Vector3(toCamera.Z, 0f, -toCamera.X)) : Vector3.UnitX;
        var fade = Math.Clamp((FadeEnd - distance) / (FadeEnd - FadeStart), 0f, 1f);

        var width = TextWidth(utf8);
        var scale = textHeight / BakeSize;
        var panelWidth = (width * scale) + (2f * PaddingX * textHeight);
        if (panelWidth > maxWidth && maxWidth > 0f)
        {
            scale *= maxWidth / panelWidth;
            textHeight *= maxWidth / panelWidth;
            panelWidth = maxWidth;
        }

        var lineHeight = BakeSize * scale;
        var panelHeight = lineHeight + (2f * PaddingY * textHeight);
        var glyphCount = utf8.Length + 1; // Upper bound: one quad per byte, plus the panel.
        if (_count + (glyphCount * VerticesPerQuad) > _vertices.Length)
        {
            return;
        }

        var white = _font.ContainerAtlas.TexUvWhitePixel;
        var panel = WithAlpha(panelColor, PanelAlpha * fade);
        AddQuad(anchor, right, Vector3.UnitY, -panelWidth * 0.5f, panelHeight * 0.5f, panelWidth * 0.5f, -panelHeight * 0.5f, white, white, panel);

        AddGlyphs(anchor, right, Vector3.UnitY, utf8, scale, width, WithAlpha(textColor, TextAlpha * fade));
        _dirty = true;
    }

    /// <summary>Copies the labels to the GPU if they changed since the last upload.</summary>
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

    /// <summary>Draws with the font atlas as it is after this frame's UI upload.</summary>
    public void Draw(SDL_GPUCommandBuffer* cmd, SDL_GPURenderPass* pass, in Matrix4x4 viewProjection)
    {
        if (_uploadedCount == 0 || _font.Handle == null)
        {
            return;
        }

        var atlas = (SDL_GPUTexture*)_font.ContainerAtlas.TexRef.GetTexID().Handle;
        if (atlas == null)
        {
            return; // Not created yet: the first UI upload creates it.
        }

        var vp = viewProjection;
        SDL_PushGPUVertexUniformData(cmd, 0, (IntPtr)(&vp), (uint)sizeof(Matrix4x4));
        SDL_BindGPUGraphicsPipeline(pass, _pipeline);
        var binding = new SDL_GPUBufferBinding { buffer = _vertexBuffer };
        SDL_BindGPUVertexBuffers(pass, 0, &binding, 1);
        var sampler = new SDL_GPUTextureSamplerBinding { texture = atlas, sampler = _sampler };
        SDL_BindGPUFragmentSamplers(pass, 0, &sampler, 1);
        SDL_DrawGPUPrimitives(pass, (uint)_uploadedCount, 1, 0, 0);
    }

    public void Dispose()
    {
        SDL_ReleaseGPUBuffer(_gpu.Device, _vertexBuffer);
        SDL_ReleaseGPUTransferBuffer(_gpu.Device, _transfer);
        SDL_ReleaseGPUSampler(_gpu.Device, _sampler);
        SDL_ReleaseGPUGraphicsPipeline(_gpu.Device, _pipeline);
    }

    private static uint WithAlpha(uint rgba, float alpha) =>
        (rgba & 0x00FFFFFFu) | ((uint)MathF.Round((rgba >> 24) * Math.Clamp(alpha, 0f, 1f)) << 24);

    /// <summary>Text width in atlas pixels.</summary>
    private float TextWidth(ReadOnlySpan<byte> utf8)
    {
        var width = 0f;
        while (Rune.DecodeFromUtf8(utf8, out var rune, out var used) == System.Buffers.OperationStatus.Done)
        {
            utf8 = utf8[used..];
            width += new ImFontGlyphPtr(_baked.FindGlyph((uint)rune.Value)).AdvanceX;
        }

        return width;
    }

    /// <summary>One quad per visible glyph, the line centred on <paramref name="anchor"/>. Glyph quads are relative to the pen, y down from the line top.</summary>
    private void AddGlyphs(Vector3 anchor, Vector3 right, Vector3 up, ReadOnlySpan<byte> utf8, float scale, float width, uint color)
    {
        var penX = -width * scale * 0.5f;
        var top = BakeSize * scale * 0.5f;
        while (Rune.DecodeFromUtf8(utf8, out var rune, out var used) == System.Buffers.OperationStatus.Done)
        {
            utf8 = utf8[used..];
            var g = new ImFontGlyphPtr(_baked.FindGlyph((uint)rune.Value));
            if (g.Visible != 0)
            {
                AddQuad(anchor, right, up, penX + (g.X0 * scale), top - (g.Y0 * scale), penX + (g.X1 * scale), top - (g.Y1 * scale),
                    new Vector2(g.U0, g.V0), new Vector2(g.U1, g.V1), color);
            }

            penX += g.AdvanceX * scale;
        }
    }

    /// <summary>Rectangle in the plane of <paramref name="right"/> and <paramref name="up"/>, from <paramref name="anchor"/>.</summary>
    private void AddQuad(Vector3 anchor, Vector3 right, Vector3 up, float x0, float y0, float x1, float y1, Vector2 uv0, Vector2 uv1, uint color)
    {
        var a = anchor + (right * x0) + (up * y0); // Top left.
        var b = anchor + (right * x1) + (up * y0);
        var c = anchor + (right * x1) + (up * y1);
        var d = anchor + (right * x0) + (up * y1);
        var va = new LabelVertex { Position = a, Uv = uv0, Color = color };
        var vb = new LabelVertex { Position = b, Uv = new Vector2(uv1.X, uv0.Y), Color = color };
        var vc = new LabelVertex { Position = c, Uv = uv1, Color = color };
        var vd = new LabelVertex { Position = d, Uv = new Vector2(uv0.X, uv1.Y), Color = color };
        _vertices[_count++] = va;
        _vertices[_count++] = vb;
        _vertices[_count++] = vc;
        _vertices[_count++] = va;
        _vertices[_count++] = vc;
        _vertices[_count++] = vd;
    }

    /// <summary>Textured, coloured world-space quads of <see cref="LabelVertex"/>, blended. Also the exhaust smoke's.</summary>
    internal static SDL_GPUGraphicsPipeline* CreatePipeline(GpuContext gpu)
    {
        var vs = gpu.LoadShader("label.vert", SDL_GPUShaderStage.SDL_GPU_SHADERSTAGE_VERTEX, uniformBuffers: 1, samplers: 0);
        var fs = gpu.LoadShader("imgui.frag", SDL_GPUShaderStage.SDL_GPU_SHADERSTAGE_FRAGMENT, uniformBuffers: 0, samplers: 1);

        var bufferDesc = new SDL_GPUVertexBufferDescription
        {
            slot = 0,
            pitch = LabelVertex.Size,
            input_rate = SDL_GPUVertexInputRate.SDL_GPU_VERTEXINPUTRATE_VERTEX,
        };
        var attributes = stackalloc SDL_GPUVertexAttribute[3];
        attributes[0] = new SDL_GPUVertexAttribute
        {
            location = 0,
            format = SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_FLOAT3,
            offset = (uint)Marshal.OffsetOf<LabelVertex>(nameof(LabelVertex.Position)),
        };
        attributes[1] = new SDL_GPUVertexAttribute
        {
            location = 1,
            format = SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_FLOAT2,
            offset = (uint)Marshal.OffsetOf<LabelVertex>(nameof(LabelVertex.Uv)),
        };
        attributes[2] = new SDL_GPUVertexAttribute
        {
            location = 2,
            format = SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_UBYTE4_NORM,
            offset = (uint)Marshal.OffsetOf<LabelVertex>(nameof(LabelVertex.Color)),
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
            depth_stencil_state = new SDL_GPUDepthStencilState
            {
                compare_op = SDL_GPUCompareOp.SDL_GPU_COMPAREOP_GREATER_OR_EQUAL, // Reversed-Z.
                enable_depth_test = true,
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
            : throw new InvalidOperationException($"Label pipeline creation failed: {SDL_GetError()}");
    }
}
