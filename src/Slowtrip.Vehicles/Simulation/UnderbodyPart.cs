using System.Numerics;
using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.Vehicles.Simulation;

/// <summary>
/// A part hanging under the body that obstacles meet: a cylinder across the vehicle, moving with
/// its axle's wheels. Vehicle space.
/// </summary>
public readonly struct UnderbodyPart
{
    public const float AxleRadius = 0.05f;
    public const float DifferentialRadius = 0.15f;
    public const float FrameDifferentialRadius = 0.12f; // Between independent wheels: tucked up into the frame...
    public const float FrameDifferentialLift = 0.1f; // ...this far above the wheel centres at ride height.
    public const float FrameHalfWidth = 0.49f; // Outer face of the frame rails: the wishbones' pivots.
    public const float BallJointInset = 0.05f; // Ball joints, inboard of the wheel.
    public const float WishboneHeight = 0.05f; // Lower wishbone, above the wheel centre.
    public const float LeafPackHeight = 0.16f; // Leaves, plate and U-bolts, below the axle's axis.
    public const float LeafEyeHeight = 0.06f; // Above the front wheel centre at ride height.

    private const float LinkRadius = 0.05f; // Thin links are a little fatter than drawn: a step must not carry them through a face.
    private const float WishboneSpread = 0.09f; // Between a wishbone's legs, halfway out, half of it.

    public const float BogiePivotHeight = 0.13f; // Underside of a bogie's leaf pack over its pivot, above the wheel centres at ride height.

    public const float AirBagBehind = 0.3f; // An air bag stands on its arm, past the axle...
    public const float AirBagRadius = 0.13f;
    public const float AirArmDrop = 0.09f; // ...which passes under the axle.

    public const float TorsionArm = 0.17f; // Rubber torsion: the wheels trail this far behind their tube...
    public const float TorsionLift = 0.06f; // ...fixed under the body, this far above the wheel centres at ride height.
    public const float TorsionTube = 0.045f; // Half its section.

    /// <summary>Axles and links of a heavy vehicle, against those of a pickup: as its wheels.</summary>
    public static float Scale(WheelDefinition wheel) => MathF.Max(wheel.Radius / 0.46f, 1f);

    public int Axle { get; init; }

    /// <summary>Centre with both wheels of the axle at full droop.</summary>
    public Vector3 Center { get; init; }

    public float Radius { get; init; }

    public float HalfWidth { get; init; }

    /// <summary>How much the centre rises per metre of the left wheel's travel.</summary>
    public float Left { get; init; }

    /// <summary>The same for the right wheel.</summary>
    public float Right { get; init; }

    /// <summary>Height above <see cref="Center"/> with the wheels at these compressions, m.</summary>
    public float Rise(float left, float right) => (Left * left) + (Right * right);

    /// <summary>The parts of every axle of <paramref name="d"/>, axle by axle.</summary>
    public static UnderbodyPart[] Build(VehicleDefinition d, ReadOnlySpan<WheelLayout> layout)
    {
        var parts = new List<UnderbodyPart>();
        for (var a = 0; d.Cycle == null && d.Tracks == null && a < d.Axles.Length; a++) // Nothing between the wheels of a bicycle; the hull of a tracked vehicle is part of its body.
        {
            var axle = d.Axles[a];
            if (axle.Suspension.Kind == SuspensionKind.WheelBogie)
            {
                continue; // Its case and its beams are part of the body.
            }

            ref readonly var wheel = ref layout[a * 2];
            var droop = wheel.Mount.Y - axle.Suspension.Travel; // Wheel centre.
            if (axle.Suspension.IsBeam)
            {
                AddSolidAxle(parts, d, a, droop, droop + wheel.StaticCompression);
            }
            else if (axle.Suspension.Spring == SpringKind.RubberTorsion)
            {
                AddTrailingArms(parts, axle, a, droop, wheel.StaticCompression);
            }
            else
            {
                AddWishbones(parts, axle, a, droop, wheel.StaticCompression);
            }
        }

        return parts.ToArray();
    }

    private static void AddSolidAxle(List<UnderbodyPart> parts, VehicleDefinition d, int index, float droop, float ride)
    {
        var axle = d.Axles[index];
        var s = axle.Suspension;
        var scale = Scale(axle.Wheel);
        Add(0f, 0f, 0f, AxleRadius * scale, (axle.Track - axle.Wheel.Width) * 0.5f, 1f);
        if (d.HasDifferential(index))
        {
            Add(0f, 0f, 0f, DifferentialRadius * scale, DifferentialRadius * scale, 1f);
        }

        if (s.IsUnsprung)
        {
            return; // Bolted or pinned to the frame: no arm nor spring.
        }

        var rearward = axle.Forward > 0f ? 1f : -1f; // Towards the vehicle's middle, the origin.
        var frameEye = d.Axles[0].Wheel.Radius + LeafEyeHeight - ride; // Above the axle at ride height.
        for (var side = -1f; side <= 1f; side += 2f)
        {
            var x = side * s.SpringTrack * 0.5f;
            if (d.BogiePartner(index) is >= 0 and var partner)
            {
                // The pack lies over the axles. Below it, a torque rod from the axle to the pivot's bracket: its middle.
                Add(x, 0f, (axle.Forward - d.Axles[partner].Forward) * 0.25f, LinkRadius, LinkRadius, 0.5f);
            }
            else if (s.Spring == SpringKind.Leaf)
            {
                const float Pack = LeafPackHeight * 0.5f;
                Add(x, -Pack, 0f, Pack, s.LeafWidth * 0.5f, 1f);

                // Halfway to its eyes, the leaf has risen a quarter of the way to the frame.
                var y = float.Lerp(-AxleRadius, frameEye, 0.25f);
                Add(x, y, -s.LeafLength * 0.25f, LinkRadius, s.LeafWidth * 0.5f, 0.75f);
                Add(x, y, s.LeafLength * 0.25f, LinkRadius, s.LeafWidth * 0.5f, 0.75f);
            }
            else
            {
                // Radius arm, from the axle to the frame a metre away: its middle.
                Add(x, frameEye * 0.5f, rearward * 0.5f, LinkRadius, LinkRadius, 0.5f);
            }
        }

        // A point at height y above the axle at ride height, following it by a share.
        void Add(float x, float y, float z, float radius, float halfWidth, float follow)
        {
            var across = x / axle.Track;
            parts.Add(new UnderbodyPart
            {
                Axle = index,
                Center = new Vector3(x, ride + y - (follow * (ride - droop)), z - axle.Forward),
                Radius = radius,
                HalfWidth = halfWidth,
                Left = follow * (0.5f - across),
                Right = follow * (0.5f + across),
            });
        }
    }

    /// <summary>The arms of a rubber torsion axle, half way from the tube to the wheels. The tube itself is part of the body.</summary>
    private static void AddTrailingArms(List<UnderbodyPart> parts, AxleDefinition axle, int index, float droop, float staticCompression)
    {
        const float Follow = 0.5f;
        for (var side = -1f; side <= 1f; side += 2f)
        {
            parts.Add(new UnderbodyPart
            {
                Axle = index,
                Center = new Vector3(side * TorsionTubeHalfLength(axle), droop + (staticCompression * (1f - Follow)) + (TorsionLift * 0.5f), -axle.Forward - (TorsionArm * 0.5f)),
                Radius = LinkRadius,
                HalfWidth = 0.02f,
                Left = side < 0f ? Follow : 0f,
                Right = side < 0f ? 0f : Follow,
            });
        }
    }

    /// <summary>From the centreline to the arms, just inboard of the wheels.</summary>
    public static float TorsionTubeHalfLength(AxleDefinition axle) => ((axle.Track - axle.Wheel.Width) * 0.5f) - 0.03f;

    private static void AddWishbones(List<UnderbodyPart> parts, AxleDefinition axle, int index, float droop, float staticCompression)
    {
        // The lower arm, from a pivot on the frame to the wheel: its middle follows half the travel.
        const float Follow = 0.5f;
        var ball = ((axle.Track - axle.Wheel.Width) * 0.5f) - BallJointInset;
        for (var side = -1f; side <= 1f; side += 2f)
        {
            for (var leg = -1f; leg <= 1f; leg += 2f)
            {
                parts.Add(new UnderbodyPart
                {
                    Axle = index,
                    Center = new Vector3(side * (ball + axle.Suspension.ArmPivot) * 0.5f, droop + (staticCompression * (1f - Follow)) + WishboneHeight, (leg * WishboneSpread) - axle.Forward),
                    Radius = LinkRadius,
                    HalfWidth = MathF.Max((ball - axle.Suspension.ArmPivot) * 0.5f, 0.02f),
                    Left = side < 0f ? Follow : 0f,
                    Right = side < 0f ? 0f : Follow,
                });
            }
        }
    }
}
