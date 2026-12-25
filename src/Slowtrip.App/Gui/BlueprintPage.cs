using System.Numerics;
using Hexa.NET.ImGui;
using SDL;
using Slowtrip.App.Localization;
using Slowtrip.App.Vehicles;
using Slowtrip.Render;
using Slowtrip.Render.Holograms;
using Slowtrip.Vehicles.Display;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.App.Gui;

/// <summary>
/// Blueprints of every vehicle: a hologram to turn, take apart and point at, or two side by side at one scale, between the
/// list of the vehicles and the legend. Fills the window, over nothing else. Allocates when another vehicle is shown, never
/// from frame to frame.
/// </summary>
public sealed class BlueprintPage : IDisposable
{
    private const float Margin = 14f; // Unscaled, as the ones below.
    private const float ListWidth = 236f;
    private const float SheetWidth = 292f;
    private const float ComparedSheetWidth = 330f;
    private const float BarWidth = 700f;
    private const float MinRegion = 340f; // Narrower between the panels, the legend goes.
    private const float Fill = 0.8f; // Share of the space between the panels the hologram takes.
    private const float ComparedFill = 0.92f; // The same for two vehicles.
    private const float ComparedGap = 26f; // Between their floors, unscaled.
    private const float MaxLabelShare = 0.6f; // Of the width of that space, for the names of the parts.
    private const float EaseRate = 9f; // Per second.
    private const float SkipTime = 3f; // s, in the film.
    private const float DragSpeed = 0.007f; // rad per point.
    private const float ClickSlack = 4f; // Points the mouse may move in a click.

    private readonly VehicleCatalog _catalog = VehicleCatalog.Load();
    private readonly VehicleBlueprint?[] _blueprints;
    private readonly HologramRenderer _holograms;
    private readonly BlueprintStage _main;
    private readonly BlueprintStage _beside; // The vehicle compared.
    private readonly BlueprintFilm _film;
    private readonly BlueprintLegend _legend = new();
    private readonly BlueprintFilter _filter;

    private BlueprintOptions _options = BlueprintOptions.Initial;
    private BlueprintPose _pose;
    private int _selected; // Index in the catalog.
    private int _compared = -1;
    private ulong _highlight; // Bit per kind pointed at in the legend.
    private Vector2 _framed; // Space between the panels: the full screen keeps its scale.
    private float _scale; // Window points per metre, eased; 0: not set yet.
    private Vehicle? _driven; // In the game behind, which holds still.
    private bool _fullScreen;
    private bool _dragging;
    private float _dragged;

    public BlueprintPage(GpuContext gpu)
    {
        _filter = new BlueprintFilter(_catalog);
        _holograms = new HologramRenderer(gpu, count: 4);
        _film = new BlueprintFilm(_holograms[2], _holograms[3]);
        _main = new BlueprintStage(_holograms[0]);
        _beside = new BlueprintStage(_holograms[1]);
        _blueprints = new VehicleBlueprint?[_catalog.Definitions.Length];
    }

    /// <summary>To draw under the page: see <see cref="FrameRenderer.Hologram"/>.</summary>
    public HologramRenderer Hologram => _holograms;

    /// <summary>Shows the vehicle driven in the game, as it is now, or the last one shown. The view and every choice start afresh.</summary>
    /// <param name="driven">Must hold still while the page is open. Null for none.</param>
    public void Open(Vehicle? driven = null)
    {
        _driven = driven;
        var index = driven != null ? Array.FindIndex(_catalog.Definitions, d => d.Id == driven.Definition.Id) : _selected;
        _film.Stop();
        _options = BlueprintOptions.Initial;
        _options.FourWheel = driven?.FourWheelDrive ?? false;
        _options.Lit = driven?.HeadlightsOn ?? false;
        _pose = default;
        _filter.Clear();
        _legend.Reset();
        BlueprintFilterBar.Close();
        _compared = -1;
        _fullScreen = _dragging = false;
        _scale = 0f;
        _main.View.Look(HologramView.Default.X, HologramView.Default.Y, flat: false, snap: true);
        _selected = Math.Max(index, 0);
        Show(_main, _selected);
        _main.Visible = _holograms.Visible = true;
    }

    public void Close()
    {
        _film.Stop();
        _holograms.Visible = false;
        _driven = null;
    }

    /// <summary>Closes the filters, or leaves the full screen; false if there is nothing to leave but the page.</summary>
    public bool Back()
    {
        if (!_fullScreen && BlueprintFilterBar.Close())
        {
            return true;
        }

        var left = _fullScreen;
        _fullScreen = false;
        return left;
    }

