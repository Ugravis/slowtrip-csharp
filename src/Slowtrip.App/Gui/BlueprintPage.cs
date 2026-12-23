using System.Numerics;
using Hexa.NET.ImGui;
using SDL;
using Slowtrip.App.Localization;
using Slowtrip.App.Vehicles;
using Slowtrip.Render;
using Slowtrip.Render.Holograms;
using Slowtrip.Vehicles.Display;

namespace Slowtrip.App.Gui;

/// <summary>
/// Blueprints of every vehicle: a hologram to turn, take apart and point at, between the list of the vehicles and
/// the data sheet. Fills the window, over nothing else. Allocates when another vehicle is shown, never from frame to frame.
/// </summary>
public sealed class BlueprintPage : IDisposable
{
    private const uint AllLayers = (1u << VehicleBlueprint.LayerCount) - 1;
    private const float Margin = 14f; // Unscaled, as the ones below.
    private const float ListWidth = 236f;
    private const float SheetWidth = 268f;
    private const float BarWidth = 560f;
    private const float MinRegion = 340f; // Narrower between the panels, the data sheet goes.
    private const float Fill = 0.86f; // Share of the space between the panels the hologram takes.
    private const float FormingSpeed = 1.5f; // Heights of the vehicle per second.
    private const float EaseRate = 9f; // Per second.
    private const float WheelSpeed = 1.6f; // rad/s, when shown running.
    private const float DragSpeed = 0.007f; // rad per point.
    private const float ClickSlack = 4f; // Points the mouse may move in a click.

    private readonly VehicleCatalog _catalog = VehicleCatalog.Load();
    private readonly VehicleBlueprint?[] _blueprints;
    private readonly VehicleHologram _builder = new();
    private readonly HologramMesh _mesh = new();
    private readonly HologramRenderer _hologram;
    private readonly HologramView _view = new();
    private readonly float[] _shown = new float[HologramRenderer.MaxParts]; // Eased, per part: how much it shows...
    private readonly float[] _pointed = new float[HologramRenderer.MaxParts]; // ...and whether it is pointed at.

    private VehicleBlueprint _blueprint = null!; // Set by Open, before anything is drawn.
    private BlueprintOptions _options = new() { Layers = AllLayers, Turning = true };
    private int _selected = -1;
    private int _hovered = -1;
    private float _explode;
    private float _flow;
    private float _room; // Share of the room for the dimensions.
    private float _formed;
    private float _angle;
    private float _time;
    private bool _dragging;
    private float _dragged;

    public BlueprintPage(GpuContext gpu)
    {
        _hologram = new HologramRenderer(gpu);
        _blueprints = new VehicleBlueprint?[_catalog.Definitions.Length];
    }

    /// <summary>To draw under the page: see <see cref="FrameRenderer.Hologram"/>.</summary>
    public HologramRenderer Hologram => _hologram;

    /// <summary>Shows a vehicle, or the last one shown.</summary>
    /// <param name="vehicleId">Null for the last one.</param>
    /// <param name="fourWheel">Its four-wheel drive is engaged.</param>
    public void Open(string? vehicleId = null, bool fourWheel = false)
    {
        var index = vehicleId != null ? Array.FindIndex(_catalog.Definitions, d => d.Id == vehicleId) : _selected;
        _options.FourWheel = fourWheel;
        _hologram.Visible = true;
        _dragging = false;
        Select(Math.Max(index, 0));
        _formed = 0f; // Forms again each time.
    }

    public void Close() => _hologram.Visible = false;

    public void Dispose() => _hologram.Dispose();

    /// <summary>Up and down: another vehicle; space: turns on its own or not. False: not for the page.</summary>
    public bool HandleKey(SDL_Scancode key)
    {
        var count = _blueprints.Length;
        switch (key)
        {
            case SDL_Scancode.SDL_SCANCODE_UP:
                Select((_selected + count - 1) % count);
                return true;
            case SDL_Scancode.SDL_SCANCODE_DOWN:
                Select((_selected + 1) % count);
                return true;
            case SDL_Scancode.SDL_SCANCODE_SPACE:
                _options.Turning = !_options.Turning;
                return true;
            default:
                return false;
        }
    }

