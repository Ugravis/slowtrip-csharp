using System.Numerics;
using Slowtrip.Physics;
using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.Vehicles.Simulation;

/// <summary>Towing a trailer, and being one: what each does for the other, and the legs a trailer stands on alone.</summary>
public sealed partial class Vehicle
{
    private const float LegSag = 0.012f; // m the legs give under their share of the weight.
    private const float LegFriction = 0.8f;
    private const float LegStrength = 4f; // Most a leg pushes, times its share of the weight.
    private const float LegReach = 0.5f; // m below level ground a leg reaches at most: one put down on a slope.
    private const float PlateSpeed = 0.5f; // m/s, looks only: the joint is at the hitch's own height.
    private const float LegSpeed = 0.7f; // m/s, up or down while it is attached: they carry nothing.
    private const float DrawbarSpeed = 0.25f; // m/s, looks only.
    private const float PostSpeed = 1f; // m/s, looks only.
    private const float PostRest = 0.2f; // m a gooseneck's post hangs under the neck while it waits: over the tailgate that comes under it.

    private readonly float[] _legFeet = new float[2]; // Left, right: height of the feet in vehicle space.
    private readonly HitchDefinition? _fifthWheel;
    private float _plateHeight; // The fifth wheel's.
    private float _postFoot;
    private PhysicsJoint? _joint; // Shared by the vehicle and its trailer.

    public bool IsTrailer => Definition.Trailer != null;

    /// <summary>The trailer attached to it, null when none is.</summary>
    public Vehicle? Trailer { get; private set; }

    /// <summary>The vehicle a trailer is attached to, null when it stands alone.</summary>
    public Vehicle? TowedBy { get; private set; }

    /// <summary>The hitch its <see cref="Trailer"/> is on.</summary>
    public HitchDefinition? HitchInUse { get; private set; }

    /// <summary>Where a trailer turns about, in vehicle space: its drawbar goes up or down for the hitch it was last attached to.</summary>
    public Vector3 Coupler => Definition.Trailer!.Coupler + new Vector3(0f, DrawbarShift, 0f);

    internal float DrawbarShift { get; set; }

    /// <summary>What its hitch is getting ready for, or holds; null while it waits.</summary>
    internal CouplingKind? Receiving { get; set; }

    /// <summary>A gooseneck is in its bed, or on its way there: no room for goods.</summary>
    public bool BedTaken => Receiving == CouplingKind.Gooseneck;

    /// <summary>Goods in its bed are in the way of that hitch.</summary>
    internal bool GoodsOver(HitchDefinition hitch) => hitch.Kind == HitchKind.Gooseneck && Cargo.Contents.Units > 0;

    /// <summary>Height in vehicle space of the lower end of a gooseneck's post: on the ball, or raised while it stands alone.</summary>
    public float PostFoot => _postFoot;

    private float PostRaised => Definition is { Trailer.Coupling: CouplingKind.Gooseneck, Chassis.Neck: { } neck } ? neck.Bottom - PostRest : 0f;

    /// <summary>Height of a hitch now: a fifth wheel waits a little lower, and moves.</summary>
    public float HitchHeight(HitchDefinition hitch) => ReferenceEquals(hitch, _fifthWheel) ? _plateHeight : hitch.Height;

    /// <summary>With its trailer, kg.</summary>
    public float TotalMass => Mass + (Trailer?.Mass ?? 0f);

    /// <summary>Being brought to a hitch: nothing holds it but what moves it.</summary>
    internal bool Gliding { get; set; }

    /// <summary>Its legs go down while it is still attached: about to be let go.</summary>
    internal bool LoweringLegs { get; set; }

    /// <summary>A trailer stands on its legs.</summary>
    public bool OnLegs => IsTrailer && TowedBy == null && !Gliding;

    /// <summary>Weight a level trailer puts on what holds its coupler, N, with the vehicles on its floor, strapped or not.</summary>
    public float CouplerLoad
    {
        get
        {
            if (Definition.Trailer is not { } trailer)
            {
                return 0f;
            }

            var weight = (Mass * Gravity) + _rideWeight;
            return weight * (1f - AxlesShare(Definition, trailer, ((Mass * Gravity * -CenterOfMass.Z) + _rideMoment) / weight));
        }
    }

    /// <summary>Height of a leg's foot in vehicle space, m. <paramref name="side"/>: 0 left, 1 right.</summary>
    public float LegFoot(int side) => _legFeet[side];

    /// <summary>Joins the trailer, whose coupler is at the hitch.</summary>
    internal void Attach(Vehicle trailer, HitchDefinition hitch, PhysicsWorld world)
    {
        var definition = trailer.Definition.Trailer!;
        var (yaw, pitch, roll) = definition.Coupling.Freedom();
        const float Radians = MathF.PI / 180f;
        _joint = trailer._joint = world.CreateJoint(Body, trailer.Body, new JointDesc(hitch.PositionFor(definition.Coupling), trailer.Coupler, yaw * Radians, pitch * Radians, roll * Radians));
        Trailer = trailer;
        HitchInUse = hitch;
        Receiving = definition.Coupling;
        trailer.TowedBy = this;
        trailer.FollowTow();
        LevelSuspension();
        Body.Wake();
        trailer.Body.Wake();
    }

    private float PlateTarget => Receiving is { } coupling ? _fifthWheel!.PositionFor(coupling).Y : _fifthWheel!.Height - HitchDefinition.WaitingDrop;

    /// <summary>Brings the fifth wheel's plate where it should be. Awake meanwhile: a vehicle at rest is not drawn again.</summary>
    private void StepPlate(float dt)
    {
        if (_fifthWheel != null && _plateHeight != PlateTarget)
        {
            _plateHeight = Approach(_plateHeight, PlateTarget, PlateSpeed * dt);
            Body.Wake();
        }
    }

