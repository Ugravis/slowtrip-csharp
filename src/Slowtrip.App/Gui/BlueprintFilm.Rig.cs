using System.Numerics;
using Slowtrip.Vehicles.Display;

namespace Slowtrip.App.Gui;

/// <summary>
/// The shots of a vehicle with its trailer. Whatever their lengths, the wide ones step back just enough for what they are about: both, or the
/// trailer alone when the rest is only there for it. They follow each body where it is, as the two do not go over the ground together.
/// </summary>
internal sealed partial class BlueprintFilm
{
    private const float HitchShot = GatherTime + 0.4f; // s.
    private const float TowInFrame = 0.45f; // Share of a pale vehicle kept in the picture ahead of its trailer.
    private const float LoadInFrame = 4.5f; // m behind the trailer kept in the picture while something is loaded: its ramps.
    private const float Beside = 57f; // Units of the track: the shot at the foot of the ramp.

    private Vector2 _frame; // Free part of the window, in heights of the window.

    /// <summary>An upright box, in the space of the vehicle driven.</summary>
    private readonly record struct Box(Vector3 Min, Vector3 Max)
    {
        public Vector3 Middle => (Min + Max) * 0.5f;

        public Vector3 Size => Max - Min;

        public Box With(in Box other) => new(Vector3.Min(Min, other.Min), Vector3.Max(Max, other.Max));

        /// <summary>Around a vehicle or a trailer where it is now, as large as it gets taken apart.</summary>
        public static Box Of(RideBody body, float explode = 0f)
        {
            var size = BlueprintStage.Size(body.Blueprint.Size, explode);
            var middle = Vector3.Transform(body.Blueprint.Middle, body.Body);
            var half = new Vector3(size.X, 0f, size.Z) * 0.5f;
            return new Box(middle - half, middle + half + new Vector3(0f, size.Y, 0f));
        }
    }