    /// <summary>Draws the page and readies the hologram of this frame. True when Back is pressed.</summary>
    public bool Draw(float dt)
    {
        var display = ImGui.GetIO().DisplaySize;
        if (display.X <= 0f || display.Y <= 0f)
        {
            return false; // Minimized.
        }

        var margin = UiTheme.Scaled(Margin);
        // First: a new vehicle must be ready before this frame's hologram is.
        var back = BlueprintList.Draw(_catalog, _selected, new Vector2(margin), UiTheme.Scaled(ListWidth), display.Y - (2f * margin), out var picked);
        if (picked >= 0)
        {
            Select(picked);
        }

        var left = (2f * margin) + UiTheme.Scaled(ListWidth);
        var right = display.X - (2f * margin) - UiTheme.Scaled(SheetWidth);
        var sheet = right - left >= UiTheme.Scaled(MinRegion);
        if (!sheet)
        {
            right = display.X - margin;
        }

        var barWidth = MathF.Min(UiTheme.Scaled(BarWidth), right - left);
        var barHeight = BlueprintControls.Draw(ref _options, _view, _blueprint, new Vector2((left + right) * 0.5f, display.Y - margin), barWidth);
        var min = new Vector2(left, margin);
        var max = new Vector2(right, display.Y - barHeight - (2f * margin));
        UpdateHologram(dt, min, max, display);
        BlueprintOverlay.Draw(_blueprint, _view, _options, _explode, _hovered, _formed >= _blueprint.Size.Y, min, max);

        if (sheet)
        {
            BlueprintSheet.Draw(_blueprint, _catalog.NameOf(_blueprint.Definition), ref _options.Layers, new Vector2(right + margin, margin), UiTheme.Scaled(SheetWidth), display.Y - (2f * margin));
        }

        return back;
    }

    private void Select(int index)
    {
        if (index == _selected)
        {
            return;
        }

        _selected = index;
        _blueprint = _blueprints[index] ??= new VehicleBlueprint(_catalog.Definitions[index]);
        _builder.Build(_blueprint, _mesh);
        _hologram.SetMesh(_mesh);
        _hovered = -1;
        _formed = 0f;
        Array.Fill(_shown, 1f);
        Array.Clear(_pointed);
    }

    private void UpdateHologram(float dt, Vector2 min, Vector2 max, Vector2 display)
    {
        var ease = 1f - MathF.Exp(-EaseRate * dt);
        _time = (_time + dt) % 1000f;
        _explode += (_options.Explode - _explode) * ease;
        _flow += ((_options.Running ? 1f : 0f) - _flow) * ease;
        _room += ((_options.Dimensions ? 1f : 0f) - _room) * ease;
        _angle += WheelSpeed * _flow * dt;
        var height = _blueprint.Size.Y * (1f + (1.7f * _explode)); // Exploded parts rise.
        _formed += height * FormingSpeed * dt;

        Steer();
        _view.Turning = _options.Turning;
        var region = Vector2.Max(max - min, Vector2.One);
        var size = new Vector3(_blueprint.Size.X * (1f + (0.5f * _explode)), height, _blueprint.Size.Z);
        _view.Update(dt, _blueprint.Middle, size, _room * BlueprintOverlay.DimensionRoom, _dragging, (min + max) * 0.5f, region * Fill, display);

        var io = ImGui.GetIO();
        _hovered = _dragging || io.WantCaptureMouse || !ImGui.IsMousePosValid()
            ? -1
            : _blueprint.Pick(_view.Eye, _view.Ray(io.MousePos), _options.Layers, _explode);
        Click();

        ref var frame = ref _hologram.Frame;
        frame.ViewProjection = _view.ViewProjection;
        frame.EyeTime = new Vector4(_view.Eye, _time);
        frame.Source = new Vector4(_blueprint.Layout.Engine.Center, _flow);
        frame.Screen.Z = 0.65f * io.DisplayFramebufferScale.Y * MathF.Max(UiTheme.Scale, 1f);
        frame.Screen.W = _formed >= height * 1.5f ? float.MaxValue : _formed; // Past the top: no edge left to see.
        PlaceParts(ease);
    }

