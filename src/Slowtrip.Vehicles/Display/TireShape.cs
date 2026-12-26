using System.Numerics;
using Slowtrip.Physics;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.Vehicles.Display;

/// <summary>
/// Shape of the ground round a tire, for drawing it squashed: distances from the hub at
/// <see cref="Samples"/> angles about the axle (fixed to the knuckle, not rolling), centred on straight
/// down, on <see cref="Lines"/> lines across the tread. Display only: measured once per frame from the
/// interpolated pose, never by the simulation. Where nothing is near: <see cref="Far"/> radii.
/// Layout: line-major. Allocation-free.
/// </summary>
public static class TireShape
{
    public const int Samples = 21;
    public const int Lines = 3;

    /// <summary>Floats one wheel takes: every distance, padded to whole 4-vectors for the GPU.</summary>
    public const int Length = 64;

    /// <summary>Radians between two samples: ±120°, down to up past the horizontal (a wall in front).</summary>
    public const float Step = MathF.Tau / 30f;

    /// <summary>Lines at the shoulders, as a share of the half width: just inside, clear of a wall alongside.</summary>
    public const float Shoulder = 0.9f;

    public const float Far = 1.2f;

    private const float EaseTime = 0.035f; // s for the drawn rubber to follow the ground, standing...
    private const float EaseLength = 0.1f; // ...or the distance rolled, m.
    private const int Middle = Samples / 2;
    private const int GroundSamples = 7; // Each side of straight down: up to 84°.

    private static readonly (float Sin, float Cos)[] Angles = CreateAngles();

    /// <summary>
    /// Measures wheel <paramref name="index"/> of <paramref name="vehicle"/> at an interpolated pose.
    /// With <paramref name="world"/>, rays find what the tire wraps: 45 of them, 63 against a wall. Without,
    /// the contact's plane stands for the ground: exact where it is even, free, for tires seen from afar.
    /// </summary>
    public static void Measure(Vehicle vehicle, int index, in WheelPose pose, Vector3 position, Quaternion rotation, PhysicsWorld? world, Span<float> ground)
    {
        ref readonly var w = ref vehicle.Wheels[index];
        var wheel = vehicle.Definition.Axles[vehicle.Layout[index].Axle].Wheel;
        var far = Far * wheel.Radius;
        ground[..Length].Fill(far);
        var walled = w.WallNormal != Vector3.Zero;
        if (!w.InContact && !walled)
        {
            return;
        }

        // Camber, then steer, then the body's pose: as the wheel is drawn.
        var knuckle = rotation * Quaternion.CreateFromAxisAngle(Vector3.UnitY, -pose.Steer) * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, pose.Camber);
        var hub = position + Vector3.Transform(pose.Center, rotation);
        var axle = Vector3.Transform(Vector3.UnitX, knuckle);
        var down = Vector3.Transform(-Vector3.UnitY, knuckle);
        var forward = Vector3.Transform(-Vector3.UnitZ, knuckle);
        var rays = world != null && vehicle.StrappedTo == null; // On a floor, even.
        var reach = walled ? Middle : GroundSamples;
        for (var line = 0; line < Lines; line++)
        {
            var origin = hub + (axle * ((line - 1) * Shoulder * wheel.Width * 0.5f));
            for (var k = Middle - reach; k <= Middle + reach; k++)
            {
                var (sin, cos) = Angles[k];
                var direction = (down * cos) + (forward * sin);
                float distance;
                if (rays)
                {
                    distance = far * world!.CastDistance(vehicle.Scope, origin, direction * far);
                }
                else
                {
                    distance = w.InContact ? ToPlane(origin, direction, w.ContactPoint, w.ContactNormal, far) : far;
                    distance = walled ? ToPlane(origin, direction, w.WallPoint, w.WallNormal, distance) : distance;
                }

                ground[(line * Samples) + k] = distance;
            }
        }
    }

    /// <summary>
    /// Brings the drawn shape towards the measured one. A lip passing between two samples moves them by
    /// centimetres from one frame to the next: rubber flows round it instead.
    /// </summary>
    public static void Ease(Span<float> shown, ReadOnlySpan<float> measured, float speed, float dt)
    {
        var ease = 1f - MathF.Exp(-((dt / EaseTime) + (MathF.Abs(speed) * dt / EaseLength)));
        for (var k = 0; k < Length; k++)
        {
            shown[k] += (measured[k] - shown[k]) * ease;
        }
    }

    /// <summary>How far a ray goes before a plane, at most <paramref name="limit"/>.</summary>
    private static float ToPlane(Vector3 origin, Vector3 direction, Vector3 point, Vector3 normal, float limit)
    {
        var facing = -Vector3.Dot(direction, normal);
        var height = Vector3.Dot(origin - point, normal);
        return facing > 1e-3f && height > 0f ? MathF.Min(height / facing, limit) : limit;
    }

    /// <summary>From behind the wheel (negative) through straight down to its front.</summary>
    private static (float Sin, float Cos)[] CreateAngles()
    {
        var angles = new (float, float)[Samples];
        for (var k = 0; k < Samples; k++)
        {
            angles[k] = MathF.SinCos((k - Middle) * Step);
        }

        return angles;
    }
}