    public void Dispose() => _holograms.Dispose();

    /// <summary>Up and down: another vehicle; space: turns on its own or not, or holds the film; left and right: back and forth in it; F: full screen. False: not for the page.</summary>
    public bool HandleKey(SDL_Scancode key)
    {
        switch (key)
        {
            case SDL_Scancode.SDL_SCANCODE_UP:
                Step(-1);
                return true;
            case SDL_Scancode.SDL_SCANCODE_DOWN:
                Step(1);
                return true;
            case SDL_Scancode.SDL_SCANCODE_SPACE:
                if (_film.Playing)
                {
                    _film.Paused = !_film.Paused;
                }
                else
                {
                    _options.Turning = !_options.Turning;
                }

                return true;
            case SDL_Scancode.SDL_SCANCODE_LEFT or SDL_Scancode.SDL_SCANCODE_RIGHT when _film.Playing:
                _film.Seek(_film.Time + (key == SDL_Scancode.SDL_SCANCODE_LEFT ? -SkipTime : SkipTime));
                return true;
            case SDL_Scancode.SDL_SCANCODE_F:
                _fullScreen = !_fullScreen;
                return true;
            default:
                return false;
        }
    }

    /// <summary>Draws the page and readies the holograms of this frame. True when Back is pressed.</summary>
    public bool Draw(float dt)
    {
        var display = ImGui.GetIO().DisplaySize;
        if (display.X <= 0f || display.Y <= 0f)
        {
            return false; // Minimized.
        }

        var margin = UiTheme.Scaled(Margin);
        if (_fullScreen)
        {
            BlueprintFilterBar.Close();
        }

        var back = !_fullScreen && DrawList(margin, display.Y);
        var before = _options;
        var region = DrawPanels(margin, display);
        if (_options != before)
        {
            Play(false); // The user takes over.
        }

        var shown = _options;
        Steer(); // May stop the film.
        if (_film.Playing)
        {
            _main.Move(region, Middle(region), 1f - MathF.Exp(-EaseRate * dt));
            _film.Update(dt, _main.View, _main.Center, display);
            shown = _film.Options;
            _beside.Visible = false;
        }

        _pose.Update(shown, dt, EaseRate);
        if (_film.Ride is { } ride)
        {
            _pose.Angle = ride.WheelAngle; // The cuts and the slow motion do not wait.
            _pose.Explode = shown.Explode;
            _pose.Lights = _film.Lights;
            _pose.Time = _film.Time;
        }
        else
        {
            Arrange(dt, shown, region, display);
        }

        Point(shown);
        var compared = _beside.Visible;
        _main.Update(dt, shown, _pose, _highlight, alone: !compared, _film.Ride);
        BlueprintOverlay.Draw(_main, shown, _pose.Explode, compared || _fullScreen ? NameOf(_selected) : null, BlueprintColors.Line);
        if (compared)
        {
            _beside.Update(dt, shown, _pose, _highlight, alone: false);
            BlueprintOverlay.Draw(_beside, shown, _pose.Explode, NameOf(_compared), BlueprintColors.Dimension);
        }

        return back;
    }

    private bool DrawList(float margin, float height)
    {
        // First: a new vehicle must be ready before this frame's hologram is.
        var back = BlueprintList.Draw(_catalog, _filter, _selected, _compared, new Vector2(margin), UiTheme.Scaled(ListWidth), height - (2f * margin), out var picked, out var toCompare);
        if (picked >= 0)
        {
            Select(picked);
        }

        if (toCompare >= 0)
        {
            Compare(toCompare == _compared ? -1 : toCompare);
        }

        return back;
    }

