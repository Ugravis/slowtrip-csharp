namespace Slowtrip.Vehicles.Simulation;

/// <summary>Driveline options the driver selected. All off by default.</summary>
public struct DrivelineState
{
    /// <summary>Every axle driven, locked together by the transfer case.</summary>
    public bool FourWheelDrive;

    /// <summary>Lockers engaged: the wheels of each driven axle turn together, and so do the driven axles.</summary>
    public bool DiffLocked;

    /// <summary>Transfer case in low range.</summary>
    public bool LowRange;

    /// <summary>Range the driver asked for; the transfer case follows once the vehicle is slow enough.</summary>
    public bool LowRangeRequested;

    /// <summary>Rear steering switched on: fitted vehicles start with it (see <see cref="Definitions.RearSteerDefinition"/>).</summary>
    public bool RearSteer;
}

/// <summary>
/// Spin of one wheel over one step, linear in the torque <c>τ</c> the driveline delivers to it:
/// <c>ω = (Bias + dt·τ) / Mass</c>. On the ground the slip force <c>Stiffness·(ω·r − vx)</c> is taken
/// implicitly, until it reaches the friction limit; past it the force is held at the limit.
/// </summary>
public struct WheelSpin
{
    /// <summary>Spin at the start of the step, rad/s.</summary>
    public float Omega0;

    /// <summary>Spin inertia, reflected engine included, kg·m².</summary>
    public float Inertia;

    public float Radius;

    /// <summary>Slip force per m/s of slip velocity, N·s/m; 0 in the air.</summary>
    public float Stiffness;

    /// <summary>Ground velocity of the contact along the wheel's heading, m/s.</summary>
    public float ForwardVelocity;

    /// <summary>Largest slip force the tire takes, N.</summary>
    public float Limit;

    /// <summary>Torque opposing the spin (brakes, rolling resistance, bearings), N·m: slows it, never reverses it.</summary>
    public float Resist;

    /// <summary>The slip force is held at <see cref="SaturatedForce"/>.</summary>
    public bool Saturated;

    public float SaturatedForce;

    public readonly float Mass(float dt) => Inertia + (Saturated ? 0f : dt * Radius * Radius * Stiffness);

    public readonly float Bias(float dt) =>
        (Inertia * Omega0) + (dt * Radius * (Saturated ? -SaturatedForce : Stiffness * ForwardVelocity));

    /// <summary>Slip force on the ground at spin <paramref name="omega"/>, N.</summary>
    public readonly float Force(float omega) => Saturated ? SaturatedForce : Stiffness * ((omega * Radius) - ForwardVelocity);

    /// <summary>
    /// Holds the slip force at the limit, on the side of the slip, when <paramref name="omega"/> asks
    /// for more than the tire takes; releases it when it asks for less. True when that changed.
    /// </summary>
    public bool UpdateSaturation(float omega)
    {
        if (Stiffness <= 0f)
        {
            return false;
        }

        var linear = Stiffness * ((omega * Radius) - ForwardVelocity);
        if (MathF.Abs(linear) > Limit)
        {
            var force = MathF.CopySign(Limit, linear);
            if (Saturated && force == SaturatedForce)
            {
                return false;
            }

            Saturated = true;
            SaturatedForce = force;
            return true;
        }

        if (!Saturated)
        {
            return false;
        }

        Saturated = false;
        return true;
    }
}

/// <summary>
/// Splits the drive torque between the wheels and solves their spins together, over one step. The
/// engine drives a root shaft (its inertia reflected there) whose speed is the driven wheels' mean
/// spin. Each axle's two wheels sit at <c>2a</c> and <c>2a + 1</c>.
/// <list type="bullet">
/// <item>Open differential: both wheels get the same torque, so the wheel with the least grip limits
/// both; a wheel in the air takes almost nothing and the axle stops pushing.</item>
/// <item>Locked differential: both wheels spin together, each takes the torque its grip holds.</item>
/// <item>Open centre: the driven axles get the same torque.</item>
/// <item>Locked centre (part-time transfer case): the driven axles' mean spins are equal, so an axle
/// short of grip passes the rest of the torque to the others.</item>
/// </list>
/// Tire saturation is solved by passes: each one re-checks every wheel (held at the limit on the
/// side of its slip, or released), until none changes or the pass budget runs out. Pure arithmetic on
/// spans: allocation-free.
/// </summary>
public static class Driveline
{
    /// <summary>
    /// Solves <paramref name="omega"/> (rad/s) and the driveline torque <paramref name="torque"/> (N·m)
    /// of every wheel; <paramref name="wheels"/> come back with their saturation state set.
    /// <paramref name="driveTorque"/>: engine torque at the wheels; <paramref name="rootInertia"/>:
    /// engine inertia seen there (0 while the torque converter slips); <paramref name="rootOmega"/>:
    /// the driven wheels' mean spin at the start of the step.
    /// </summary>
    public static void Solve(
        Span<WheelSpin> wheels,
        ReadOnlySpan<bool> axleDriven,
        bool lockAxles,
        bool lockCentre,
        float driveTorque,
        float rootInertia,
        float rootOmega,
        float dt,
        Span<float> omega,
        Span<float> torque)
    {
        var drivenAxles = 0;
        foreach (var driven in axleDriven)
        {
            drivenAxles += driven ? 1 : 0;
        }

        var coupled = lockCentre && drivenAxles > 1;
        for (var pass = 0; pass < MaxPasses(wheels.Length); pass++)
        {
            var common = coupled ? CommonSpin(wheels, axleDriven, lockAxles, driveTorque, rootInertia, rootOmega, dt) : 0f;
            var even = coupled ? 0f : EvenAxleTorque(wheels, axleDriven, drivenAxles, lockAxles, driveTorque, rootInertia, rootOmega, dt);
            for (var a = 0; a < axleDriven.Length; a++)
            {
                var axleTorque = 0f;
                if (axleDriven[a])
                {
                    if (coupled)
                    {
                        AxleTerms(wheels, a, lockAxles, dt, out var bias, out var compliance);
                        axleTorque = (common - bias) / (dt * compliance);
                    }
                    else
                    {
                        axleTorque = even;
                    }
                }

                SolveAxle(wheels, a, axleDriven[a] && lockAxles, axleTorque, dt, omega, torque);
            }

            var changed = false;
            for (var i = 0; i < wheels.Length; i++)
            {
                changed |= wheels[i].UpdateSaturation(omega[i]);
            }

            if (!changed)
            {
                break;
            }
        }

        for (var a = 0; a < axleDriven.Length; a++)
        {
            ApplyResistance(wheels, a, axleDriven[a] && lockAxles, dt, omega);
        }
    }

