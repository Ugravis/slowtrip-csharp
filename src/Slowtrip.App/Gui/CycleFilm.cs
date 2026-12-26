using System.Numerics;
using Slowtrip.Render.Holograms;
using Slowtrip.Vehicles.Display;

namespace Slowtrip.App.Gui;

/// <summary>
/// The film of a two-wheeler: a <see cref="CycleRide"/> on a ribbon of light that builds itself ahead of the wheels, and the shots of it. Everything
/// follows from the place on the track, so any moment can be gone to at once. Allocates only when created.
/// </summary>
internal sealed class CycleFilm
{
    private const float LightsFrom = 13f; // m along the track: they flicker on, once it is whole.
    private const float LightsTo = 16f;
    private const float WaveSpeed = 14f; // m/s
    private const float WaveTime = 1.1f; // s
    private const float OnboardTo = 84f; // m along the track: the loop, from the bar, then from the side.
    private const float CameraRise = 0.25f; // m over the ribbon, at least, when it is on it.

    private static readonly ulong Everything = VehicleBlueprint.AllKinds & ~VehicleBlueprint.MaskOf(BlueprintPartKind.CenterOfMass);
    private static readonly ulong Power = VehicleBlueprint.MaskOf(BlueprintPartKind.Cranks) | VehicleBlueprint.MaskOf(BlueprintPartKind.Chain)
        | VehicleBlueprint.MaskOf(BlueprintPartKind.Engine) | VehicleBlueprint.MaskOf(BlueprintPartKind.Gearbox)
        | VehicleBlueprint.MaskOf(BlueprintPartKind.Wheel);

    private readonly HologramMesh _mesh = new();
    private readonly Vector3 _middle; // Of the bicycle, in its own space.
    private readonly Vector3 _crank;
    private readonly Vector3 _hub; // Of the rear wheel.
    private readonly Vector3 _bar;

    public CycleFilm(VehicleBlueprint blueprint)
    {
        var cycle = blueprint.Definition.Cycle!;
        Blueprint = blueprint;
        Ride = new CycleRide(blueprint);
        RibbonHologram.Build(Ride.Track, _mesh);
        _middle = new Vector3(0f, blueprint.Size.Y * 0.52f, blueprint.Middle.Z);
        _crank = cycle.Pedals?.Crank.Position ?? blueprint.Layout.Engine.Center;
        _hub = blueprint.Wheels[2].Center;
        _bar = cycle.Handlebar.Position;
    }

    public VehicleBlueprint Blueprint { get; }

    public CycleRide Ride { get; }

    /// <summary>What shows now.</summary>
    public BlueprintOptions Options { get; private set; }

    /// <summary>How bright the lamps are now, 0 to 1.</summary>
    public float Lights { get; private set; }

    public void Restart(Hologram ground)
    {
        ground.SetMesh(_mesh);
        Ride.Seek(0f);
    }

    /// <summary>One frame on.</summary>
    /// <param name="center">Of the free part of the window.</param>
    public void Update(float dt, HologramView view, Vector2 center, Vector2 window, Hologram ground)
    {
        Ride.Seek(Ride.Time >= Ride.Duration && dt > 0f ? 0f : Ride.Time + dt);
        var shown = BlueprintOptions.Initial;
        shown.Running = true;
        shown.Turning = false;
        shown.Kinds = Everything;
        var shot = Shoot(ref shown);
        Options = shown;
        view.Shoot(shot.Eye, shot.Target, shot.Up, shot.Fov, center, window);

        ref var frame = ref ground.Frame;
        frame.ViewProjection = view.ViewProjection;
        frame.EyeTime = new Vector4(view.Eye, Ride.Time);
        frame.Source = Vector4.Zero;
        frame.Screen.Z = BlueprintStage.LineWidth;
        frame.Screen.W = float.MaxValue;
        var landed = Ride.SinceLanding < WaveTime ? Ride.SinceLanding : -1f;
        RibbonHologram.Place(Ride, shot.Ahead, shot.Behind, ground.Parts, BlueprintColors.Floor * 1.5f, landed * WaveSpeed, 1f - (landed / WaveTime));
    }