    private void ShootRig(BlueprintRide ride, ref BlueprintOptions shown, out Vector3 eye, out Vector3 target, out float roll, out float fov)
    {
        var towed = _blueprint == _rig!.Trailer; // The star is the trailer.
        var star = towed ? ride.Towed! : ride.Driven;
        var box = Box.Of(star);
        var frame = Framed(ride, 0f);
        var place = ride.Place;
        var scale = ride.Track.Scale;
        var close = MathF.Min(box.Size.Z, 7f); // Close to it, a long one is no farther than a short one.
        (roll, fov) = (0f, 0.7f);
        Lights = 0f;
        if (ride.Time < ride.Departure)
        {
            Lights = Flicker((ride.Time - 2.6f) / 0.8f);
            ShootHitching(ride, frame, out eye, out target, out fov);
            return;
        }

        if (ride.Laps == 0)
        {
            var spot = RideTrack.Lip + 3f; // Of the camera beside the ramp.
            var gone = Math.Clamp(spot + (frame.Max.Z / scale) + 1f, ride.Landing + 2.5f, 92f); // Its tail has passed.
            if (place < 28f) // Round and down.
            {
                var t = Ease(place / 28f);
                Lights = 1f - t;
                eye = Fit(frame, Around(float.Lerp(0.9f, 2.5f, t), float.Lerp(0.5f, 0.16f, t), 1f), fov, out target);
            }
            else if (place < 40f) // Behind a wheel, on the moguls.
            {
                var wheel = Vector3.Transform(star.Blueprint.Wheels[0].Center, star.Body);
                var t = (place - 28f) / 12f;
                eye = wheel + new Vector3(-box.Size.X * 0.6f, wheel.Y * 0.1f, close * float.Lerp(0.36f, 0.22f, t));
                target = wheel + new Vector3(box.Size.X * 0.12f, 0f, -close * 0.02f);
                fov = 0.95f;
                roll = -0.06f;
            }
            else if (place < Beside) // Under the ground, from one end to the other.
            {
                var t = Ease((place - 40f) / (Beside - 40f));
                var z = float.Lerp(box.Min.Z + (box.Size.Z * 0.08f), box.Max.Z - (box.Size.Z * 0.08f), t);
                target = new Vector3(0f, box.Min.Y + 0.6f, z);
                eye = target + new Vector3(MathF.Sin(t * MathF.Tau) * box.Size.X * 0.6f, -MathF.Max(box.Size.X * 1.25f, 2.6f), 0.9f);
                fov = 0.95f;
                shown.Kinds = towed ? Chassis | Towing : Chassis;
                shown.Ghost = 0.4f;
                _free = true;
            }
            else if (place < gone) // On the ground beside the ramp: it goes by.
            {
                var z = -(spot - place) * scale;
                var x = -((box.Size.X * 0.5f) + MathF.Max(1.6f, frame.Size.Z * 0.16f));
                eye = new Vector3(x, ride.GroundAt(x, z) + 0.5f, z);
                target = frame.Middle with { Z = Math.Clamp(z, frame.Min.Z + (frame.Size.Z * 0.3f), frame.Max.Z - (frame.Size.Z * 0.3f)) }; // Whatever is level with it.
                fov = 1.15f;
                Lights = 1f;
            }
            else // From above, going round and away.
            {
                var t = Ease((place - gone) / (RideTrack.Lap - gone));
                roll = (1f - t) * 0.2f;
                eye = Fit(frame, Around(float.Lerp(0.5f, 2.6f, t), float.Lerp(1.3f, 0.5f, t), 1f), fov, out target);
            }

            return;
        }

        var landed = ride.Landing + 4f;
        if (place < 30f && star.Blueprint.Definition.Interior is { } room) // In by its open doors, and along the room.
        {
            var t = Ease(place / 30f);
            var floor = room.Floor + EyeHeight;
            eye = Vector3.Transform(new Vector3(MathF.Sin(t * MathF.Tau) * room.HalfWidth * 0.25f, floor, float.Lerp(-room.Rear + 3.2f, -room.Front + 0.5f, t)), star.Body);
            target = eye + new Vector3(MathF.Sin(t * MathF.PI) * 0.35f, -0.18f, -1f);
            fov = 1.15f;
        }
        else if (place < 20f) // Through it, from its front to its tail.
        {
            var t = place / 20f;
            var low = towed ? 0.45f * box.Size.Y : _blueprint!.Layout.Engine.Center.Y;
            eye = new Vector3(MathF.Sin(t * MathF.PI) * box.Size.X * 0.12f, box.Min.Y + float.Lerp(low, box.Size.Y * 0.62f, t), float.Lerp(box.Min.Z - (close * 0.55f), box.Max.Z - (close * 0.4f), t));
            target = eye + new Vector3(0f, -0.04f, 1f);
            fov = 1.25f;
            roll = MathF.Sin(t * MathF.PI) * 0.25f;
        }
        else if (place < 30f) // Head on, from far: the axles cross.
        {
            fov = 0.24f;
            eye = Fit(frame, new Vector3(0.06f, 0.035f, -1f), fov, out target, float.Lerp(0.75f, 0.9f, (place - 20f) / 10f));
            Lights = 1f;
        }
        else if (place < 43f && !towed) // Over the driver's shoulder.
        {
            var driver = _blueprint!.Definition.Driver;
            var t = Ease((place - 30f) / 13f);
            eye = Vector3.Transform(driver.EyePosition + new Vector3(float.Lerp(0.5f, 0.3f, t), float.Lerp(0.2f, 0.08f, t), float.Lerp(0.75f, 0.45f, t)), ride.Body);
            target = Vector3.Transform(SteeringGrip.WheelToVehicle(driver).Translation + new Vector3(0.05f, 0.02f, 0f), ride.Body);
            fov = 0.95f;
        }
        else if (place < 43f) // Beside the hitch, as it turns about it.
        {
            var t = Ease((place - 30f) / 13f);
            target = Vector3.Transform(_rig.HitchPoint, ride.Body);
            eye = target + new Vector3(-MathF.Max(frame.Size.X * float.Lerp(1.2f, 0.95f, t), 2f), float.Lerp(0.8f, 0.45f, t), float.Lerp(1.5f, -0.8f, t));
            fov = 0.85f;
        }
        else if (place < 58f) // Along it to its last axle, the rest a ghost.
        {
            var t = Ease((place - 43f) / 15f);
            var from = towed ? Vector3.Transform(_rig.Coupler, star.Body) : Vector3.Transform(_blueprint!.Layout.Engine.Center, star.Body);
            var last = Vector3.Transform(star.Blueprint.Wheels[^1].Center, star.Body) with { X = 0f };
            target = Vector3.Lerp(from, last, t);
            eye = target + Around(float.Lerp(3.9f, 5.6f, t), 0.45f, MathF.Max(box.Size.X * 1.9f, 3.6f));
            shown.Kinds = towed ? Chassis | Towing : Chassis;
            shown.Ghost = 0.22f;
        }
        else if (place < landed) // Half a turn round it in the air, in slow motion, as it comes apart.
        {
            var flight = ride.Flight;
            shown.Explode = 0.75f * Ease((flight - 0.04f) / 0.38f) * (1f - Ease((flight - 0.58f) / 0.36f));
            var approach = Math.Clamp((place - 58f) / (ride.TakeOff - 58f), 0f, 1f);
            eye = Fit(Framed(ride, shown.Explode), Around(2.2f + (approach * 0.5f) + (Ease(flight) * 1.6f), float.Lerp(0.12f, 0.26f, flight), 1f), fov, out target);
        }
        else if (place < 98f) // Side on, from far.
        {
            var t = (place - landed) / (98f - landed);
            fov = 0.27f;
            eye = Fit(frame, Vector3.Normalize(new Vector3(-1f, 0.07f, float.Lerp(-0.2f, 0.2f, t))), fov, out target);
        }
        else // Behind it, until the wind takes it.
        {
            var t = (place - 98f) / (RideTrack.Lap - 98f);
            eye = Fit(frame, Around(float.Lerp(-0.55f, -0.2f, t), float.Lerp(0.12f, 0.3f, t), 1f), fov, out target, float.Lerp(0.92f, 0.6f, t));
            Lights = 1f;
        }
    }

