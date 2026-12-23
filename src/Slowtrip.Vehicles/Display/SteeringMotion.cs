namespace Slowtrip.Vehicles.Display;

/// <summary>A hand on the steering wheel.</summary>
/// <param name="Turn">Round the rim from its rest, nine or three o'clock, radians; positive clockwise for the driver.</param>
/// <param name="Lift">How far off the rim it is, 0 (holding) to 1.</param>
public readonly record struct HandPose(float Turn, float Lift);

/// <summary>
/// The steering wheel and the driver's hands as shown, frame after frame. The wheel follows the front wheels no
/// faster than arms turn it. While the driver steers, both hands turn with it; one about to run out of reach goes
/// back for a new grip while the other holds, always in the same time, never both at once. Once the driver stops,
/// the hands go back to rest and the wheel comes back by itself. Allocation-free.
/// </summary>
public struct SteeringMotion
{
    /// <summary>Fastest the wheel is shown turning, radians per second.</summary>
    public const float MaxWheelSpeed = 270f * Rad;

    /// <summary>Time a hand takes to go for a new grip, s.</summary>
    public const float RegripTime = 0.3f;

    private const float WheelResponse = 14f; // 1/s: softens starts and stops.
    private const float RestResponse = 8f; // 1/s, hands back to rest...
    private const float RestSpeed = 180f * Rad; // ...at most this fast.
    private const float LowerTime = 0.1f; // s, back onto the rim when the driver stops halfway.

    // Up the rim from a hand's rest, whichever side it is on; negative below.
    private const float ReleaseUp = 60f * Rad; // Pushed up past here, it lets go...
    private const float ReleaseDown = -20f * Rad; // ...or pulled down past here...
    private const float GripLow = -20f * Rad; // ...and takes the rim again there, with room to go up...
    private const float GripHigh = 50f * Rad; // ...or down.
    private const float WorthIt = 30f * Rad; // Left to turn, at least, to go for a new grip.
    private const float Rad = MathF.PI / 180f;

    private Hand _left;
    private Hand _right;

    /// <summary>Turn of the wheel, radians; positive clockwise for the driver, to the right.</summary>
    public float WheelAngle { get; private set; }

    public readonly HandPose Left => _left.Pose(-1f);

    public readonly HandPose Right => _right.Pose(1f);

    /// <summary>Another vehicle: the wheel as it is, hands at rest.</summary>
    public void Reset(float wheelAngle)
    {
        WheelAngle = wheelAngle;
        _left = default;
        _right = default;
    }

    /// <param name="target">Turn of the wheel the front wheels ask for, radians.</param>
    /// <param name="steering">The driver is steering: a key is held.</param>
    public void Update(float target, bool steering, float dt)
    {
        var turn = Ease(target - WheelAngle, WheelResponse, MaxWheelSpeed, dt);
        WheelAngle += turn;
        if (!steering)
        {
            _left.Rest(dt);
            _right.Rest(dt);
            return;
        }

        _left.Follow(turn, dt); // Clockwise takes the left hand up and the right one down.
        _right.Follow(-turn, dt);
        var left = target - WheelAngle;
        if (MathF.Abs(left) < WorthIt || _left.Moving || _right.Moving)
        {
            return;
        }

        // The one pulling down first: it has the least room.
        if (left > 0f)
        {
            _ = _right.TryRegrip(up: false) || _left.TryRegrip(up: true);
        }
        else
        {
            _ = _left.TryRegrip(up: false) || _right.TryRegrip(up: true);
        }
    }

    /// <summary>What is left to go, softened, and no faster than <paramref name="maxSpeed"/>.</summary>
    private static float Ease(float left, float response, float maxSpeed, float dt) =>
        Math.Clamp(left * (1f - MathF.Exp(-response * dt)), -maxSpeed * dt, maxSpeed * dt);

    private struct Hand
    {
        private float _up; // Radians up the rim from its rest.
        private float _lift;
        private float _from; // Of the move under way.
        private float _to;
        private float _time; // s left of it.

        public readonly bool Moving => _time > 0f;

        public readonly HandPose Pose(float side) => new(-side * _up, _lift);

        public void Follow(float up, float dt)
        {
            if (!Moving)
            {
                _up = Math.Clamp(_up + up, -SteeringGrip.MaxDown, SteeringGrip.MaxUp); // Farther, the rim slides.
                Lower(dt);
                return;
            }

            _time = MathF.Max(_time - dt, 0f);
            var t = 1f - (_time / RegripTime);
            _up = float.Lerp(_from, _to, t * t * (3f - (2f * t)));
            _lift = 4f * t * (1f - t);
        }

        public void Rest(float dt)
        {
            _time = 0f;
            _up += Ease(-_up, RestResponse, RestSpeed, dt);
            Lower(dt);
        }

        public bool TryRegrip(bool up)
        {
            if (up ? _up < ReleaseUp : _up > ReleaseDown)
            {
                return false;
            }

            _from = _up;
            _to = up ? GripLow : GripHigh;
            _time = RegripTime;
            return true;
        }

        private void Lower(float dt) => _lift = MathF.Max(_lift - (dt / LowerTime), 0f);
    }
}
