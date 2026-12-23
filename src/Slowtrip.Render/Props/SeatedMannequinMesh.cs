using System.Numerics;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Display;

namespace Slowtrip.Render.Props;

/// <summary>The blocky human of <see cref="MannequinMesh"/>, seated at a steering wheel, limbs following a <see cref="DriverPose"/>.</summary>
public static class SeatedMannequinMesh
{
    /// <summary>Half the thickness of the torso: how far the backrest is behind the hips.</summary>
    public const float TorsoHalfDepth = 0.11f;

    private const float TorsoHalfWidth = 0.19f;
    private const float InsideCut = 0.1f; // Seen from the eyes, the torso stops this much short of the neck: the view would go through it.
    private const float PelvisDrop = 0.08f; // Below the hip joints.
    private const float UpperArmHalf = 0.05f;
    private const float ForearmHalf = 0.04f;
    private const float ThighHalf = 0.075f;
    private const float ShinHalf = 0.055f;
    private const float NeckHalf = 0.05f;
    private const int HeadRings = 8;
    private const int HeadSegments = 14;

    private static readonly Vector3 HandHalf = new(0.04f, 0.05f, 0.03f);
    private static readonly Vector3 FootHalf = new(0.045f, 0.13f, 0.035f);

    /// <summary>Torso and neck, then three boxes per limb.</summary>
    public static int VertexCount => (14 * PropMeshBuilder.BoxVertexCount) + PropMeshBuilder.SphereVertexCount(HeadRings, HeadSegments);

    /// <param name="world">Vehicle space to world.</param>
    /// <param name="fromInside">Seen from the eyes: neither head nor neck, and a lower torso.</param>
    public static void Add(ref PropMeshBuilder builder, in DriverPose pose, in Matrix4x4 world, Vector3 color, bool fromInside)
    {
        var up = Vector3.Normalize(pose.TorsoTop - pose.Hip);
        AddLimb(ref builder, pose.Hip - (up * PelvisDrop), fromInside ? pose.TorsoTop - (up * InsideCut) : pose.TorsoTop, TorsoHalfWidth, TorsoHalfDepth, 0f, color, world);
        AddArm(ref builder, pose.LeftArm, color, world);
        AddArm(ref builder, pose.RightArm, color, world);
        AddLeg(ref builder, pose.LeftLeg, color, world);
        AddLeg(ref builder, pose.RightLeg, color, world);
        if (!fromInside)
        {
            AddLimb(ref builder, pose.TorsoTop, pose.Head, NeckHalf, NeckHalf, 0f, color, world);
            builder.AddSphere(Vector3.Transform(pose.Head, world), SeatedBody.HeadRadius, HeadRings, HeadSegments, color);
        }
    }

    private static void AddArm(ref PropMeshBuilder builder, in LimbPose arm, Vector3 color, in Matrix4x4 world)
    {
        AddLimb(ref builder, arm.Root, arm.Joint, UpperArmHalf, UpperArmHalf, UpperArmHalf * 0.8f, color, world);
        AddLimb(ref builder, arm.Joint, arm.End, ForearmHalf, ForearmHalf, 0f, color, world);
        builder.AddBox(Along(arm.End, arm.Tip) * Matrix4x4.CreateTranslation(arm.Tip) * world, HandHalf, color);
    }

    private static void AddLeg(ref PropMeshBuilder builder, in LimbPose leg, Vector3 color, in Matrix4x4 world)
    {
        AddLimb(ref builder, leg.Root, leg.Joint, ThighHalf, ThighHalf, ThighHalf * 0.7f, color, world);
        AddLimb(ref builder, leg.Joint, leg.End, ShinHalf, ShinHalf, ShinHalf * 0.7f, color, world);
        builder.AddBox(Along(leg.End, leg.Tip) * Matrix4x4.CreateTranslation(Vector3.Lerp(leg.End, leg.Tip, 0.45f)) * world, FootHalf, color);
    }

    /// <summary>Box from <paramref name="a"/> to <paramref name="b"/>, <paramref name="overlap"/> past the end to close the joint.</summary>
    private static void AddLimb(ref PropMeshBuilder builder, Vector3 a, Vector3 b, float halfWidth, float halfDepth, float overlap, Vector3 color, in Matrix4x4 world)
    {
        var half = new Vector3(halfWidth, (Vector3.Distance(a, b) + overlap) * 0.5f, halfDepth);
        var center = ((a + b) * 0.5f) + (Vector3.Normalize(b - a) * (overlap * 0.5f));
        builder.AddBox(Along(a, b) * Matrix4x4.CreateTranslation(center) * world, half, color);
    }

    /// <summary>Rotation taking local Y onto the way from <paramref name="a"/> to <paramref name="b"/>, X staying across the vehicle.</summary>
    private static Matrix4x4 Along(Vector3 a, Vector3 b)
    {
        var y = Vector3.Normalize(b - a);
        var across = Vector3.UnitX - (y * y.X);
        var x = across.LengthSquared() > 1e-4f ? Vector3.Normalize(across) : Vector3.Normalize(Vector3.Cross(y, Vector3.UnitZ));
        var z = Vector3.Cross(x, y);
        return new Matrix4x4(x.X, x.Y, x.Z, 0f, y.X, y.Y, y.Z, 0f, z.X, z.Y, z.Z, 0f, 0f, 0f, 0f, 1f);
    }
}
