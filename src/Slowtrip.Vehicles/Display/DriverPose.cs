using System.Numerics;
using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.Vehicles.Display;

/// <summary>An arm or a leg in vehicle space: shoulder, elbow, wrist, middle of the hand; or hip, knee, ankle, toes.</summary>
public readonly record struct LimbPose(Vector3 Root, Vector3 Joint, Vector3 End, Vector3 Tip);

/// <summary>
/// Joints of the driver at the wheel, in vehicle space, from the vehicle's definition and how far the steering
/// wheel is turned. Pure function, allocation-free.
/// </summary>
public readonly struct DriverPose
{
    private const float ToeReach = 0.15f; // Ankle to toes.
    private const float ArmReach = (SeatedBody.UpperArm + SeatedBody.Forearm) * 0.96f; // Shoulder to hand, at most.
    private const float ShoulderReach = 0.08f; // How far a shoulder comes forward.
    private const float FootSpread = 0.12f; // Feet either side of the seat's middle.

    private DriverPose(DriverDefinition driver, float wheelAngle, HandPose left, HandPose right)
    {
        Hip = driver.Hip;
        TorsoTop = driver.TorsoTop;
        Head = TorsoTop + new Vector3(0f, SeatedBody.HeadRise, 0f);
        LeftArm = Arm(driver, wheelAngle, left, -1f);
        RightArm = Arm(driver, wheelAngle, right, 1f);
        LeftLeg = Leg(driver, -1f);
        RightLeg = Leg(driver, 1f);
    }

    /// <summary>Limbs placed by something else than a seat and a steering wheel: see <see cref="CyclePose.Rider"/>.</summary>
    internal DriverPose(Vector3 hip, Vector3 torsoTop, Vector3 head, in LimbPose leftArm, in LimbPose rightArm, in LimbPose leftLeg, in LimbPose rightLeg, Vector3 gaze)
    {
        Hip = hip;
        TorsoTop = torsoTop;
        Head = head;
        LeftArm = leftArm;
        RightArm = rightArm;
        LeftLeg = leftLeg;
        RightLeg = rightLeg;
        Gaze = gaze;
    }

    public Vector3 Hip { get; }

    /// <summary>Base of the neck.</summary>
    public Vector3 TorsoTop { get; }

    /// <summary>Middle of the head.</summary>
    public Vector3 Head { get; }

    /// <summary>Where the head is turned; zero for a driver at a steering wheel. Not drawn yet: the head is a plain ball.</summary>
    public Vector3 Gaze { get; }

    public LimbPose LeftArm { get; }

    public LimbPose RightArm { get; }

    public LimbPose LeftLeg { get; }

    public LimbPose RightLeg { get; }

    /// <param name="wheelAngle">Turn of the steering wheel, radians; positive clockwise for the driver, to the right.</param>
    /// <param name="left">Hands, from <see cref="SteeringMotion"/>.</param>
    /// <param name="right"><inheritdoc cref="Place" path="/param[@name='left']"/></param>
    public static DriverPose Place(DriverDefinition driver, float wheelAngle, HandPose left, HandPose right) => new(driver, wheelAngle, left, right);

    private static LimbPose Arm(DriverDefinition driver, float wheelAngle, HandPose pose, float side)
    {
        var shoulder = driver.TorsoTop - (driver.BackDirection * SeatedBody.ShoulderDrop) + new Vector3(side * SeatedBody.ShoulderHalfWidth, 0f, 0f);
        var hand = SteeringGrip.Hand(driver, wheelAngle, pose, side);

        // The shoulder follows a far hand, so that the arm never locks straight.
        var toHand = hand - shoulder;
        var distance = toHand.Length();
        shoulder += toHand / distance * Math.Clamp(distance - ArmReach, 0f, ShoulderReach);
        var elbow = Bend(shoulder, ref hand, SeatedBody.UpperArm, SeatedBody.Forearm, new Vector3(side * 0.6f, -1f, 0.2f));
        var wrist = Vector3.Lerp(hand, elbow, SeatedBody.Hand / SeatedBody.Forearm); // In line: it never breaks.
        return new LimbPose(shoulder, elbow, wrist, hand);
    }

    private static LimbPose Leg(DriverDefinition driver, float side)
    {
        var hip = driver.Hip + new Vector3(side * SeatedBody.HipHalfWidth, 0f, 0f);
        var ankle = new Vector3(-driver.Offset + (side * FootSpread), driver.FloorHeight + SeatedBody.AnkleHeight, -driver.PedalForward);
        var knee = Bend(hip, ref ankle, SeatedBody.Thigh, SeatedBody.Shin, new Vector3(side * 0.15f, 1f, 0f));
        return new LimbPose(hip, knee, ankle, ankle + new Vector3(0f, 0.02f, -ToeReach));
    }

    /// <summary>
    /// Middle joint of a two-bone limb, bent towards <paramref name="pole"/>. An <paramref name="end"/> out of
    /// reach is brought back within it.
    /// </summary>
    internal static Vector3 Bend(Vector3 root, ref Vector3 end, float upper, float lower, Vector3 pole)
    {
        var axis = end - root;
        var length = axis.Length();
        var direction = axis / length;
        var reach = Math.Clamp(length, MathF.Abs(upper - lower) + 1e-3f, (upper + lower) * 0.999f);
        end = root + (direction * reach);
        var along = ((reach * reach) + (upper * upper) - (lower * lower)) / (2f * reach);
        var aside = MathF.Sqrt(MathF.Max((upper * upper) - (along * along), 0f));
        return root + (direction * along) + (Vector3.Normalize(pole - (direction * Vector3.Dot(pole, direction))) * aside);
    }
}
