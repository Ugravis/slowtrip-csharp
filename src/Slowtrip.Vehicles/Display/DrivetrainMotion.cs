using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.Vehicles.Display;

/// <summary>
/// How far each shaft of one vehicle (numbered as in <see cref="DrivetrainLayout"/>) and its fan have turned, frame
/// after frame. A shaft follows its wheels while the engine drives them and stands still otherwise: an axle left out
/// of two-wheel drive has free-wheeling hubs. Allocation-free after construction.
/// </summary>
public sealed class DrivetrainMotion
{
    /// <summary>Shafts turning slower than the first show their stripes whole, faster than the second not at all, rad/s:
    /// past it, stripes seen at 60 fps would seem to turn backwards.</summary>
    private const float StripesFrom = 30f;
    private const float StripesTo = 80f;

    // The fan turns far slower than the real one, whose blades would flicker on screen.
    private const float FanIdle = 4f; // rad/s, engine at rest...
    private const float FanRange = 12f; // ...and added at its rev limiter.

    private const float FanResponse = 3f; // 1/s: it winds up with the starter and runs down with the engine.

    private readonly DrivetrainLayout _layout;
    private readonly float[] _angles;
    private readonly float[] _spins; // Of each wheel, last frame.
    private bool _started;
    private float _fanSpeed; // rad/s

    public DrivetrainMotion(DrivetrainLayout layout, int wheels)
    {
        _layout = layout;
        _angles = new float[layout.ShaftCount];
        _spins = new float[wheels];
    }

    /// <summary>Angle of each shaft about its axis, rad.</summary>
    public ReadOnlySpan<float> Angles => _angles;

    public float FanAngle { get; private set; }

    /// <summary>Is the axle turned by the engine: always, or now that four-wheel drive is on.</summary>
    public static bool IsDriven(Vehicle vehicle, int axle) => vehicle.Definition.Axles[axle].Driven || vehicle.FourWheelDrive;

    /// <summary>How much of a shaft's stripes shows when it turns at <paramref name="speed"/> rad/s, 0 to 1.</summary>
    public static float StripeVisibility(float speed) => 1f - Math.Clamp((MathF.Abs(speed) - StripesFrom) / (StripesTo - StripesFrom), 0f, 1f);

    /// <summary>Turns everything to the wheels' pose <paramref name="wheels"/>, <paramref name="dt"/> seconds after the last frame.</summary>
    public void Update(Vehicle vehicle, ReadOnlySpan<WheelPose> wheels, float dt)
    {
        var d = vehicle.Definition;
        var final = d.Powertrain.FinalDrive;
        var input = 0f;
        var driven = 0;
        for (var a = 0; a < d.Axles.Length; a++)
        {
            var left = Turned(a * 2, wheels);
            var right = Turned((a * 2) + 1, wheels);
            if (!IsDriven(vehicle, a))
            {
                continue;
            }

            var shaft = (left + right) * 0.5f * final;
            for (var i = 0; i < d.Axles.Length; i++) // Its own, and those that only pass its power on.
            {
                if (_layout.TurnsWith(i, vehicle.FourWheelDrive) == a)
                {
                    Turn(i, shaft);
                }
            }

            if (_layout.HingeShaft >= 0 && _layout.TurnsWith(_layout.HingeShaft, vehicle.FourWheelDrive) == a)
            {
                Turn(_layout.HingeShaft, shaft);
            }

            Turn(_layout.HalfShaft(a * 2), left);
            Turn(_layout.HalfShaft((a * 2) + 1), right);
            input += shaft;
            driven++;
        }

        Turn(_layout.InputShaft, input / Math.Max(driven, 1) * RangeRatio(vehicle));
        _started = true;
        var fan = vehicle.EngineRunning ? FanIdle + (FanRange * vehicle.EngineRpm / d.Powertrain.MaxRpm)
            : vehicle.Cranking ? FanIdle * vehicle.IgnitionProgress
            : 0f;
        _fanSpeed += (fan - _fanSpeed) * MathF.Min(1f, dt * FanResponse);
        FanAngle = Wrap(FanAngle + (dt * _fanSpeed));
    }

    /// <summary>Speed of a shaft, rad/s.</summary>
    public float Speed(Vehicle vehicle, int shaft)
    {
        var d = vehicle.Definition;
        var wheels = vehicle.Wheels;
        var final = d.Powertrain.FinalDrive;
        if (shaft >= d.Axles.Length && shaft < _layout.InputShaft)
        {
            return wheels[shaft - d.Axles.Length].AngularVelocity;
        }

        if (shaft != _layout.InputShaft)
        {
            shaft = _layout.TurnsWith(shaft, vehicle.FourWheelDrive) is >= 0 and var axle ? axle : _layout.AxleOf(shaft);
            return (wheels[shaft * 2].AngularVelocity + wheels[(shaft * 2) + 1].AngularVelocity) * 0.5f * final;
        }

        var sum = 0f;
        var driven = 0;
        for (var a = 0; a < d.Axles.Length; a++)
        {
            if (IsDriven(vehicle, a))
            {
                sum += Speed(vehicle, a);
                driven++;
            }
        }

        return sum / Math.Max(driven, 1) * RangeRatio(vehicle);
    }

    /// <summary>Low range: the transfer case slows what comes out of it.</summary>
    private static float RangeRatio(Vehicle vehicle) => vehicle.LowRange ? vehicle.Definition.Driveline.LowRangeRatio : 1f;

    private void Turn(int shaft, float by) => _angles[shaft] = Wrap(_angles[shaft] + by);

    private static float Wrap(float angle) => MathF.IEEERemainder(angle, MathF.Tau);

    /// <summary>What a wheel turned since the last frame. Its angle jumps back by whole turns now and then (<see cref="Vehicle.SpinWrap"/>).</summary>
    private float Turned(int wheel, ReadOnlySpan<WheelPose> wheels)
    {
        var spin = wheels[wheel].Spin;
        var by = _started ? MathF.IEEERemainder(spin - _spins[wheel], Vehicle.SpinWrap) : 0f;
        _spins[wheel] = spin;
        return by;
    }
}
