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
    public const float FrameHalfWidth = 0.49f; // Outer face of the frame rails: the wishbones' pivots.
    public const float BallJointInset = 0.05f; // Ball joints, inboard of the wheel.
    public const float WishboneHeight = 0.05f; // Lower wishbone, above the wheel centre.
    public const float LeafPackHeight = 0.16f; // Leaves, plate and U-bolts, below the axle's axis.
    public const float LeafEyeHeight = 0.06f; // Above the front wheel centre at ride height.

    private const float LinkRadius = 0.05f; // Thin links are a little fatter than drawn: a step must not carry them through a face.
    private const float WishboneSpread = 0.09f; // Between a wishbone's legs, halfway out, half of it.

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
        for (var a = 0; a < d.Axles.Length; a++)
        {
            var axle = d.Axles[a];
            ref readonly var wheel = ref layout[a * 2];
            var droop = wheel.Mount.Y - axle.Suspension.Travel; // Wheel centre.
            if (axle.Suspension.Kind == SuspensionKind.SolidAxle)
            {
                AddSolidAxle(parts, d, a, droop, droop + wheel.StaticCompression);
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
        Add(0f, 0f, 0f, AxleRadius, (axle.Track - axle.Wheel.Width) * 0.5f, 1f);
        if (axle.Driven)
        {
            Add(0f, 0f, 0f, DifferentialRadius, DifferentialRadius, 1f);
        }

        var rearward = axle.Forward > d.Axles[^1].Forward ? 1f : -1f; // Towards the vehicle's middle.
        var frameEye = d.Axles[0].Wheel.Radius + LeafEyeHeight - ride; // Above the axle at ride height.
        for (var side = -1f; side <= 1f; side += 2f)
        {
            var x = side * s.SpringTrack * 0.5f;
            if (s.Spring == SpringKind.Leaf)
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
                    Center = new Vector3(side * (ball + FrameHalfWidth) * 0.5f, droop + (staticCompression * (1f - Follow)) + WishboneHeight, (leg * WishboneSpread) - axle.Forward),
                    Radius = LinkRadius,
                    HalfWidth = MathF.Max((ball - FrameHalfWidth) * 0.5f, 0.02f),
                    Left = side < 0f ? Follow : 0f,
                    Right = side < 0f ? 0f : Follow,
                });
            }
        }
    }
}