    /// <summary>Pass budget: enough for every wheel to saturate, and some to settle a sign or a release.</summary>
    private static int MaxPasses(int wheels) => (2 * wheels) + 1;

    /// <summary>
    /// Open centre: torque of each driven axle. The root spins at the axles' mean spin,
    /// <c>B + dt·G·τ</c> for a total torque <c>τ</c>, and takes the engine torque minus <c>τ</c>.
    /// </summary>
    private static float EvenAxleTorque(
        Span<WheelSpin> wheels, ReadOnlySpan<bool> axleDriven, int drivenAxles, bool lockAxles, float driveTorque, float rootInertia, float rootOmega, float dt)
    {
        if (drivenAxles == 0)
        {
            return 0f;
        }

        var b = 0f;
        var g = 0f;
        for (var a = 0; a < axleDriven.Length; a++)
        {
            if (axleDriven[a])
            {
                AxleTerms(wheels, a, lockAxles, dt, out var bias, out var compliance);
                b += bias;
                g += compliance;
            }
        }

        b /= drivenAxles;
        g /= drivenAxles * drivenAxles;
        var total = ((dt * driveTorque) - (rootInertia * (b - rootOmega))) / (dt * (1f + (rootInertia * g)));
        return total / drivenAxles;
    }

    /// <summary>Locked centre: spin shared by the root and every driven axle's mean.</summary>
    private static float CommonSpin(
        Span<WheelSpin> wheels, ReadOnlySpan<bool> axleDriven, bool lockAxles, float driveTorque, float rootInertia, float rootOmega, float dt)
    {
        // Each axle: mean spin = bias + dt·compliance·axle torque; the root takes the engine torque
        // minus the axle torques.
        var sum = (rootInertia * rootOmega) + (dt * driveTorque);
        var stiffness = rootInertia;
        for (var a = 0; a < axleDriven.Length; a++)
        {
            if (axleDriven[a])
            {
                AxleTerms(wheels, a, lockAxles, dt, out var bias, out var compliance);
                sum += bias / compliance;
                stiffness += 1f / compliance;
            }
        }

        return sum / stiffness;
    }
    /// <summary>Axle mean spin as <c>bias + dt·compliance·axle torque</c>.</summary>
    private static void AxleTerms(Span<WheelSpin> wheels, int a, bool locked, float dt, out float bias, out float compliance)
    {
        ref readonly var l = ref wheels[2 * a];
        ref readonly var r = ref wheels[(2 * a) + 1];
        var ml = l.Mass(dt);
        var mr = r.Mass(dt);
        if (locked)
        {
            bias = (l.Bias(dt) + r.Bias(dt)) / (ml + mr);
            compliance = 1f / (ml + mr);
        }
        else
        {
            bias = 0.5f * ((l.Bias(dt) / ml) + (r.Bias(dt) / mr));
            compliance = 0.25f * ((1f / ml) + (1f / mr));
        }
    }

    private static void SolveAxle(Span<WheelSpin> wheels, int a, bool locked, float axleTorque, float dt, Span<float> omega, Span<float> torque)
    {
        var il = 2 * a;
        var ir = il + 1;
        var ml = wheels[il].Mass(dt);
        var mr = wheels[ir].Mass(dt);
        var bl = wheels[il].Bias(dt);
        var br = wheels[ir].Bias(dt);
        if (locked)
        {
            var spin = (bl + br + (dt * axleTorque)) / (ml + mr);
            omega[il] = spin;
            omega[ir] = spin;
            torque[il] = ((ml * spin) - bl) / dt;
            torque[ir] = axleTorque - torque[il];
        }
        else
        {
            torque[il] = 0.5f * axleTorque;
            torque[ir] = 0.5f * axleTorque;
            omega[il] = (bl + (dt * torque[il])) / ml;
            omega[ir] = (br + (dt * torque[ir])) / mr;
        }
    }

    /// <summary>Brakes and rolling resistance last, so they never reverse a spin; a locked axle slows as one.</summary>
    private static void ApplyResistance(Span<WheelSpin> wheels, int a, bool locked, float dt, Span<float> omega)
    {
        var il = 2 * a;
        var ir = il + 1;
        if (locked)
        {
            var decrease = dt * (wheels[il].Resist + wheels[ir].Resist) / (wheels[il].Mass(dt) + wheels[ir].Mass(dt));
            omega[il] = TireModel.ApplyResistance(omega[il], decrease);
            omega[ir] = omega[il];
        }
        else
        {
            omega[il] = TireModel.ApplyResistance(omega[il], dt * wheels[il].Resist / wheels[il].Mass(dt));
            omega[ir] = TireModel.ApplyResistance(omega[ir], dt * wheels[ir].Resist / wheels[ir].Mass(dt));
        }
    }
}