    private Shot Shoot(ref BlueprintOptions shown)
    {
        var place = Ride.Place;
        var middle = On(_middle);
        Lights = 1f;
        if (place < CycleTrack.Turns - 1f) // The wheels roll in and the rest finds them; the camera comes round, low.
        {
            var t = Ease(place / (CycleTrack.Turns - 1f));
            Lights = Flicker((place - LightsFrom) / (LightsTo - LightsFrom));
            return new Shot(middle + Around(float.Lerp(2.5f, 0.75f, t), float.Lerp(0.05f, 0.24f, t), float.Lerp(4.6f, 2.6f, t)), middle, Tilted((1f - t) * 0.2f), 0.85f, 2.5f, 3f);
        }

        if (place < 34f) // Ahead of it, going backwards: it leans from one side to the other.
        {
            var t = (place - CycleTrack.Turns + 1f) / 17f;
            var cart = Ride.Track.At(place + float.Lerp(4.6f, 3.2f, t));
            return new Shot(cart.Position + (cart.Up * float.Lerp(0.5f, 0.9f, t)) - (cart.Right * 0.3f), middle, Vector3.Lerp(Vector3.UnitY, cart.Up, 0.4f), 0.75f, 4f, 9f);
        }

        if (place < CycleTrack.Rollers - 1f) // Behind the rear wheel, leaning with it: the world tips over.
        {
            var t = Ease((place - 34f) / (CycleTrack.Rollers - 35f));
            return new Shot(On(new Vector3(0.45f, float.Lerp(1.7f, 0.5f, t), _hub.Z + float.Lerp(2.2f, 1.1f, t))), On(new Vector3(0f, 0.55f, -1.5f)), UpOf(Ride.Carriage), 1f, 5f, 4f);
        }

        if (place < CycleTrack.Straight - 1f) // Side on, from far, always as high: the rollers are what moves it.
        {
            var level = Ride.Track.At(CycleTrack.Rollers).Position.Y + 0.75f;
            var side = Ride.Track.At(CycleTrack.Rollers).Right;
            return new Shot((middle + (side * 11f)) with { Y = level + 0.3f }, middle with { Y = level }, Vector3.UnitY, 0.3f, 6f, 6f);
        }

        if (place < CycleTrack.Loop - 1.5f) // Along the chain, from the cranks to the rear wheel; the rest a ghost.
        {
            var t = Ease((place - CycleTrack.Straight + 1f) / (CycleTrack.Loop - CycleTrack.Straight - 0.5f));
            var at = Vector3.Lerp(_crank, _hub, t);
            shown.Kinds = Power;
            shown.Ghost = 0.3f;
            Lights = 0f;
            return new Shot(On(at + new Vector3(float.Lerp(0.55f, 0.85f, t), float.Lerp(0.05f, 0.3f, t), float.Lerp(-0.45f, 0.55f, t))), On(at), Vector3.UnitY, 0.85f, 5f, 5f);
        }

        if (place < OnboardTo) // Over the bar: the track rolls up in front of it, all the way over.
        {
            return new Shot(On(_bar + new Vector3(0f, 0.42f, 0.7f)), On(_bar + new Vector3(0f, 0.02f, -1.6f)), UpOf(Ride.Carriage), 1.15f, 17f, 3f);
        }

        if (place < CycleTrack.LoopEnd + 1f) // The whole loop, from the side: at the top, upside down, it opens up.
        {
            var t = (place - OnboardTo) / (CycleTrack.LoopEnd + 1f - OnboardTo);
            var bottom = Ride.Track.At(CycleTrack.Loop);
            var top = Ride.Track.At((CycleTrack.Loop + CycleTrack.LoopEnd) * 0.5f).Position;
            var heart = Vector3.Lerp(bottom.Position with { X = top.X, Z = top.Z }, top, 0.5f);
            var over = (place - ((CycleTrack.Loop + CycleTrack.LoopEnd) * 0.5f)) / 5f;
            shown.Explode = 0.8f * Ease(1.6f * (1f - MathF.Abs(over)));
            var (sin, cos) = MathF.SinCos(float.Lerp(-0.75f, 0.7f, t));
            var eye = heart + (((bottom.Right * cos) + (bottom.Forward * sin)) * float.Lerp(8.5f, 5.5f, Ease(t * 1.4f)));
            return new Shot(eye - new Vector3(0f, 1.2f, 0f), Vector3.Lerp(heart, middle, 0.75f), Tilted(-0.1f), 0.85f, 14f, 16f);
        }

        if (place < CycleTrack.Wheelie) // Half a turn round it as it flies.
        {
            var approach = Ease((place - CycleTrack.LoopEnd - 1f) / (CycleTrack.Lip - CycleTrack.LoopEnd - 1f));
            var after = Ease((place - CycleTrack.Landing) / (CycleTrack.Wheelie - CycleTrack.Landing));
            var yaw = 0.35f + (0.55f * approach) + (2f * Ease(Ride.Flight)) + (0.3f * after);
            return new Shot(middle + Around(yaw, float.Lerp(0.2f, -0.28f, approach) + (0.45f * after), 3f + (0.7f * MathF.Sin(Ride.Flight * MathF.PI))), middle, Tilted(MathF.Sin(Ride.Flight * MathF.PI) * 0.15f), 0.9f, 13f, 9f);
        }

        if (place < CycleTrack.Finale) // Beside the rear wheel, on the ground: the front one goes up.
        {
            var t = Ease((place - CycleTrack.Wheelie) / (CycleTrack.Finale - CycleTrack.Wheelie));
            var eye = On(_hub + new Vector3(float.Lerp(-1.1f, -0.7f, t), 0.05f, float.Lerp(1.2f, 0.75f, t)));
            return new Shot(eye, On(new Vector3(0f, 0.85f, -0.25f)), Tilted(0.08f), 1.05f, 6f, 4f);
        }

        // It comes at a camera left on the track, falls apart, and its wheels go by, one on each side.
        var end = Ride.Track.At(CycleTrack.Length + 2.6f);
        var last = Ride.Track.At(MathF.Min(place + 0.5f, CycleTrack.Length));
        return new Shot(end.Position + (end.Up * CameraRise * 1.3f), last.Position + (last.Up * 0.6f), Vector3.UnitY, 0.8f, 12f, 8f);
    }