    private void PlaceParts(float ease)
    {
        var parts = _blueprint.Parts;
        var states = _hologram.Parts;
        for (var i = 0; i < parts.Length; i++)
        {
            ref readonly var part = ref parts[i];
            var visible = (_options.Layers & (1u << (int)part.Layer)) != 0;
            var target = !visible ? 0f : _hovered >= 0 && _hovered != i ? 0.45f : 1f;
            _shown[i] += (target - _shown[i]) * ease;
            _pointed[i] += ((_hovered == i ? 1f : 0f) - _pointed[i]) * ease;

            var carries = _blueprint.Carries(part, _options.FourWheel);
            var turns = part.Axis != Vector3.Zero && (carries || part.Kind == BlueprintPartKind.Wheel); // Left out, a shaft stands still.
            var offset = part.Explode * _explode;
            ref var state = ref states[i];
            state.World = turns
                ? Matrix4x4.CreateTranslation(-part.Center) * Matrix4x4.CreateFromAxisAngle(part.Axis, _angle * part.Ratio) * Matrix4x4.CreateTranslation(part.Center + offset)
                : Matrix4x4.CreateTranslation(offset);
            state.Color = new Vector4(BlueprintColors.Of(part.Kind), _shown[i]);
            state.State = new Vector4(_pointed[i], carries ? 1f : 0f, BlueprintColors.FaceOpacity(part.Kind), 0f);
        }

        ref var floor = ref states[VehicleHologram.FloorPart(_blueprint)];
        floor.World = Matrix4x4.Identity;
        floor.Color = new Vector4(BlueprintColors.Floor, 1f - MathF.Min(_view.Flatness, 1f) * 0.6f);
        floor.State = new Vector4(0f, 0f, 0f, 1f);
    }

    /// <summary>Drag to turn it, wheel to come closer. A drag that starts on it goes on over the panels.</summary>
    private void Steer()
    {
        var io = ImGui.GetIO();
        if (!io.WantCaptureMouse && ImGui.IsMouseClicked(ImGuiMouseButton.Left))
        {
            _dragging = true;
            _dragged = 0f;
        }

        if (!io.WantCaptureMouse && io.MouseWheel != 0f)
        {
            _view.Zoom(io.MouseWheel);
        }

        if (_dragging && ImGui.IsMouseDown(ImGuiMouseButton.Left) && io.MouseDelta != Vector2.Zero)
        {
            _dragged += io.MouseDelta.Length();
            if (_dragged > ClickSlack)
            {
                _view.Drag(-io.MouseDelta.X * DragSpeed, -io.MouseDelta.Y * DragSpeed);
            }
        }
    }

    /// <summary>A click on a part shows its layer alone, a second one or a click beside it shows them all again.</summary>
    private void Click()
    {
        if (!_dragging || ImGui.IsMouseDown(ImGuiMouseButton.Left))
        {
            return;
        }

        _dragging = false;
        if (_dragged > ClickSlack)
        {
            return;
        }

        var io = ImGui.GetIO();
        var part = _blueprint.Pick(_view.Eye, _view.Ray(io.MousePos), _options.Layers, _explode);
        var alone = part >= 0 ? 1u << (int)_blueprint.Parts[part].Layer : AllLayers;
        _options.Layers = _options.Layers == alone ? AllLayers : alone;
    }
}

/// <summary>What the user chose to see.</summary>
internal struct BlueprintOptions
{
    /// <summary>Bit per <see cref="BlueprintLayer"/> shown.</summary>
    public uint Layers;

    /// <summary>0 assembled, 1 fully exploded.</summary>
    public float Explode;

    public bool Turning;
    public bool Dimensions;

    /// <summary>Wheels and shafts turn, the engine's power flows to them.</summary>
    public bool Running;

    public bool FourWheel;
}
