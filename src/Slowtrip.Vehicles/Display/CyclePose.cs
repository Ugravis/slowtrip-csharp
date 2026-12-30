using System.Numerics;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.Vehicles.Display;

/// <summary>
/// Where the moving parts of a two-wheeler are, in vehicle space: what turns with the handlebar, the hubs, the pedals; and the rider on it.
/// Pure function of the definition and a few angles, allocation-free.
/// </summary>
public readonly struct CyclePose
{
    private const float ToeReach = 0.15f; // Ankle to toes.
    private const float AnkleBehindPedal = 0.09f;
    private const float FootOut = 0.27f; // m from the centreline to a foot on the ground.
    private const float SteerShown = 2.5f; // At speed the bar hardly turns: small angles are shown up to this much larger, full lock as it is.
    private const float Rock = 4.5f * (MathF.PI / 180f); // The bike goes from side to side under a standing rider...
    private const float Sway = 0.03f; // ...who moves the other way, m.
    private const float StandingRise = 0.8f; // Hips over the cranks, m.
    private const float Shrug = 0.05f; // m the shoulders rise on the extensions.
    private const float FastLean = 13f; // Degrees more, at speed without extensions.
    private const float LowSaddle = 0.3f; // Share of the way off the saddle of a motorcycle: the ground is nearer.
    private const float OnTank = 74f; // Degrees forward, lying on it.
    private const float LegOut = 0.42f; // m from the centreline to the foot out in a turn...
    private const float LegAhead = 0.5f; // ...and ahead of the hips.
    private const float FootLift = 0.07f; // m a foot rises on its way between the pedal and the ground.
    private const float HeelRise = 0.07f; // m the heel comes up as the foot pushes...
    private const float PushLean = 10f; // ...and the rider of a bicycle bent further forwards, degrees.
    private const float KneeOut = 0.7f; // Of a cyclist in a turn, off the pedals.
    private const float WalkDrop = 0.06f; // m a cyclist comes down over the frame to walk; half of it into the soft saddle of a motorcycle.
    private const float SlideHeight = 0.3f; // m above the wheels' line, of the ankle out in a slide: the bike leans over it.
    private const float GazeAngle = 38f * (MathF.PI / 180f);
    private const float GazeShift = 0.04f; // m the head goes to the inside.
    private const float HeadUpright = 0.45f; // The head follows the back, less this share.
    private static readonly Vector3 HipShift = new(0f, -0.07f, -0.16f); // Off the saddle, to reach the ground.

    private readonly VehicleDefinition _definition;
    private readonly RiderPosture _posture;

    /// <param name="definition">Of a cycle.</param>
    /// <param name="front">Pose of the front wheel, <paramref name="rear"/> of the rear one.</param>
    /// <param name="rear"><inheritdoc cref="CyclePose(VehicleDefinition, in WheelPose, in WheelPose, float)" path="/param[@name='front']"/></param>
    /// <param name="cranks">Angle of the cranks, radians: 0 with the right pedal at the top, growing as it goes forwards.</param>
    /// <param name="posture">Of the rider: standing, they rock the bike.</param>
    public CyclePose(VehicleDefinition definition, in WheelPose front, in WheelPose rear, float cranks, RiderPosture posture = default)
    {
        _definition = definition;
        _posture = posture;
        var frame = definition.Cycle!.Frame;
        var pivot = frame.HeadBottom.Position;
        var lockAngle = definition.Axles[0].MaxSteer * (MathF.PI / 180f);
        var share = MathF.Abs(front.Steer) / lockAngle;
        ShownSteer = MathF.CopySign(MathF.Min(share * (1f + SteerShown) / (1f + (SteerShown * share)), 1f) * lockAngle, front.Steer);
        Steering = Matrix4x4.CreateTranslation(-pivot) * Matrix4x4.CreateFromAxisAngle(frame.SteeringAxis, -ShownSteer) * Matrix4x4.CreateTranslation(pivot);

        // A rigid frame goes with its wheels, and the rider gives; a sprung one stays, and its wheels move in it.
        var (frontRide, rearRide) = (Ride(definition, 0), Ride(definition, 1));
        var rigidFront = !frame.SuspensionFork;
        var rigidRear = !frame.RearShock;
        FrontHub = rigidFront ? frontRide : front.Center;
        RearHub = rigidRear ? rearRide : rear.Center;
        var rise = rigidFront && rigidRear ? new Vector2(front.Center.Y - frontRide.Y, rear.Center.Y - rearRide.Y) : Vector2.Zero;
        var middle = (frontRide.Z + rearRide.Z) * 0.5f;
        var rocking = Rock * posture.Standing * MathF.Sin(cranks);
        Bike = Matrix4x4.CreateTranslation(0f, 0f, -middle)
            * Matrix4x4.CreateRotationX(MathF.Atan2(rise.X - rise.Y, rearRide.Z - frontRide.Z))
            * Matrix4x4.CreateRotationZ(rocking)
            * Matrix4x4.CreateTranslation(0f, (rise.X + rise.Y) * 0.5f, middle);
        FrontSpin = front.Spin;
        RearSpin = rear.Spin;
        Cranks = cranks;

        static Vector3 Ride(VehicleDefinition d, int axle) => new(0f, d.Axles[axle].Wheel.Radius, -d.Axles[axle].Forward);
    }

    /// <summary>The whole bike, to vehicle space: all that follows is in its own.</summary>
    public Matrix4x4 Bike { get; }

    /// <summary>Of the bar, as shown, radians, positive to the right.</summary>
    public float ShownSteer { get; }

    /// <summary>Turns the fork, its wheel and the handlebar about the head tube.</summary>
    public Matrix4x4 Steering { get; }

    /// <summary>Before <see cref="Steering"/>.</summary>
    public Vector3 FrontHub { get; }

    public Vector3 RearHub { get; }

    public float FrontSpin { get; }

    public float RearSpin { get; }

    public float Cranks { get; }

    /// <summary>Middle of a pedal, or of a footpeg. <paramref name="side"/>: -1 left, 1 right.</summary>
    public Vector3 Pedal(float side)
    {
        var cycle = _definition.Cycle!;
        if (cycle.Motor is { } motor)
        {
            return motor.Pegs.Position + new Vector3(side * motor.PegOffset, 0f, 0f);
        }

        var crank = cycle.Pedals!.Crank;
        return crank.Position + new Vector3(side * crank.PedalOffset, 0f, 0f) + (Around(Cranks) * (side * crank.Length));
    }

    /// <summary>Unit vector from an axle to what <paramref name="angle"/> has turned from its top, forwards.</summary>
    public static Vector3 Around(float angle)
    {
        var (sin, cos) = MathF.SinCos(angle);
        return new Vector3(0f, cos, -sin);
    }

    /// <summary>The rider, in vehicle space: hands on the bar and feet on the pedals, the left one going to the ground as they stop.</summary>
    public DriverPose Rider()
    {
        Trunk(_definition, _posture, Cranks, out var hip, out var torsoTop, out var head);
        var cycle = _definition.Cycle!;
        var posture = _posture;
        var ground = new Vector3(-FootOut - cycle.StopBeside, SeatedBody.AnkleHeight + ((FootOut + cycle.StopBeside) * MathF.Tan(cycle.RestLean * (1f - posture.Pushing) * (MathF.PI / 180f))) + (HeelRise * posture.Pushing), hip.Z + posture.Stride);
        var lift = new Vector3(0f, FootLift * MathF.Sin(MathF.PI * posture.FootDown), 0f);
        var left = Vector3.Lerp(Vector3.Lerp(OnPedal(this, -1f), ground, posture.FootDown) + lift, Walking(-1f), posture.Walk);
        var right = Vector3.Lerp(OnPedal(this, 1f), Walking(1f), posture.Walk);
        var (aside, ahead) = MathF.SinCos(posture.Gaze * GazeAngle);
        return new DriverPose(
            hip,
            torsoTop,
            torsoTop + (head * SeatedBody.HeadRise) + new Vector3(posture.Gaze * GazeShift, 0f, 0f),
            Arm(this, -1f),
            Arm(this, 1f),
            Leg(-1f, left),
            Leg(1f, right),
            new Vector3(aside, -0.15f, -ahead));

        // Ankle: on the ground, which goes forwards under the bike, then back through the air.
        Vector3 Walking(float side)
        {
            var phase = posture.Step + (side > 0f ? 0.5f : 0f);
            phase = (phase - MathF.Floor(phase)) * 2f;
            var back = MathF.Max(phase - 1f, 0f);
            var along = phase < 1f ? 0.5f - phase : (back * back * (3f - (2f * back))) - 0.5f;
            var slope = -side * FootOut * MathF.Tan(cycle.RestLean * (1f - posture.Walk) * (MathF.PI / 180f));
            return new Vector3(side * FootOut, SeatedBody.AnkleHeight + slope + (FootLift * MathF.Sin(MathF.PI * back)), hip.Z + (along * RiderPosture.StepLength));
        }

        LimbPose Arm(in CyclePose pose, float side)
        {
            var bar = cycle.Handlebar;
            var back = Vector3.Normalize(torsoTop - hip);
            var shoulder = torsoTop - (back * SeatedBody.ShoulderDrop) + new Vector3(side * SeatedBody.ShoulderHalfWidth, 0f, 0f);
            var front = pose.Steering * pose.Bike;
            var grip = Vector3.Lerp(Vector3.Lerp(bar.Grip(side), bar.DropGrip(side), bar.Drop ? pose._posture.Low : 0f), bar.AeroGrip(side), pose._posture.Aero);
            var hand = Vector3.Transform(grip, front);
            var wide = pose._definition.Cycle!.Motor is { Stance: RidingStance.Attack } ? new Vector3(side, 0.25f + (0.35f * pose._posture.Standing), 0.3f) : new Vector3(side, -0.8f, 0.4f); // Elbows up.
            var pole = Vector3.Lerp(wide, new Vector3(side * 0.1f, -1f, 0.1f), pose._posture.Aero);
            var elbow = DriverPose.Bend(shoulder, ref hand, SeatedBody.UpperArm, SeatedBody.Forearm, pole);
            if (pose._posture.Aero > 0f)
            {
                // The forearms lie on the bars, elbow on its pad: the shoulders come up and over to be an upper arm away.
                var aero = pose._posture.Aero;
                var pad = Vector3.Transform(bar.AeroPad(side) + new Vector3(0f, HandlebarDefinition.ForearmRise, 0f), front);
                var raised = pad + (Vector3.Normalize(shoulder + new Vector3(0f, Shrug, 0f) - pad) * SeatedBody.UpperArm);
                (shoulder, elbow) = (Vector3.Lerp(shoulder, raised, aero), Vector3.Lerp(elbow, pad, aero));
                hand = Vector3.Lerp(hand, pad + (Vector3.Normalize(Vector3.Transform(bar.AeroGrip(side), front) - pad) * SeatedBody.Forearm), aero);
            }

            return new LimbPose(shoulder, elbow, Vector3.Lerp(hand, elbow, SeatedBody.Hand / SeatedBody.Forearm), hand);
        }

        LimbPose Leg(float side, Vector3 ankle)
        {
            var root = hip + new Vector3(side * SeatedBody.HipHalfWidth, 0f, 0f);
            var hang = MathF.Max(side * posture.Hang, 0f) * (1f - posture.Standing); // The leg inside the turn.
            var pole = new Vector3(side * 0.1f, 0.5f, -1f);
            if (cycle.Motor is { } motor && hang > 0f)
            {
                if (motor.Stance == RidingStance.Tuck)
                {
                    pole = Vector3.Lerp(pole, new Vector3(side * 1.4f, 0.1f, -0.6f), hang); // Knee out.
                }
                else
                {
                    ankle = Vector3.Lerp(ankle, new Vector3(side * LegOut, motor.Pegs.Height + 0.02f, hip.Z - LegAhead), hang); // Foot off the peg, over the ground.
                }
            }

            else if (hang > 0f)
            {
                pole = Vector3.Lerp(pole, new Vector3(side * KneeOut, 0.4f, -1f), hang);
            }

            var sliding = MathF.Max(side * posture.Slide, 0f);
            ankle = Vector3.Lerp(ankle, new Vector3(side * LegOut, SlideHeight, hip.Z - LegAhead), sliding);
            var knee = DriverPose.Bend(root, ref ankle, SeatedBody.Thigh, SeatedBody.Shin, pole);
            return new LimbPose(root, knee, ankle, ankle + new Vector3(0f, -0.03f - (side < 0f ? HeelRise * posture.Pushing * posture.FootDown : 0f), -ToeReach));
        }

        static Vector3 OnPedal(in CyclePose pose, float side) => Vector3.Transform(pose.Pedal(side) + new Vector3(0f, SeatedBody.AnkleHeight, AnkleBehindPedal), pose.Bike);
    }

    /// <summary>Hips, base of the neck, and the way the head goes on from there, in vehicle space.</summary>
    public static void Trunk(VehicleDefinition definition, RiderPosture posture, float cranks, out Vector3 hip, out Vector3 torsoTop, out Vector3 head)
    {
        var driver = definition.Driver;
        var cycle = definition.Cycle!;
        var middle = cycle.Motor?.Pegs.Position ?? cycle.Middle;
        var motor = cycle.Motor;
        var drop = cycle.Handlebar.Drop;
        var seated = driver.Hip + (((HipShift * (motor != null ? LowSaddle : 1f)) + new Vector3(-cycle.StopBeside * (1f - posture.Walk), -WalkDrop * (motor != null ? 0.5f : 1f) * posture.Walk, 0f)) * posture.FootDown);
        var up = new Vector3(-Sway * MathF.Sin(cranks), middle.Y + StandingRise, middle.Z - (motor != null ? -0.12f : 0.03f));
        hip = Vector3.Lerp(seated, up, posture.Standing);
        hip += new Vector3(0f, 0.05f, -0.06f) * posture.Aero;
        hip += new Vector3(0f, posture.Lift > 0f ? -0.02f : 0.08f * -posture.Lift, 0.13f * posture.Lift); // Behind the saddle to lift the front, over the bar to lift the rear.

        var lean = float.Lerp((FastLean * posture.Fast) - driver.Recline, drop ? 36f : 27f, posture.Standing); // Degrees forward.
        lean = float.Lerp(lean, motor != null ? OnTank : drop ? 70f : 52f, posture.Low);
        lean = float.Lerp(lean, 74f, posture.Aero);
        lean -= (10f * posture.Lift) + (posture.Hop < 0f ? 16f * posture.Hop : 12f * posture.Hop);
        hip += posture.Hop < 0f ? new Vector3(0f, 0.12f, -0.1f) * posture.Hop : new Vector3(0f, 0.05f, 0f) * posture.Hop; // Down and back, then up.
        lean = float.Lerp(lean, motor != null ? -driver.Recline * 0.8f : 30f + (PushLean * posture.Pushing), posture.FootDown);
        var (sin, cos) = MathF.SinCos(lean * (MathF.PI / 180f));
        var back = new Vector3(0f, cos, -sin);
        if (motor != null && posture.Hang != 0f)
        {
            // Off the saddle to the inside on the road; upright over a bike pushed down under them off it.
            var side = posture.Hang * (1f - posture.Standing);
            var (across, tilt) = motor.Stance == RidingStance.Tuck ? (0.13f, 0.12f) : (-0.05f, -0.3f);
            hip.X += across * side;
            back = Vector3.Normalize(back + new Vector3(tilt * side, 0f, 0f));
        }

        torsoTop = hip + (back * SeatedBody.TorsoLength);
        head = Vector3.Normalize(Vector3.Lerp(back, Vector3.UnitY, HeadUpright));
    }

    /// <summary>In the first-person view, how far the eyes look under the horizon, radians: the hands and the bar show.</summary>
    public const float SightTilt = -0.27f;

    private const float SightBack = 0.18f; // m behind the real eyes, for the same reason.

    private const float SprintSightBack = 0.18f; // More when bent over the bar.

    /// <summary>What the rider's head turns about, and between their eyes, in vehicle space.</summary>
    public static (Vector3 Neck, Vector3 Eye) Sight(VehicleDefinition definition, RiderPosture posture, float cranks)
    {
        Trunk(definition, posture, cranks, out _, out var torsoTop, out var head);
        var neck = torsoTop + (head * SeatedBody.NeckRise);
        return (neck, neck + new Vector3(0f, SeatedBody.EyeRise, SightBack + (SprintSightBack * posture.Low) - SeatedBody.EyeReach));
    }
}
