using System.Numerics;
using Slowtrip.Render.Holograms;
using Slowtrip.Vehicles.Display;

namespace Slowtrip.App.Gui;

/// <summary>
/// The film of a vehicle, in a loop of two laps of a <see cref="BlueprintRide"/>: it puts itself together on the move,
/// crosses moguls, jumps over the camera, winches itself up a hill if it can, then jumps again in slow motion while it
/// bursts into its parts, and is blown away at the end. With a trailer, it backs up to it and takes it first, and waits for what drives up its
/// ramps; the doors of a room open on the last lap, and the camera goes through it. Everything follows from the place on the track, so any moment can
/// be gone to at once. Allocates only when started.
/// </summary>
internal sealed class BlueprintFilm(Hologram ground, Hologram smoke)
{
    private const float GatherTime = 3.6f; // s.
    private const float ScatterFrom = 109f; // On the last lap, units of the track.
    private const float WaveSpeed = 26f; // Units per second.
    private const float WaveTime = 1.6f; // s.
    private const float ShakeTime = 0.7f; // s.
    private const float HillShots = 98f; // Cuts of the winching, on the first lap, units of the track.
    private const float CableShot = 103.2f;
    private const float AlongShot = 105.6f;
    private const float SideShot = 109f;
    private const float AnchorShot = 113.6f;
    private const float TipShot = 119f;
    private const float CrestShot = 129f;
    private const float SmokeEaseRate = 9f; // Per second.
    private const float GroundClearance = 0.22f; // m, of the camera.

    private const float LightsFrom = 23f; // On the first lap: they flicker on, once it is whole...
    private const float LightsTo = 27f;

    private const float SecondarySmoke = 0.35f; // Share, of a vehicle only there for its trailer.
    private const float EyeHeight = 1.35f; // m over the floor of a room.

    private static readonly ulong Towing = VehicleBlueprint.MaskOf(BlueprintPartKind.Frame) | VehicleBlueprint.MaskOf(BlueprintPartKind.Drawbar)
        | VehicleBlueprint.MaskOf(BlueprintPartKind.Coupler) | VehicleBlueprint.MaskOf(BlueprintPartKind.Hitch);

    private static readonly ulong Everything = VehicleBlueprint.AllKinds & ~VehicleBlueprint.MaskOf(BlueprintPartKind.CenterOfMass);
    private static readonly ulong Chassis = VehicleBlueprint.MaskOf(BlueprintLayer.Drivetrain) | VehicleBlueprint.MaskOf(BlueprintLayer.RunningGear)
        | VehicleBlueprint.MaskOf(BlueprintPartKind.Engine);

    private readonly HologramMesh _mesh = new();
    private VehicleBlueprint? _blueprint; // The star: the vehicle driven, or its trailer.
    private BlueprintRig? _rig;
    private VehicleBlueprint? _load;
    private BlueprintRide? _ride;
    private HologramMesh? _smokeMesh; // The same for every vehicle.
    private float _smokeShown; // Eased: with the exhaust, 0 to 1.

    /// <summary>It is on, paused or not.</summary>
    public bool Playing { get; private set; }

    public bool Paused { get; set; }

    /// <summary>Its time bar is held: it waits.</summary>
    public bool Held { get; set; }

    /// <summary>Since its start, s.</summary>
    public float Time => _ride?.Time ?? 0f;

    /// <summary>s.</summary>
    public float Duration => _ride?.Duration ?? 1f;

    /// <summary>How bright the lamps are now, 0 to 1.</summary>
    public float Lights { get; private set; }

    /// <summary>Null when it is not playing.</summary>
    public BlueprintRide? Ride => Playing ? _ride : null;

    /// <summary>What shows now, instead of the user's choices.</summary>
    public BlueprintOptions Options { get; private set; }

    /// <summary>What tows the star is pale, and so is its smoke.</summary>
    public bool TowIsSecondary { get; set; }