    /// <summary>The bar, the legend and the full screen button. Returns what is left between them: left, top, right, bottom.</summary>
    private Vector4 DrawPanels(float margin, Vector2 display)
    {
        var blueprint = BlueprintOf(_selected);
        var other = _compared >= 0 ? BlueprintOf(_compared) : null;
        var sheetWidth = UiTheme.Scaled(other == null ? SheetWidth : ComparedSheetWidth);
        var left = (2f * margin) + UiTheme.Scaled(ListWidth);
        var right = display.X - margin;
        var sheet = right - margin - sheetWidth - left >= UiTheme.Scaled(MinRegion);
        right -= sheet ? margin + sheetWidth : 0f;
        _framed = new Vector2(right - left, 0f);
        if (_fullScreen)
        {
            (left, right, sheet) = (margin, display.X - margin, false);
        }

        var playing = _film.Playing;
        var fourWheel = blueprint.Definition.Driveline.FourWheelDrive || other is { Definition.Driveline.FourWheelDrive: true };
        var barWidth = MathF.Min(UiTheme.Scaled(BarWidth), right - left);
        var barHeight = BlueprintControls.Draw(ref _options, _main.View, fourWheel, _film, ref playing, new Vector2((left + right) * 0.5f, display.Y - margin), barWidth);
        if (playing != _film.Playing)
        {
            Play(playing);
        }

        _highlight = sheet
            ? BlueprintSheet.Draw(_legend, _main.Live, blueprint, NameOf(_selected), other, other == null ? default : NameOf(_compared), ref _options, new Vector2(right + margin, margin), sheetWidth, display.Y - (2f * margin), margin)
            : 0UL;
        if (BlueprintControls.FullScreen(_fullScreen, new Vector2(right, margin)))
        {
            _fullScreen = !_fullScreen;
        }

        var bottom = MathF.Max(display.Y - barHeight - (2f * margin), margin + 1f);
        _framed.Y = bottom - margin;
        return new Vector4(left, margin, right, bottom);
    }

    /// <summary>Gives each vehicle its place, one scale and one view for both.</summary>
    private void Arrange(float dt, in BlueprintOptions shown, Vector4 region, Vector2 window)
    {
        var view = _main.View;
        view.Turning = shown.Turning;
        view.Update(dt, _dragging);

        var compared = _compared >= 0;
        var size = _main.Size(_pose.Explode);
        var margin = _pose.Room * BlueprintOverlay.DimensionRoom;
        var labels = _pose.LabelRoom * 2f * UiTheme.Scaled(BlueprintLabels.Room);
        var ease = _scale == 0f ? 1f : 1f - MathF.Exp(-EaseRate * dt);
        if (!compared)
        {
            var room = Vector2.Max(new Vector2(_framed.X - MathF.Min(labels, _framed.X * MaxLabelShare), _framed.Y), Vector2.One) * Fill; // Around it: some air, and the columns of names.
            var extent = view.Extent(size, margin, 0f);
            _scale += (MathF.Min(room.X / extent.X, room.Y / extent.Y) - _scale) * ease;
            Place(_main, region, Middle(region), size.Y, ease);
            _beside.Visible = false;
            return;
        }

        // Side by side or one over the other, whichever shows them larger; as close as their floors allow.
        var other = _beside.Size(_pose.Explode);
        var level = MathF.Max(size.Y, other.Y); // On the same ground.
        var (floorA, floorB) = (VehicleHologram.FloorDiameter(_main.Blueprint), VehicleHologram.FloorDiameter(_beside.Blueprint));
        var a = view.Extent(size with { Y = level }, margin, floorA);
        var b = view.Extent(other with { Y = level }, margin, floorB);
        var gap = UiTheme.Scaled(ComparedGap);
        var names = MathF.Min(labels, _framed.X * 0.5f * MaxLabelShare);
        var abreast = MathF.Min(((_framed.X * ComparedFill) - gap - (2f * names)) / (a.X + b.X), _framed.Y * Fill / MathF.Max(a.Y, b.Y));

        var over = view.Extent(size, margin, floorA);
        var under = view.Extent(other, margin, floorB);
        var row = gap + (2f * ImGui.GetFontSize()); // With the name of the lower one.
        var stacked = MathF.Min(((_framed.X * ComparedFill) - MathF.Min(labels, _framed.X * MaxLabelShare)) / MathF.Max(over.X, under.X), ((_framed.Y * ComparedFill) - row) / (over.Y + under.Y));
        var stack = (view.Flatness > 0.5f || shown.Labels) && stacked > abreast; // Long side views, or names on both sides.
        _scale += (MathF.Max(stack ? stacked : abreast, 1f) - _scale) * ease;

        var middle = Middle(region);
        var (main, beside, mainCenter, besideCenter) = (region, region, middle, middle);
        var besideEase = _beside.Visible ? ease : 1f;
        _beside.Visible = true;
        _beside.View.Follow(view);
        if (stack)
        {
            var (first, second) = (over.Y * stacked, under.Y * stacked);
            var top = middle.Y - ((first + row + second) * 0.5f);
            mainCenter.Y = top + (first * 0.5f);
            besideCenter.Y = top + first + row + (second * 0.5f);
            main.W = beside.Y = top + first + (gap * 0.5f);
            Place(_main, main, mainCenter, size.Y, ease);
            Place(_beside, beside, besideCenter, other.Y, besideEase);
        }
        else
        {
            var (first, second) = ((a.X * abreast) + names, (b.X * abreast) + names);
            var left = middle.X - ((first + gap + second) * 0.5f);
            mainCenter.X = left + (first * 0.5f);
            besideCenter.X = left + first + gap + (second * 0.5f);
            main.Z = beside.X = left + first + (gap * 0.5f);
            Place(_main, main, mainCenter, level, ease);
            Place(_beside, beside, besideCenter, level, besideEase);
        }

        void Place(BlueprintStage stage, Vector4 to, Vector2 center, float height, float by)
        {
            stage.Move(to, center, by);
            stage.View.Place(stage.Blueprint.Middle + new Vector3(0f, height * 0.5f, 0f), _scale, stage.Center, window);
        }
    }

