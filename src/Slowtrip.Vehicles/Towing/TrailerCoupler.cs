using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Slowtrip.Physics;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.Vehicles.Towing;

/// <summary>
/// Attaches trailers to hitches: finds the one within reach, brings its coupler to the hitch over a moment, then joins
/// them (see <see cref="PhysicsJoint"/>). One at a time. Costs nothing while idle; only attaching and detaching allocate.
/// </summary>
public sealed class TrailerCoupler
{
    /// <summary>Between the hitch and the coupler, along the ground, m.</summary>
    public const float Reach = 0.6f;

    /// <summary>The same up or down, m.</summary>
    public const float HeightReach = 0.4f;

    /// <summary>Fastest the vehicle may go to attach or detach a trailer, m/s: at a stop.</summary>
    public const float StoppedSpeed = 0.3f;

    private const float LeastAlignment = 0.5f; // Cosine of the angle between the two: 60°.
    private const float GlideTime = 0.7f; // s to bring the coupler to the hitch...
    private const float InsistTime = 0.4f; // ...and more, if something is in the way, before giving up.
    private const float Joined = 0.02f; // m between them that a joint closes unseen.

    private Vehicle? _leaving; // Its trailer puts its legs down, then is let go.
    private float _legsWay; // m they have to go...
    private float _legsDone; // ...and the share done.
    private Vehicle? _tow;
    private Vehicle? _trailer;
    private HitchDefinition? _hitch;
    private float _time;
    private float _shiftFrom; // The drawbar's, when it started.

    /// <summary>A trailer is on its way to the hitch of this vehicle.</summary>
    public bool IsAttaching(Vehicle tow) => _tow == tow;

    /// <summary>How far attaching or detaching the trailer of this vehicle has got, 0..1; 0 when it does neither.</summary>
    public float Progress(Vehicle tow) => _tow == tow ? MathF.Min(_time / GlideTime, 1f) : _leaving == tow ? _legsDone : 0f;

    /// <summary>This vehicle is about to let its trailer go.</summary>
    public bool IsDetaching(Vehicle tow) => _leaving == tow;

    /// <summary>The nearest trailer that <paramref name="tow"/> can attach where it stands; null when there is none.</summary>
    public Vehicle? FindTrailer(Vehicle tow, ReadOnlySpan<Vehicle> trailers) => IsStopped(tow) ? FindNearby(tow, trailers) : null;

    /// <summary>The trailer <paramref name="tow"/> could attach if it stopped here; null when there is none.</summary>
    public Vehicle? FindNearby(Vehicle tow, ReadOnlySpan<Vehicle> trailers) => _tow == null && IsFree(tow) ? Find(tow, trailers, underGoods: false, out _) : null;

    /// <summary>The nearest trailer that only the goods in the bed of <paramref name="tow"/> keep from its hitch; null when there is none.</summary>
    public Vehicle? FindBlocked(Vehicle tow, ReadOnlySpan<Vehicle> trailers) => _tow == null && IsFree(tow) ? Find(tow, trailers, underGoods: true, out _) : null;

    /// <summary>
    /// The nearest trailer <paramref name="tow"/> has backed up to with no hitch for it, from as far as one it could attach;
    /// null when there is none. A tractor too high to go under a semi-trailer counts from where they meet.
    /// </summary>
    public Vehicle? FindIncompatible(Vehicle tow, ReadOnlySpan<Vehicle> trailers)
    {
        if (_tow != null || !IsFree(tow))
        {
            return null;
        }

        Vehicle? best = null;
        var nearest = Reach;
        var ahead = Vector3.Transform(-Vector3.UnitZ, tow.Body.Rotation);
        var hitches = tow.Definition.Hitches;
        foreach (var trailer in trailers)
        {
            if (!IsLoose(trailer, ahead, out var definition) || IsTaken(hitches, definition.Coupling))
            {
                continue;
            }

            var coupler = trailer.Body.Position + Vector3.Transform(trailer.Coupler, trailer.Body.Rotation);
            foreach (var hitch in hitches)
            {
                var gap = coupler - HitchPoint(tow, hitch, definition.Coupling);
                var apart = (gap with { Y = 0f }).Length() - Overlap(tow.Definition, hitch, trailer.Definition);
                if (apart <= nearest)
                {
                    nearest = apart;
                    best = trailer;
                }
            }
        }

        return best;
    }

    /// <summary>Whether <paramref name="tow"/> can let its trailer go: at a stop.</summary>
    public bool CanDetach(Vehicle tow) => _leaving != tow && tow.Trailer != null && !tow.Dropping && tow.StrappedTo == null && IsStopped(tow);