    /// <param name="rig">It is one of the two in it; null for a vehicle alone.</param>
    /// <param name="load">Driven up onto the trailer, null for none.</param>
    public void Start(VehicleBlueprint blueprint, BlueprintRig? rig = null, VehicleBlueprint? load = null)
    {
        if (_blueprint != blueprint || _rig != rig || _load != load)
        {
            (_blueprint, _rig, _load) = (blueprint, rig, load);
            _ride = rig != null ? new BlueprintRide(rig, load) : new BlueprintRide(blueprint);
            TrackHologram.Build(_ride, _mesh);
            ground.SetMesh(_mesh);
        }

        if (_smokeMesh == null)
        {
            SmokeHologram.Build(_smokeMesh = new HologramMesh());
            smoke.SetMesh(_smokeMesh);
        }

        Playing = ground.Visible = smoke.Visible = true;
        Paused = Held = false;
        _ride!.Restart();
    }

    public void Stop() => Playing = ground.Visible = smoke.Visible = false;

    /// <summary>Goes to a moment, s; clamped to the film.</summary>
    public void Seek(float time) => _ride!.Seek(time);

    /// <summary>One frame on: the ride, the ground and the camera.</summary>
    /// <param name="center">Of the free part of the window.</param>
    public void Update(float dt, HologramView view, Vector2 center, Vector2 window)
    {
        var ride = _ride!;
        if (!Paused && !Held)
        {
            if (ride.Laps >= 2)
            {
                ride.Restart();
            }

            ride.Advance(dt);
        }

        var gathered = ride.Laps == 0
            ? Math.Clamp(ride.Time / GatherTime, 0f, 1f)
            : ride.Laps == 1 ? 1f - Math.Clamp((ride.Place - ScatterFrom) / (RideTrack.Lap - ScatterFrom), 0f, 1f) : 0f;
        ride.Arrange(gathered);
        Shoot(ride, view, center, window);
        ref var frame = ref ground.Frame;
        frame.ViewProjection = view.ViewProjection;
        frame.EyeTime = new Vector4(view.Eye, ride.Time);
        frame.Source = new Vector4(ride.Anchor, 1f); // Pulses run down the cable to the winch.
        frame.Screen.Z = BlueprintStage.LineWidth;
        frame.Screen.W = float.MaxValue;
        var landed = MathF.Min(ride.SinceLanding, WaveTime);
        TrackHologram.Place(ride, ground.Parts, BlueprintColors.Floor * 1.5f, BlueprintColors.Of(BlueprintPartKind.Winch), landed * WaveSpeed, 1f - (landed / WaveTime));

        ride.PlaceSmoke(Options.Explode);
        var exhaust = (Options.Kinds & VehicleBlueprint.MaskOf(BlueprintPartKind.Exhaust)) != 0 ? 1f : Options.Ghost;
        exhaust *= TowIsSecondary ? SecondarySmoke : 1f;
        _smokeShown += (exhaust - _smokeShown) * (1f - MathF.Exp(-SmokeEaseRate * dt));
        smoke.Frame = frame;
        SmokeHologram.Place(ride.Smoke, view.Eye, BlueprintColors.Smoke, _smokeShown, smoke.Parts);
    }

