using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.Vehicles.Simulation;

/// <summary>Per-step inputs of <see cref="TireModel.Solve"/>, in the contact frame.</summary>
public struct TireInput
{
    public float Load;

    /// <summary>Ground velocity of the contact point along the wheel's heading, m/s.</summary>
    public float ForwardVelocity;

    /// <summary>Ground velocity of the contact point to the wheel's right, m/s.</summary>
    public float SideVelocity;

    public float DriveTorque;

    /// <summary>Brake torque available (service + parking), N·m, opposing spin.</summary>
    public float BrakeTorque;

    /// <summary>Spin inertia, reflected driveline included.</summary>
    public float Inertia;

    public float Radius;

    /// <summary>Share of the body's effective mass sideways at this contact, kg.</summary>
    public float SideMass;
}

/// <summary>
/// Slip-based tire with a contact-patch spring at low speed.
/// <list type="bullet">
/// <item>Rolling: forces proportional to slip ratio and slip angle, capped by a friction circle
/// along the combined slip direction.</item>
/// <item>Slow or parked: the patch behaves as a stiff damped spring (static friction), so a braked
/// vehicle holds on a slope instead of creeping.</item>
/// <item>Wheel spin is integrated implicitly against the slip force: stable at any step size.</item>
/// </list>
/// Pure arithmetic: allocation-free.
/// </summary>
public static class TireModel
{
    private const float ReferenceSpeed = 2f; // Below it slip is measured against this speed: no singularity at rest.
    private const float StaticBelow = 0.3f; // Patch spring only.
    private const float SlipAbove = 2f; // Slip model only.
    private const float PatchStiffnessPerNewton = 40f; // N/m per N of load: saturates after ~2 cm.
    private const float PatchDampingRatio = 0.7f;
    private const float Gravity = 9.81f;

    /// <summary>Updates the wheel's spin and patch state; returns the forces on the chassis at the contact.</summary>
    public static void Solve(ref WheelState wheel, in TireInput input, TireDefinition tire, float dt, out float forceX, out float forceY)
    {
        var load = input.Load;
        var vx = input.ForwardVelocity;
        var vy = input.SideVelocity;
        var r = input.Radius;
        var inertia = input.Inertia;
        var limit = tire.Friction * load;
        var patchK = PatchStiffnessPerNewton * load;
        var patchC = 2f * PatchDampingRatio * MathF.Sqrt(patchK * load / Gravity);
        var speed = MathF.Sqrt((vx * vx) + (vy * vy));
        var blend = Math.Clamp((speed - StaticBelow) / (SlipAbove - StaticBelow), 0f, 1f);

        // Longitudinal: implicit spin update against the slip force a·(ωr - vx).
        var resist = input.BrakeTorque + (tire.RollingResistance * load * r);
        var a = tire.LongitudinalStiffness * load / MathF.Max(MathF.Abs(vx), ReferenceSpeed);
        var coupling = 1f + (dt * r * r * a / inertia);
        var omega = (wheel.AngularVelocity + (dt / inertia * (input.DriveTorque + (r * a * vx)))) / coupling;
        omega = ApplyResistance(omega, dt * resist / inertia / coupling);
        var fx = a * ((omega * r) - vx);
        if (MathF.Abs(fx) > limit)
        {
            fx = MathF.CopySign(limit, fx);
            omega = ApplyResistance(wheel.AngularVelocity + (dt / inertia * (input.DriveTorque - (r * fx))), dt * resist / inertia);
        }

        // Braked to a standstill: the patch spring holds, up to what the brakes and the tire can take.
        var locked = omega == 0f && input.BrakeTorque > 0f;
        if (locked && blend < 1f)
        {
            wheel.DeflectionX += vx * dt;
            var hold = MathF.Min(limit, (input.BrakeTorque + MathF.Abs(input.DriveTorque)) / r);
            var fs = Patch(ref wheel.DeflectionX, vx, patchK, patchC, hold);
            fx = Lerp(fs, fx, blend);
        }
        else
        {
            wheel.DeflectionX = 0f;
        }

        // Lateral: slip angle, capped so one step cannot reverse the side velocity.
        var slipAngle = MathF.Atan2(vy, MathF.Max(MathF.Abs(vx), ReferenceSpeed));
        var fy = -tire.LateralStiffness * load * slipAngle;
        var stop = MathF.Abs(vy) * input.SideMass / dt;
        fy = Math.Clamp(fy, -stop, stop);
        if (blend < 1f)
        {
            wheel.DeflectionY += vy * dt;
            var fs = Patch(ref wheel.DeflectionY, vy, patchK, patchC, limit);
            fy = Lerp(fs, fy, blend);
        }
        else
        {
            wheel.DeflectionY = 0f;
        }

        // Friction circle: a sliding tire pushes against its slip direction, so a locked or spinning
        // wheel keeps side grip in proportion to its side slip instead of losing it all.
        var total = MathF.Sqrt((fx * fx) + (fy * fy));
        if (total > limit)
        {
            var scale = limit / total;
            fx *= scale;
            fy *= scale;
            wheel.DeflectionY = Math.Clamp(wheel.DeflectionY, -MathF.Abs(fy) / patchK, MathF.Abs(fy) / patchK);
        }

        wheel.AngularVelocity = omega;
        wheel.SlipVelocity = (omega * r) - vx;
        forceX = fx;
        forceY = fy;
    }

    /// <summary>Free wheel in the air: drive and brakes only.</summary>
    public static void SpinFree(ref WheelState wheel, float driveTorque, float brakeTorque, float inertia, float dt)
    {
        const float BearingDrag = 5f; // N·m
        var omega = wheel.AngularVelocity + (dt * driveTorque / inertia);
        wheel.AngularVelocity = ApplyResistance(omega, dt * (brakeTorque + BearingDrag) / inertia);
        wheel.DeflectionX = 0f;
        wheel.DeflectionY = 0f;
        wheel.SlipVelocity = 0f;
    }

    /// <summary>Opposing torque: slows the spin, never reverses it.</summary>
    private static float ApplyResistance(float omega, float decrease) =>
        MathF.Abs(omega) <= decrease ? 0f : omega - MathF.CopySign(decrease, omega);

    /// <summary>Damped spring on the patch deflection; slides (deflection clamped) past <paramref name="limit"/>.</summary>
    private static float Patch(ref float deflection, float velocity, float stiffness, float damping, float limit)
    {
        var force = (-stiffness * deflection) - (damping * velocity);
        if (MathF.Abs(force) > limit)
        {
            force = MathF.CopySign(limit, force);
            deflection = Math.Clamp(deflection, -limit / stiffness, limit / stiffness);
        }

        return force;
    }

    private static float Lerp(float a, float b, float t) => a + ((b - a) * t);
}