    /// <summary>Lets the trailer go where it is, braked, on its legs.</summary>
    internal void Detach(PhysicsWorld world)
    {
        if (Trailer is not { } trailer)
        {
            return;
        }

        foreach (var winch in trailer._winches)
        {
            winch.Detach(); // Nobody is left to work it.
        }

        world.DestroyJoint(_joint!);
        _joint = trailer._joint = null;
        Trailer = null;
        HitchInUse = null;
        Receiving = null;
        trailer.TowedBy = null;
        trailer.HandbrakeEngaged = true;
        trailer.Frozen = true;
        trailer.PutLegsDown(world);
        LevelSuspension();
    }

    /// <summary>Both were moved by hand: the forces between them start again from nothing.</summary>
    internal void ResetJoint() => _joint?.Reset();

    /// <summary>Lengthens each leg to the ground under it, as far as it goes.</summary>
    internal void PutLegsDown(PhysicsWorld world)
    {
        var legs = Definition.Trailer!.Legs;
        for (var side = 0; side < 2; side++)
        {
            _legFeet[side] = LegGround(world, legs, side);
        }

        LoweringLegs = false;
        Body.Wake();
    }

    /// <summary>Way its feet have left to the ground, m; 0 once they are down.</summary>
    internal float LegsLeft(PhysicsWorld world)
    {
        var legs = Definition.Trailer!.Legs;
        return MathF.Max(MathF.Max(_legFeet[0] - LegGround(world, legs, 0), _legFeet[1] - LegGround(world, legs, 1)), 0f);
    }

    /// <summary>Height in vehicle space of a foot resting on the ground under it.</summary>
    private float LegGround(PhysicsWorld world, LandingLegsDefinition legs, int side)
    {
        var up = Vector3.Transform(Vector3.UnitY, Body.Rotation);
        var top = Body.Position + Vector3.Transform(LegTop(legs, side), Body.Rotation);
        var reach = legs.Top + LegReach;
        return MathF.Min(legs.Top - (reach * world.CastDistance(Scope, top, up * -reach)), legs.RaisedHeight);
    }

    private static Vector3 LegTop(LandingLegsDefinition legs, int side) => new((side == 0 ? -1f : 1f) * legs.Offset, legs.Top, -legs.Forward);

    /// <summary>The brakes, the lights and the tire pressure are the towing vehicle's.</summary>
    private void FollowTow()
    {
        if (TowedBy is { } tow)
        {
            HandbrakeEngaged = tow.HandbrakeEngaged;
            Frozen = tow.Frozen;
            TirePressureTarget = tow.TirePressureTarget;
        }
    }

    /// <summary>Stiff struts between the body and the ground. Returns whether they are still moving.</summary>
    private bool StepLegs(PhysicsWorld world, Vector3 position, Quaternion rotation, Vector3 up, float dt)
    {
        var legs = Definition.Trailer!.Legs;
        var post = OnLegs || Definition.Trailer.Coupling != CouplingKind.Gooseneck ? PostRaised : Coupler.Y;
        var sliding = _postFoot != post;
        _postFoot = Approach(_postFoot, post, PostSpeed * dt);
        if (!OnLegs)
        {
            for (var side = 0; side < 2; side++)
            {
                _legFeet[side] = Approach(_legFeet[side], LoweringLegs ? LegGround(world, legs, side) : legs.RaisedHeight, LegSpeed * dt);
            }

            return LoweringLegs || sliding;
        }

        var moving = DrawbarShift != 0f || sliding;
        DrawbarShift = Approach(DrawbarShift, 0f, DrawbarSpeed * dt); // Back to level once let go.
        var share = 0.5f * Mass * Gravity * (1f - AxlesShare(Definition, legs.Forward, -CenterOfMass.Z));
        for (var side = 0; side < 2; side++)
        {
            var top = position + Vector3.Transform(LegTop(legs, side), rotation);
            var length = legs.Top - _legFeet[side];
            var compression = world.CastRay(Scope, top, up * -length, out var ground) ? length * (1f - ground.Fraction) : 0f;
            if (compression <= 0f)
            {
                continue;
            }

            var foot = top - (up * (length - compression));
            var velocity = VelocityOver(ground.Platform, foot);
            var rate = -Vector3.Dot(velocity, up);
            var stiffness = share / LegSag;
            var damping = 2f * MathF.Sqrt(stiffness * share / Gravity);
            var force = Math.Clamp((stiffness * compression) + (damping * rate), 0f, LegStrength * share); // Put down into the ground, it does not jump.
            var slide = velocity + (up * rate);
            var grip = MathF.Min(0.2f * share / Gravity / dt, LegFriction * force / MathF.Max(slide.Length(), 1e-4f));
            var push = (up * force) - (slide * grip);
            Body.AddForce(push, foot);
            PushPlatform(ground.Platform, -push, foot);
            moving |= MathF.Abs(rate) > SettleSpeed;
        }

        return moving;
    }

    /// <summary>Share of a trailer's weight on its axles, the rest being held <paramref name="front"/> ahead of the origin.</summary>
    private static float AxlesShare(VehicleDefinition d, float front, float centerForward)
    {
        var mean = 0f;
        foreach (var axle in d.Axles)
        {
            mean += axle.Forward / d.Axles.Length;
        }

        return Math.Clamp((front - centerForward) / (front - mean), 0f, 1f);
    }

    private static float AxlesShare(VehicleDefinition d, TrailerDefinition trailer, float centerForward) => AxlesShare(d, trailer.CouplerForward, centerForward);
}
