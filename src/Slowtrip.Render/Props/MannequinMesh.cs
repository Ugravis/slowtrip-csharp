using System.Numerics;

namespace Slowtrip.Render.Props;

/// <summary>
/// Blocky 1.80 m reference human: box legs, torso, arms and neck, smooth-shaded sphere head. Feet on
/// the ground at the anchor, facing +Z. Proportions in meters.
/// </summary>
public static class MannequinMesh
{
    public const float Height = 1.80f;

    private const float LegWidth = 0.16f;
    private const float LegGap = 0.03f;
    private const float LegDepth = 0.16f;
    private const float HipHeight = 0.82f;

    private const float TorsoWidth = 0.40f;
    private const float TorsoDepth = 0.22f;
    private const float ShoulderHeight = 1.47f;

    private const float ArmWidth = 0.12f;
    private const float ArmDepth = 0.14f;
    private const float ArmLength = 0.72f;

    private const float NeckWidth = 0.10f;
    private const float NeckHeight = 0.08f;

    private const float HeadRadius = (Height - ShoulderHeight - NeckHeight) * 0.5f;
    private const int HeadRings = 8;
    private const int HeadSegments = 14;

    public static readonly Vector3 DefaultColor = new(0.78f, 0.32f, 0.66f); // Pink-violet.

    public static int VertexCount => (6 * PropMeshBuilder.BoxVertexCount) + PropMeshBuilder.SphereVertexCount(HeadRings, HeadSegments);

    /// <param name="feet">Ground point between the feet, in world space.</param>
    public static void Build(ref PropMeshBuilder builder, Vector3 feet, Vector3 color)
    {
        // Legs.
        var legX = (LegGap * 0.5f) + (LegWidth * 0.5f);
        AddBox(ref builder, feet, new Vector3(-legX, HipHeight * 0.5f, 0f), new Vector3(LegWidth, HipHeight, LegDepth), color);
        AddBox(ref builder, feet, new Vector3(legX, HipHeight * 0.5f, 0f), new Vector3(LegWidth, HipHeight, LegDepth), color);

        // Torso, arms hanging against its sides from the shoulders.
        var torsoHeight = ShoulderHeight - HipHeight;
        AddBox(ref builder, feet, new Vector3(0f, HipHeight + (torsoHeight * 0.5f), 0f), new Vector3(TorsoWidth, torsoHeight, TorsoDepth), color);
        var armX = (TorsoWidth + ArmWidth) * 0.5f;
        var armY = ShoulderHeight - 0.02f - (ArmLength * 0.5f);
        AddBox(ref builder, feet, new Vector3(-armX, armY, 0f), new Vector3(ArmWidth, ArmLength, ArmDepth), color);
        AddBox(ref builder, feet, new Vector3(armX, armY, 0f), new Vector3(ArmWidth, ArmLength, ArmDepth), color);

        // Neck and head: the top of the head is exactly at Height.
        AddBox(ref builder, feet, new Vector3(0f, ShoulderHeight + (NeckHeight * 0.5f), 0f), new Vector3(NeckWidth, NeckHeight, NeckWidth), color);
        builder.AddSphere(feet + new Vector3(0f, Height - HeadRadius, 0f), HeadRadius, HeadRings, HeadSegments, color);
    }

    private static void AddBox(ref PropMeshBuilder builder, Vector3 feet, Vector3 center, Vector3 size, Vector3 color)
    {
        var half = size * 0.5f;
        builder.AddBox(feet + center - half, feet + center + half, color);
    }
}