    /// <summary>Starts to attach the trailer in reach (see <see cref="FindTrailer"/>). False when there is none.</summary>
    public bool Attach(Vehicle tow, ReadOnlySpan<Vehicle> trailers)
    {
        if (_tow != null || !IsFree(tow) || !IsStopped(tow) || Find(tow, trailers, underGoods: false, out var hitch) is not { } trailer)
        {
            return false;
        }

        _tow = tow;
        _trailer = trailer;
        _hitch = hitch;
        _time = 0f;
        _shiftFrom = trailer.DrawbarShift;
        tow.Receiving = trailer.Definition.Trailer!.Coupling;
        trailer.Gliding = true;
        return true;
    }

    /// <summary>Starts to let the trailer go: its legs go down first. False when it cannot be (see <see cref="CanDetach"/>).</summary>
    public bool Detach(Vehicle tow)
    {
        if (!CanDetach(tow) || _leaving != null)
        {
            return false;
        }

        _leaving = tow;
        _legsWay = _legsDone = 0f;
        tow.Trailer!.LoweringLegs = true;
        tow.Trailer.Body.Wake();
        return true;
    }

    /// <summary>Gives up attaching or detaching: a trailer on its way goes down on its legs where it is, one still attached stays so.</summary>
    public void Cancel(PhysicsWorld world)
    {
        if (_leaving?.Trailer is { } held)
        {
            held.LoweringLegs = false;
        }

        _leaving = null;
        if (_trailer is { } trailer)
        {
            trailer.Gliding = false;
            trailer.PutLegsDown(world);
            _tow!.Receiving = null;
        }

        Forget();
    }

    /// <summary>To call every step, before the vehicles' own.</summary>
    public void Step(PhysicsWorld world, float dt)
    {
        StepLeaving(world);
        if (_tow is not { } tow || _trailer is not { } trailer)
        {
            return;
        }

        var body = trailer.Body;
        var definition = trailer.Definition.Trailer!;
        var origin = body.Position;
        var hitch = HitchPoint(tow, _hitch!, definition.Coupling);
        trailer.DrawbarShift = float.Lerp(_shiftFrom, definition.DrawbarShift(_hitch!.Height), Ease(MathF.Min((_time + dt) / GlideTime, 1f)));
        var arm = Vector3.Transform(trailer.Coupler, body.Rotation);
        var gap = Vector3.Distance(origin + arm, hitch);
        if (_time >= GlideTime && gap < Joined)
        {
            trailer.Gliding = false;
            body.SetVelocity(Vector3.Zero, Vector3.Zero);
            tow.Attach(trailer, _hitch!, world);
            Forget();
            return;
        }

        if (_time > GlideTime + InsistTime || tow.Body.LinearVelocity.Length() > 4f * StoppedSpeed)
        {
            Cancel(world);
            return;
        }

        // It turns about its axles to point at the hitch, and rolls the rest of the way. Slow at both ends.
        var share = _time + dt >= GlideTime ? 1f : (Ease((_time + dt) / GlideTime) - Ease(_time / GlideTime)) / (1f - Ease(_time / GlideTime));
        var from = Vector3.Normalize(arm);
        var to = Vector3.Normalize(hitch - origin);
        var axis = Vector3.Cross(from, to);
        var sin = axis.Length();
        var angle = MathF.Atan2(sin, Vector3.Dot(from, to));
        axis = sin > 1e-6f ? axis / sin : Vector3.UnitY;
        var shift = (hitch - (to * arm.Length()) - origin) * share;
        var center = body.CenterOfMass - origin;
        var turned = Vector3.Transform(center, Quaternion.CreateFromAxisAngle(axis, angle * share));
        body.SetVelocity((shift + turned - center) / dt, axis * (angle * share / dt));
        _time += dt;
    }

    /// <summary>
    /// Where the trailer of <paramref name="tow"/> goes for a vehicle put level at <paramref name="position"/>: straight behind,
    /// tilted along the ground. <paramref name="position"/> is raised if the trailer could not stay <paramref name="lift"/> over it otherwise.
    /// </summary>
    public static void PlaceBehind(Vehicle tow, ref Vector3 position, Quaternion rotation, Func<float, float, float> groundHeight, float lift, out Vector3 trailerPosition, out Quaternion trailerRotation)
    {
        const float MostTilt = 12f * (MathF.PI / 180f);
        var definition = tow.Trailer!.Definition.Trailer!;
        var coupler = tow.Trailer!.Coupler;
        var hitch = position + Vector3.Transform(tow.HitchInUse!.PositionFor(definition.Coupling), rotation);
        var behind = hitch - Vector3.Transform(coupler with { Y = 0f }, rotation);
        var floor = groundHeight(behind.X, behind.Z) + lift;
        var tilt = Math.Clamp(MathF.Asin(Math.Clamp((hitch.Y - floor - coupler.Y) / definition.CouplerForward, -1f, 1f)), -MostTilt, MostTilt);
        trailerRotation = rotation * Quaternion.CreateFromAxisAngle(Vector3.UnitX, tilt);
        trailerPosition = hitch - Vector3.Transform(coupler, trailerRotation);
        var missing = MathF.Max(floor - trailerPosition.Y, 0f);
        position.Y += missing;
        trailerPosition.Y += missing;
    }