    private void Shoot(BlueprintRide ride, HologramView view, Vector2 center, Vector2 window)
    {
        var shown = BlueprintOptions.Initial;
        shown.Running = true;
        shown.Turning = false;
        shown.Kinds = Everything;
        shown.FourWheel = ride.Driven.Blueprint.Definition.Driveline.FourWheelDrive;
        var towed = _rig != null && _blueprint == _rig.Trailer; // The star is the trailer.
        var star = towed ? Matrix4x4.CreateTranslation(_rig!.Placement.Translation with { Y = 0f }) : Matrix4x4.Identity;
        var starSize = _blueprint!.Size;
        var starMiddle = Vector3.Transform(_blueprint.Middle, star);
        var starNose = starMiddle.Z - (starSize.Z * 0.5f);
        var size = _rig?.Size ?? starSize; // With what it tows.
        var middle = (_rig?.Middle ?? _blueprint.Middle) + new Vector3(0f, size.Y * 0.45f, 0f);
        var nose = middle.Z - (size.Z * 0.5f);
        var place = ride.Place;
        var behind = _rig != null ? size.Z / ride.Track.Scale * 0.6f : 0f; // Units its tail takes longer over the ramp.
        var lift = new Vector3(0f, ride.Height, 0f); // The camera rides a cart: it follows the hills, not every bump.
        var (eye, target, roll, fov) = (middle, middle, 0f, 0.7f);
        var free = false; // May go under the ground.
        Lights = 0f;
        if (ride.Time < ride.Departure)
        {
            ShootHitching(ride, out eye, out target, out fov);
            Lights = Flicker((ride.Time - 2.6f) / 0.8f);
        }
        else if (ride.Laps == 0)
        {
            if (place < 28f) // The parts fly in and find their place; the camera comes round and down.
            {
                var t = Ease(place / 28f);
                eye = middle + Around(float.Lerp(-0.5f, 2.5f, t), float.Lerp(0.75f, 0.14f, t), size.Z * float.Lerp(2.3f, 1.35f, t));
                roll = _rig != null ? 0f : (1f - t) * 0.25f;
                Lights = Flicker((place - LightsFrom) / (LightsTo - LightsFrom));
            }
            else if (place < 40f) // Behind the front wheel, on the moguls.
            {
                var wheel = Vector3.Transform(_blueprint.Wheels[0].Center, star);
                var t = (place - 28f) / 12f;
                var along = MathF.Min(starSize.Z, 7f);
                eye = wheel + new Vector3(-starSize.X * 0.55f, wheel.Y * 0.25f, along * float.Lerp(0.34f, 0.2f, t));
                target = wheel + new Vector3(starSize.X * 0.12f, 0f, -along * 0.02f);
                fov = 0.95f;
                roll = -0.06f;
            }
            else if (place < 57f) // Under the ground, from the engine to the last axle.
            {
                var t = Ease((place - 40f) / 17f);
                var z = float.Lerp(starNose + (starSize.Z * 0.1f), starNose + (starSize.Z * 0.95f), t);
                eye = new Vector3(MathF.Sin(t * MathF.Tau) * size.X * 0.7f, -size.Y * 0.65f, z + (MathF.Min(starSize.Z, 7f) * 0.18f));
                target = new Vector3(0f, size.Y * 0.35f, z);
                fov = 0.95f;
                shown.Kinds = towed ? Chassis | Towing : Chassis;
                shown.Ghost = 0.4f;
                free = true;
            }
            else if (place < ride.Landing + 2.5f + behind) // On the track past the ramp: it flies over.
            {
                var spot = (RideTrack.Lip + ((ride.Landing - RideTrack.Lip) * 0.62f) - place) * ride.Track.Scale;
                eye = new Vector3(size.X * 0.3f, 0f, -spot);
                eye.Y = ride.GroundAt(eye.X, eye.Z) + (0.35f * ride.Driven.Blueprint.Wheels[0].Center.Y);
                target = starMiddle + new Vector3(0f, starSize.Y * 0.45f, 0f) + lift;
                fov = 1.05f;
                lift = Vector3.Zero;
                Lights = 1f;
            }
            else if (ride.Track.HasHill && place is >= HillShots and < CrestShot)
            {
                ShootWinch(ride, place, out eye, out target, out roll, out fov);
                lift = Vector3.Zero;
                if (place is >= CableShot and < AlongShot)
                {
                    shown.Kinds = VehicleBlueprint.MaskOf(BlueprintPartKind.Winch) | VehicleBlueprint.MaskOf(BlueprintPartKind.Headlamps);
                    shown.Ghost = 0.45f;
                }

                Lights = place < CableShot ? Flicker((place - HillShots) / 1.5f) : 1f;
            }
            else // From above, going round and away.
            {
                var (from, to) = !ride.Track.HasHill || place < HillShots ? (ride.Landing + 2.5f + behind, ride.Track.HasHill ? HillShots + 8f : RideTrack.Lap) : (CrestShot, ride.Track.FirstLap);
                var t = Ease((place - from) / (to - from));
                Lights = place >= CrestShot && ride.Track.HasHill ? 1f : 0f;
                eye = middle + Around(float.Lerp(0.2f, 2.8f, t), float.Lerp(1.5f, 0.6f, t), size.Z * float.Lerp(1.3f, 2.4f, t));
                roll = (1f - t) * 0.5f;
            }
        }
        else if (place < 30f && _blueprint.Definition.Interior is { } room) // In by its open doors, along the room and back.
        {
            var t = Ease(place / 30f);
            var floor = Vector3.Transform(new Vector3(0f, room.Floor + EyeHeight, 0f), star) + lift;
            var (front, rear) = (star.M43 - room.Front, star.M43 - room.Rear);
            eye = floor with { X = MathF.Sin(t * MathF.Tau) * room.HalfWidth * 0.25f, Z = float.Lerp(rear + 3.2f, front + 0.5f, t) };
            target = eye + new Vector3(MathF.Sin(t * MathF.PI) * 0.35f, -0.18f, -1f);
            lift = Vector3.Zero;
            fov = 1.15f;
        }
        else if (place < 20f) // Through it, from the grille to the tail.
        {
            var t = place / 20f;
            var low = towed ? starSize.Y * 0.45f : _blueprint.Layout.Engine.Center.Y;
            var z = float.Lerp(starNose - (starSize.Z * 0.55f), starNose + (starSize.Z * 0.92f), t);
            eye = new Vector3(MathF.Sin(t * MathF.PI) * starSize.X * 0.12f, float.Lerp(low, starSize.Y * 0.62f, t), z);
            target = eye + new Vector3(0f, -0.04f, 1f);
            fov = 1.25f;
            roll = MathF.Sin(t * MathF.PI) * 0.35f;
        }
        else if (place < 30f) // Head on, from far: the axles cross.
        {
            eye = middle + new Vector3(size.X * 0.25f, size.Y * 0.15f, -size.Z * float.Lerp(5.2f, 4.2f, (place - 20f) / 10f));
            fov = 0.24f;
            Lights = 1f;
        }
        else if (place < 43f && towed) // Beside the hitch, as it turns about it.
        {
            var hitch = Vector3.Transform(_rig!.HitchPoint, ride.Body);
            var t = Ease((place - 30f) / 13f);
            eye = hitch + new Vector3(-size.X * float.Lerp(1.1f, 0.75f, t), float.Lerp(0.5f, 0.25f, t), float.Lerp(1.6f, -0.4f, t));
            target = hitch;
            lift = Vector3.Zero;
            fov = 0.85f;
        }
        else if (place < 43f) // Over the driver's shoulder: the steering wheel works on the moguls.
        {
            var driver = _blueprint.Definition.Driver;
            var wheel = SteeringGrip.WheelToVehicle(driver).Translation;
            var t = Ease((place - 30f) / 13f);
            eye = Vector3.Transform(driver.EyePosition + new Vector3(float.Lerp(0.5f, 0.3f, t), float.Lerp(0.2f, 0.08f, t), float.Lerp(0.75f, 0.45f, t)), ride.Body);
            target = Vector3.Transform(wheel + new Vector3(0.05f, 0.02f, 0f), ride.Body);
            lift = Vector3.Zero;
            fov = 0.95f;
        }
        else if (place < 58f) // From the engine along the power to the wheels, the rest a ghost.
        {
            var t = Ease((place - 43f) / 15f);
            var from = towed ? _rig!.HitchPoint : _blueprint.Layout.Engine.Center;
            var last = Vector3.Transform(_blueprint.Wheels[^1].Center, star);
            target = Vector3.Lerp(from, last with { X = 0f }, t);
            eye = target + Around(float.Lerp(3.9f, 5.6f, t), 0.45f, starSize.Z * 0.62f);
            shown.Kinds = towed ? Chassis | Towing : Chassis;
            shown.Ghost = 0.22f;
        }
        else if (place < ride.Landing + 4f + behind) // Half a turn round it in the air, in slow motion, as it comes apart.
        {
            var flight = ride.Flight;
            shown.Explode = 0.75f * Ease((flight - 0.04f) / 0.38f) * (1f - Ease((flight - 0.58f) / 0.36f));
            var approach = Math.Clamp((place - 58f) / (ride.TakeOff - 58f), 0f, 1f);
            eye = middle + Around(2.2f + (approach * 0.5f) + (Ease(flight) * 2.9f), float.Lerp(0.1f, 0.24f, flight), size.Z * (1.45f + (0.55f * MathF.Sin(flight * MathF.PI))));
            target = middle + new Vector3(0f, size.Y * 0.7f * shown.Explode, 0f);
            roll = MathF.Sin(flight * MathF.PI) * -0.12f;
        }
        else if (place < 98f && _blueprint.Definition.Driveline.RearSteer != null) // From above: its rear axles steer against the front ones.
        {
            var t = Ease((place - ride.Landing) / (98f - ride.Landing));
            eye = middle + Around(float.Lerp(-0.5f, 0.4f, t), 1.25f, size.Z * 1.5f);
            shown.Kinds = Chassis;
            shown.Ghost = 0.3f;
        }
        else if (place < 98f) // Side on, from far.
        {
            eye = middle + new Vector3(-size.Z * 4.6f, size.Y * 0.35f, size.Z * float.Lerp(-0.9f, 0.9f, (place - ride.Landing) / (98f - ride.Landing)));
            fov = 0.27f;
            free = true; // Seen through the bank.
        }
        else // Low behind it, until the wind takes it, parts and all.
        {
            var t = (place - 98f) / (RideTrack.Lap - 98f);
            eye = middle + new Vector3(size.X * float.Lerp(0.9f, 0.2f, t), size.Y * float.Lerp(0f, 0.5f, t), size.Z * float.Lerp(1.15f, 1.9f, t));
            fov = 0.85f;
            Lights = 1f;
        }

        eye += lift;
        target += lift;
        var shake = MathF.Pow(1f - (MathF.Min(ride.SinceLanding, ShakeTime) / ShakeTime), 2f) * size.Y * 0.05f;
        eye += new Vector3(MathF.Sin(ride.Time * 71f), MathF.Sin(ride.Time * 89f), 0f) * shake;
        if (!free)
        {
            eye.Y = MathF.Max(eye.Y, ride.GroundAt(eye.X, eye.Z) + GroundClearance);
        }

        Options = shown;
        view.Shoot(eye, target, roll, fov, center, window);
    }

