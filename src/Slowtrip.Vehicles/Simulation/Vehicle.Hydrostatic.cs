using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.Vehicles.Simulation;

/// <summary>
/// Hydrostatic transmission of a vehicle on wheels: one motor, through a gearbox of two ranges, on a shaft to every axle. The pump's stroke sets the speed of that
/// shaft, up or down: off the pedals it holds the vehicle back by itself. For that of belts, see <see cref="HydrostaticDemand"/>.
/// </summary>
public sealed partial class Vehicle
{
    private const float HydraulicGain = 12f; // 1/s at which the motor makes up for a speed that is not the one asked for.
    private const float MotorInertia = 600f; // kg·m² at the wheels: the motor, the gears and the oil. Wheels that spin all together do not run away within a step.

    private bool IsHydrostatic => Definition.Powertrain.Hydrostatic != null;

    /// <summary>Torque on the shaft to the axles, as seen at the wheels, N·m.</summary>
    /// <param name="meanOmega">Mean spin of the driven wheels, rad/s.</param>
    private float HydrostaticTorque(float meanOmega, float dt, out float reflected)
    {
        var d = Definition.Powertrain;
        var asked = HandbrakeEngaged || Brake > 0f ? 0f : _powertrain.Gear < 0 ? -Throttle : _powertrain.Gear > 0 ? Throttle : 0f;
        HydrostaticDrive.Step(ref _powertrain, ref _stroke, d, asked, MathF.Max(Throttle, WorkLoad > 0f ? 1f : 0f), dt);
        if (!EngineRunning || (WinchPulling && Controls.Drive == 0f) || Assist.Active)
        {
            reflected = 0f; // The oil goes round freely.
            return 0f;
        }

        reflected = MotorInertia;
        var top = HydrostaticDrive.TopSpeed(d, TransferRatio, _driveRadius);
        var fastest = BogieTracks is { On: true } tracks ? MathF.Min(top, tracks.Definition.MaxSpeed) : top;
        var target = Math.Clamp(_stroke * top, -fastest, fastest);
        var speed = meanOmega * _driveRadius;
        var most = 2f * HydrostaticDrive.MostPush(d, TransferRatio, MathF.Max(Definition.Driveline.LowRangeRatio, 1f), HydrostaticDrive.Power(_powertrain, d), speed, target, 2f * MathF.Abs(speed));
        return Math.Clamp((target - speed) * Mass * HydraulicGain, -most, most) * _driveRadius;
    }

    /// <summary>After the wheels took it: what the engine really gave.</summary>
    private void MeasureHydrostatic()
    {
        var power = 0f;
        for (var i = 0; i < _wheels.Length; i++)
        {
            power += _axleDriven[_layout[i].Axle] ? _spinTorque[i] * _spinOmega[i] : 0f;
        }

        HydrostaticDrive.Measure(ref _powertrain, Definition.Powertrain, MathF.Max(power, 0f), WorkLoad);
    }
}