    private static Vector2 Middle(Vector4 region) => new((region.X + region.Z) * 0.5f, (region.Y + region.W) * 0.5f);

    /// <summary>What the mouse is over; a click on a part shows its kind alone, a second one or a click beside it shows everything again.</summary>
    private void Point(in BlueprintOptions shown)
    {
        var io = ImGui.GetIO();
        var click = _dragging && !ImGui.IsMouseDown(ImGuiMouseButton.Left);
        _dragging &= !click;
        var still = _dragging && _dragged <= ClickSlack; // Pressed, not turning it: what is pointed at stays so.
        var free = (!_dragging || still) && !io.WantCaptureMouse && ImGui.IsMousePosValid() && !_film.Playing;
        _main.Hovered = free ? _main.Pick(io.MousePos, shown.Kinds, _pose.Explode) : -1;
        _beside.Hovered = free && _beside.Visible ? _beside.Pick(io.MousePos, shown.Kinds, _pose.Explode) : -1;
        if (!click || !free || _dragged > ClickSlack)
        {
            return;
        }

        var stage = _main.Hovered >= 0 ? _main : _beside;
        var alone = stage.Hovered >= 0 ? VehicleBlueprint.PointedWith(stage.Blueprint.Parts[stage.Hovered].Kind) : VehicleBlueprint.AllKinds;
        _options.Kinds = _options.Kinds == alone ? VehicleBlueprint.AllKinds : alone;
    }

    /// <summary>Drag to turn, wheel to come closer: from then on it no longer turns on its own. A drag goes on over the panels.</summary>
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
            Play(false);
            _main.View.Zoom(io.MouseWheel);
        }

        if (_dragging && ImGui.IsMouseDown(ImGuiMouseButton.Left) && io.MouseDelta != Vector2.Zero)
        {
            _dragged += io.MouseDelta.Length();
            if (_dragged > ClickSlack)
            {
                Play(false);
                _options.Turning = false;
                _main.View.Drag(-io.MouseDelta.X * DragSpeed, -io.MouseDelta.Y * DragSpeed);
            }
        }
    }

    private void Play(bool on)
    {
        if (on)
        {
            _film.Start(_main.Blueprint);
        }
        else if (_film.Playing)
        {
            _film.Stop();
            _main.View.Settle(); // A cut, back to its stand.
            _main.Form();
        }
    }

    /// <summary>The next vehicle of those the list shows.</summary>
    private void Step(int by)
    {
        var order = _filter.Order;
        var count = order.Length;
        var from = order.IndexOf(_selected);
        for (var i = 1; i < count; i++)
        {
            var index = order[(from + (by * i) + count) % count];
            if (_filter.Accepts(index))
            {
                Select(index);
                return;
            }
        }
    }

    private void Select(int index)
    {
        _compared = -1; // Two at once is for the compare button alone.
        if (index == _selected)
        {
            return;
        }

        _selected = index;
        Show(_main, index);
        if (_film.Playing)
        {
            _film.Start(_main.Blueprint); // The next star.
        }
    }

    /// <summary>Puts a vehicle beside the selected one, -1 for none.</summary>
    private void Compare(int index)
    {
        _compared = index;
        if (index >= 0)
        {
            Play(false);
            Show(_beside, index);
        }
    }

    private void Show(BlueprintStage stage, int index)
    {
        stage.Show(BlueprintOf(index));
        stage.Live = _driven?.Definition.Id == _catalog.Definitions[index].Id ? _driven : null;
    }

    private VehicleBlueprint BlueprintOf(int index) => _blueprints[index] ??= new VehicleBlueprint(_catalog.Definitions[index]);

    private TextId NameOf(int index) => _catalog.NameOf(_catalog.Definitions[index]);
}
