using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.Vehicles.Simulation;

/// <summary>What the transmission and the steering ask of the two belts, over one step. Speeds in m/s, forces in N at the belts.</summary>
public struct TrackDemand
{
    /// <summary>What the engine pushes both belts with, together; not used by <see cref="TrackSteering.CounterRotation"/>.</summary>
    public float Drive;

    /// <summary>Engine inertia seen at the belts, both together, kg.</summary>
    public float RootMass;

    /// <summary>Mean speed of the belts at the start of the step.</summary>
    public float RootSpeed;

    /// <summary><see cref="TrackSteering.Differential"/>: how much faster the left belt runs than the right one.</summary>
    public float Difference;

    /// <summary>Most the steering, or the shaft that keeps the belts together, moves from one belt to the other.</summary>
    public float SteerForce;

    /// <summary><see cref="TrackSteering.ClutchBrake"/>: most each clutch passes on.</summary>
    public float LeftClutch;

    public float RightClutch;

    /// <summary><see cref="TrackSteering.CounterRotation"/>: speed of each motor...</summary>
    public float LeftSpeed;

    public float RightSpeed;

    /// <summary>...and the most each pushes, one way or the other.</summary>
    public float LeftMost;

    public float RightMost;
}

/// <summary>
/// Solves the speeds of two belts together, over one step. All the contacts of a belt share its speed: each is a <see cref="WheelSpin"/> of
/// radius 1, whose spin is that speed and whose inertia is a mass. Contacts alternate: left at even places, right at odd ones. The slip is
/// taken implicitly and saturates by passes, as in <see cref="Driveline"/>. Allocation-free.
/// </summary>
public static class TrackDrive
{
    /// <summary>Speeds of the belts at the end of the step, and what the transmission pushes each with.</summary>
    public static void Solve(Span<WheelSpin> contacts, TrackSteering steering, in TrackDemand demand, float dt, out float left, out float right, out float leftForce, out float rightForce)
    {
        left = right = leftForce = rightForce = 0f;
        for (var pass = 0; pass <= 2 * contacts.Length; pass++)
        {
            Sum(contacts, 0, dt, out var leftMass, out var leftBias);
            Sum(contacts, 1, dt, out var rightMass, out var rightBias);
            Push(steering, demand, leftMass, leftBias, rightMass, rightBias, dt, out leftForce, out rightForce);
            left = (leftBias + (dt * leftForce)) / leftMass;
            right = (rightBias + (dt * rightForce)) / rightMass;
            var changed = false;
            for (var i = 0; i < contacts.Length; i++)
            {
                changed |= contacts[i].UpdateSaturation((i & 1) == 0 ? left : right);
            }

            if (!changed)
            {
                break;
            }
        }

        left = Resist(contacts, 0, left, dt);
        right = Resist(contacts, 1, right, dt);
    }

    private static void Push(TrackSteering steering, in TrackDemand d, float leftMass, float leftBias, float rightMass, float rightBias, float dt, out float left, out float right)
    {
        if (steering == TrackSteering.CounterRotation)
        {
            left = Math.Clamp(((d.LeftSpeed * leftMass) - leftBias) / dt, -d.LeftMost, d.LeftMost);
            right = Math.Clamp(((d.RightSpeed * rightMass) - rightBias) / dt, -d.RightMost, d.RightMost);
            return;
        }

        // Speeds: left = l + dt·a·F, right = r + dt·b·F. The root turns at their mean, and takes the drive less what it passes on:
        // total + root·(mean - before) / dt = drive. The steering takes from one belt what it gives the other, for the difference asked.
        var (a, b) = (1f / leftMass, 1f / rightMass);
        var (l, r) = (leftBias * a, rightBias * b);
        var drive = d.Drive - (d.RootMass * (((l + r) * 0.5f) - d.RootSpeed) / dt);
        var own = 1f + (d.RootMass * (a + b) * 0.25f);
        var cross = d.RootMass * (a - b) * 0.5f;
        var apart = (d.Difference - (l - r)) / dt;
        var steer = (apart - ((a - b) * 0.5f * drive / own)) / (a + b - ((a - b) * 0.5f * cross / own));
        steer = Math.Clamp(steer, -d.SteerForce, d.SteerForce);
        var total = (drive - (cross * steer)) / own;
        left = (total * 0.5f) + steer;
        right = (total * 0.5f) - steer;
        if (steering != TrackSteering.ClutchBrake)
        {
            return;
        }

        // A clutch that slips passes on what it can; the other belt then has the engine for itself.
        if (MathF.Abs(left) > d.LeftClutch && d.LeftClutch <= d.RightClutch)
        {
            left = Math.Clamp(left, -d.LeftClutch, d.LeftClutch);
            right = Alone(d, left, b, r, dt);
        }
        else if (MathF.Abs(right) > d.RightClutch)
        {
            right = Math.Clamp(right, -d.RightClutch, d.RightClutch);
            left = Alone(d, right, a, l, dt);
        }
    }

    /// <summary>Push on the belt whose clutch holds, the root turning with it.</summary>
    private static float Alone(in TrackDemand d, float other, float compliance, float speed, float dt) =>
        (d.Drive - other - (d.RootMass * (speed - d.RootSpeed) / dt)) / (1f + (d.RootMass * compliance));

    private static void Sum(ReadOnlySpan<WheelSpin> contacts, int side, float dt, out float mass, out float bias)
    {
        mass = bias = 0f;
        for (var i = side; i < contacts.Length; i += 2)
        {
            mass += contacts[i].Mass(dt);
            bias += contacts[i].Bias(dt);
        }
    }

    /// <summary>Brakes and rolling resistance last: they never reverse a belt.</summary>
    private static float Resist(ReadOnlySpan<WheelSpin> contacts, int side, float speed, float dt)
    {
        Sum(contacts, side, dt, out var mass, out _);
        var resist = 0f;
        for (var i = side; i < contacts.Length; i += 2)
        {
            resist += contacts[i].Resist;
        }

        return TireModel.ApplyResistance(speed, dt * resist / mass);
    }
}