    /// <summary>A point of the bicycle, out of its tricks.</summary>
    private Vector3 On(Vector3 point) => Vector3.Transform(point, Ride.Carriage);

    /// <summary>From its middle to an eye: <paramref name="yaw"/> 0 behind, half a turn ahead, <paramref name="up"/> over the horizon.</summary>
    private Vector3 Around(float yaw, float up, float distance)
    {
        var ahead = Vector3.Normalize(Vector3.TransformNormal(-Vector3.UnitZ, Ride.Carriage) with { Y = 0f });
        var right = Vector3.Cross(ahead, Vector3.UnitY);
        var (sin, cos) = MathF.SinCos(yaw);
        var (sinUp, cosUp) = MathF.SinCos(up);
        return ((((right * sin) - (ahead * cos)) * cosUp) + (Vector3.UnitY * sinUp)) * distance;
    }

    /// <summary>The camera's up, a little to a side of the bicycle.</summary>
    private Vector3 Tilted(float roll) => Vector3.UnitY + (Vector3.TransformNormal(Vector3.UnitX, Ride.Carriage) * MathF.Tan(roll));

    private static Vector3 UpOf(in Matrix4x4 body) => new(body.M21, body.M22, body.M23);

    /// <summary>Lamps being switched on: off at 0, steady from 1.</summary>
    private static float Flicker(float t) => t <= 0f ? 0f : t >= 1f ? 1f : MathF.Sin(t * 43f) + MathF.Sin(t * 17f) > 0.6f - (1.8f * t) ? 1f : 0.08f;

    private static float Ease(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return t * t * (3f - (2f * t));
    }

    /// <param name="Ahead">How much of the ribbon is in place ahead of the bicycle, m...</param>
    /// <param name="Behind">...and behind it.</param>
    private readonly record struct Shot(Vector3 Eye, Vector3 Target, Vector3 Up, float Fov, float Ahead, float Behind);
}