    /// <summary>Before the first lap: both come together, one backs up, the hitch closes, the legs go up; then the load drives up the ramps.</summary>
    private void ShootHitching(BlueprintRide ride, in Box frame, out Vector3 eye, out Vector3 target, out float fov)
    {
        var time = ride.Time;
        if (time < HitchShot) // Both, from the side.
        {
            var t = Ease(time / HitchShot);
            fov = 0.7f;
            eye = Fit(frame, Around(float.Lerp(0.3f, 1.2f, t), float.Lerp(0.6f, 0.25f, t), 1f), fov, out target, float.Lerp(0.7f, 0.92f, t));
        }
        else if (time < BlueprintRide.Loading) // Beside the coupler, which stands still: what tows it comes into the picture. Then the legs.
        {
            var coupler = Vector3.Transform(_rig!.Coupler, ride.Towed!.Body);
            var legs = _rig.Trailer.Definition.Trailer!.Legs;
            var foot = Vector3.Transform(new Vector3(0f, legs.Top * 0.6f, -legs.Forward), ride.Towed.Body);
            var near = Ease((time - HitchShot) / (BlueprintRide.Coupling - HitchShot));
            var down = Ease((time - BlueprintRide.Coupling - 0.3f) / 0.9f);
            var away = float.Lerp(8f, MathF.Max(frame.Size.X * 1.5f, 3f), near);
            target = Vector3.Lerp(coupler - new Vector3(0f, 0f, 1.6f * (1f - near)), Vector3.Lerp(coupler, foot, 0.6f), down);
            eye = target + (Vector3.Normalize(new Vector3(-1f, 0.24f, float.Lerp(-0.25f, 0.35f, down))) * away);
            fov = 0.85f;
        }
        else // Off its tail.
        {
            var t = Ease((time - BlueprintRide.Loading) / (ride.Departure - BlueprintRide.Loading));
            fov = 0.75f;
            eye = Fit(frame, Around(float.Lerp(0.7f, 1.25f, t), 0.3f, 1f), fov, out target);
        }
    }

    /// <summary>What a wide shot has to show: both, or the trailer and a part of the pale vehicle ahead of it; and the load, on its way to its place.</summary>
    private Box Framed(BlueprintRide ride, float explode)
    {
        var box = Box.Of(ride.Towed!, explode);
        var tow = Box.Of(ride.Driven, explode);
        var apart = TowIsSecondary && ride.Time < HitchShot; // The trailer has the picture for itself until the other one comes.
        box = apart ? box
            : TowIsSecondary ? box.With(new Box(tow.Min with { Z = float.Lerp(tow.Max.Z, tow.Min.Z, TowInFrame) }, tow.Max))
            : box.With(tow);
        if (ride.Loaded is not { } loaded || ride.Time < BlueprintRide.Loading)
        {
            return box;
        }

        var load = Box.Of(loaded, explode); // It comes into the picture from behind.
        return box.With(load with { Max = load.Max with { Z = MathF.Min(load.Max.Z, box.Max.Z + LoadInFrame) }, Min = load.Min with { Z = MathF.Min(load.Min.Z, box.Max.Z) } });
    }

    /// <summary>The eye in a direction from the middle of a box, as close as the whole box shows in the free part of the window.</summary>
    /// <param name="from">From the middle to the eye.</param>
    /// <param name="fill">Share of that part it takes.</param>
    private Vector3 Fit(in Box box, Vector3 from, float fov, out Vector3 target, float fill = 0.92f)
    {
        target = box.Middle;
        from = Vector3.Normalize(from);
        var right = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, from));
        var up = Vector3.Cross(from, right);
        var tan = _frame * MathF.Tan(fov * 0.5f) * fill;
        var half = box.Size * 0.5f;
        var distance = 0f;
        for (var i = 0; i < 8; i++)
        {
            var corner = half * new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f);
            var needed = MathF.Max(MathF.Abs(Vector3.Dot(corner, right)) / tan.X, MathF.Abs(Vector3.Dot(corner, up)) / tan.Y);
            distance = MathF.Max(distance, needed + Vector3.Dot(corner, from));
        }

        _free = true; // Far off, the banks are higher than it is: seen through them.
        return target + (from * distance);
    }
}