    private void StepLeaving(PhysicsWorld world)
    {
        if (_leaving is not { } tow)
        {
            return;
        }

        if (tow.Trailer is { } trailer && IsStopped(tow))
        {
            var left = trailer.LegsLeft(world);
            _legsWay = MathF.Max(_legsWay, left);
            if (left > 0f)
            {
                _legsDone = 1f - (left / _legsWay);
                return;
            }

            tow.Detach(world);
        }
        else if (tow.Trailer != null)
        {
            tow.Trailer.LoweringLegs = false; // It drove off: they go up again.
        }

        _leaving = null;
    }

    private void Forget() => (_tow, _trailer, _hitch) = (null, null, null);

    private static bool IsFree(Vehicle tow) => tow.Trailer == null && tow.Definition.Hitches.Length > 0 && !tow.Dropping && tow.StrappedTo == null;

    private static bool IsStopped(Vehicle tow) => tow.Body.LinearVelocity.LengthSquared() < StoppedSpeed * StoppedSpeed;

    private static Vector3 HitchPoint(Vehicle tow, HitchDefinition hitch, CouplingKind coupling) =>
        tow.Body.Position + Vector3.Transform(hitch.PositionFor(coupling), tow.Body.Rotation);

    /// <summary>How far from the hitch the coupler is, at least, when one cannot go under the other; 0 when it can.</summary>
    private static float Overlap(VehicleDefinition tow, HitchDefinition hitch, VehicleDefinition trailer)
    {
        var last = tow.Axles[^1];
        var bare = tow.Chassis.BareFrame > 0f; // The wheels stand higher than the frame.
        var height = bare ? 2f * last.Wheel.Radius : tow.Chassis.BeltHeight;
        if (trailer.Trailer!.Coupling.HasDrawbar() || height < trailer.NoseBottom)
        {
            return 0f;
        }

        var chassis = trailer.Chassis;
        var nose = chassis.BodyForward + (chassis.Length * 0.5f) - trailer.Trailer.CouplerForward;
        var rear = bare ? last.Forward - last.Wheel.Radius : tow.Chassis.BodyForward - (tow.Chassis.Length * 0.5f);
        return MathF.Max(nose, 0f) + MathF.Max(hitch.Forward - rear, 0f);
    }

    private static bool IsTaken(HitchDefinition[] hitches, CouplingKind coupling)
    {
        foreach (var hitch in hitches)
        {
            if (hitch.Kind.Accepts(coupling))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Free to be attached, and about in line behind a vehicle heading <paramref name="ahead"/>.</summary>
    private static bool IsLoose(Vehicle trailer, Vector3 ahead, [NotNullWhen(true)] out TrailerDefinition? definition)
    {
        definition = trailer.Definition.Trailer;
        return definition != null && trailer.TowedBy == null && !trailer.Dropping && trailer.StrappedTo == null
            && Vector3.Dot(ahead, Vector3.Transform(-Vector3.UnitZ, trailer.Body.Rotation)) >= LeastAlignment;
    }

    /// <param name="underGoods">Of the hitches that goods are in the way of, or of the others.</param>
    private static Vehicle? Find(Vehicle tow, ReadOnlySpan<Vehicle> trailers, bool underGoods, out HitchDefinition? hitch)
    {
        Vehicle? best = null;
        hitch = null;
        var nearest = Reach * Reach;
        var ahead = Vector3.Transform(-Vector3.UnitZ, tow.Body.Rotation);
        foreach (var trailer in trailers)
        {
            if (!IsLoose(trailer, ahead, out var definition))
            {
                continue;
            }

            var coupler = trailer.Body.Position + Vector3.Transform(trailer.Coupler, trailer.Body.Rotation);
            foreach (var candidate in tow.Definition.Hitches)
            {
                if (!candidate.Kind.Accepts(definition.Coupling) || tow.GoodsOver(candidate) != underGoods)
                {
                    continue;
                }

                var gap = coupler - HitchPoint(tow, candidate, definition.Coupling);
                var distance = (gap with { Y = 0f }).LengthSquared();
                if (MathF.Abs(gap.Y) <= HeightReach && distance <= nearest)
                {
                    nearest = distance;
                    best = trailer;
                    hitch = candidate;
                }
            }
        }

        return best;
    }

    private static float Ease(float x) => x * x * (3f - (2f * x));
}