    /// <summary>With a trailer, before the first lap: both come together, it backs up, the hitch closes, the legs go up; then its load drives up the ramps.</summary>
    private void ShootHitching(BlueprintRide ride, out Vector3 eye, out Vector3 target, out float fov)
    {
        var size = _rig!.Size;
        var time = ride.Time;
        var hitch = Vector3.Transform(_rig.HitchPoint, ride.Body);
        var coupler = Vector3.Transform(_rig.Coupler, ride.Towed!.Body);
        if (time < GatherTime + 0.4f) // Both, from the side.
        {
            var t = Ease(time / (GatherTime + 0.4f));
            target = _rig.Middle + new Vector3(0f, size.Y * 0.45f, ride.Distance * 0.5f);
            eye = target + Around(float.Lerp(0.2f, 1.2f, t), float.Lerp(0.7f, 0.25f, t), (size.Z + ride.Distance) * float.Lerp(1.9f, 1.25f, t));
            fov = 0.7f;
        }
        else if (time < BlueprintRide.Loading) // Low beside the coupler, until the legs are up.
        {
            var t = Ease((time - GatherTime - 0.4f) / (BlueprintRide.Loading - GatherTime - 0.4f));
            target = Vector3.Lerp(coupler, hitch, 0.25f);
            eye = target + new Vector3(-size.X * float.Lerp(1.7f, 1.35f, t), float.Lerp(0.7f, 0.35f, t), float.Lerp(2.6f, 1.2f, t));
            fov = 0.9f;
        }
        else // Off its tail, as the load comes up the ramps.
        {
            var t = Ease((time - BlueprintRide.Loading) / (ride.Departure - BlueprintRide.Loading));
            var trailer = _rig.Trailer;
            target = Vector3.Transform(trailer.Middle + new Vector3(0f, size.Y * 0.35f, trailer.Size.Z * float.Lerp(0.5f, 0f, t)), ride.Towed.Body);
            eye = target + Around(float.Lerp(0.75f, 1.25f, t), 0.28f, trailer.Size.Z * 1.25f);
            fov = 0.8f;
        }
    }

    /// <summary>The hill: the cable shoots out to its anchor, the drum reels it in, the vehicle climbs, then tips over the crest.</summary>
    private void ShootWinch(BlueprintRide ride, float place, out Vector3 eye, out Vector3 target, out float roll, out float fov)
    {
        var size = _blueprint!.Size;
        var scale = ride.Track.Scale;
        var middle = Vector3.Transform(_blueprint.Middle + new Vector3(0f, size.Y * 0.45f, 0f), ride.Body);
        var drum = ride.CableStart;
        roll = 0f;
        if (place < CableShot) // Low behind it, before the wall.
        {
            var t = (place - HillShots) / (CableShot - HillShots);
            eye = middle + new Vector3(size.X * float.Lerp(1.5f, 1.1f, t), size.Y * -0.1f, size.Z * float.Lerp(1.35f, 1.1f, t));
            target = middle + new Vector3(0f, size.Y * 0.55f, -size.Z * 0.6f);
            roll = -0.08f;
            fov = 0.95f;
        }
        else if (place < AlongShot) // The drum, as the cable flies off.
        {
            var t = Ease((place - CableShot) / (AlongShot - CableShot));
            eye = drum + new Vector3(size.X * float.Lerp(0.36f, 0.22f, t), size.Y * float.Lerp(0.12f, 0.2f, t), -size.Z * float.Lerp(0.2f, 0.15f, t));
            target = drum;
            roll = 0.1f;
            fov = 0.75f;
        }
        else if (place < SideShot) // Down the taut cable, to the vehicle.
        {
            var t = Ease((place - AlongShot) / (SideShot - AlongShot));
            eye = Vector3.Lerp(ride.CableEnd, drum, float.Lerp(0.02f, 0.62f, t)) + new Vector3(0.22f * scale, 0.28f * scale, 0f);
            target = Vector3.Lerp(drum, middle, 0.4f);
            roll = -0.12f;
            fov = 0.7f;
        }
        else if (place < AnchorShot) // From the side, the slope steeper than it is.
        {
            var t = (place - SideShot) / (AnchorShot - SideShot);
            eye = middle + new Vector3(size.Z * float.Lerp(1.75f, 1.5f, t), size.Y * 0.05f, size.Z * float.Lerp(0.35f, -0.25f, t));
            target = middle + new Vector3(0f, 0f, -size.Z * 0.2f);
            roll = 0.14f;
            fov = 0.65f;
        }
        else if (place < TipShot) // Beside the anchor: it comes up, lamps first.
        {
            var t = Ease((place - AnchorShot) / (TipShot - AnchorShot));
            eye = ride.Anchor + (new Vector3(float.Lerp(1.3f, 1.6f, t), float.Lerp(0.7f, 1f, t), -6f) * scale);
            target = Vector3.Lerp(drum, middle, 0.5f);
            fov = float.Lerp(0.65f, 0.85f, t);
        }
        else // From the plateau: it tips over the crest and goes by.
        {
            var z = -(132f - place) * scale;
            var x = (size.X * 0.5f) + (0.9f * scale);
            eye = new Vector3(x, ride.GroundAt(x, z) + (0.3f * scale), z);
            target = middle;
            roll = 0.06f;
            fov = 0.8f;
        }
    }

    /// <summary>Lamps being switched on: off at 0, steady from 1.</summary>
    private static float Flicker(float t) => t <= 0f ? 0f : t >= 1f ? 1f : MathF.Sin(t * 43f) + MathF.Sin(t * 17f) > 0.6f - (1.8f * t) ? 1f : 0.08f;

    private static float Ease(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return t * t * (3f - (2f * t));
    }

    /// <summary>From a middle to an eye: <paramref name="yaw"/> 0 behind, half a turn ahead, <paramref name="up"/> over the horizon.</summary>
    private static Vector3 Around(float yaw, float up, float distance)
    {
        var (sin, cos) = MathF.SinCos(yaw);
        var (sinUp, cosUp) = MathF.SinCos(up);
        return new Vector3(-sin * cosUp, sinUp, cos * cosUp) * distance;
    }
}
