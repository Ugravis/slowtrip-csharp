using System.Numerics;
using Slowtrip.Gameplay.Geometry;
using Slowtrip.Gameplay.Interaction;
using Xunit;

namespace Slowtrip.Gameplay.Tests;

public class InteractionPickerTests
{
    private static readonly Vector3 Eye = new(0f, 1.7f, 0f);
    private static readonly Vector3 Half = new(0.96f, 0.7f, 2.7f);

    // Two pickups side by side along X, the player between them, 0.3 m from each.
    private static readonly OrientedBox Behind = new(new Vector3(0f, 1.2f, 0.3f + Half.X), Half, Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI * 0.5f));
    private static readonly OrientedBox Ahead = new(new Vector3(0f, 1.2f, -0.3f - Half.X), Half, Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI * 0.5f));

    [Fact]
    public void BackAgainstOneVehicle_LookingAtAnother_PicksTheOneLookedAt()
    {
        var picker = new InteractionPicker();
        Assert.Equal(1, picker.Update(Eye, -Vector3.UnitZ, [Behind, Ahead]));
    }

    [Fact]
    public void BackAgainstAVehicle_LookingAway_PicksNothing()
    {
        var picker = new InteractionPicker();
        Assert.Equal(-1, picker.Update(Eye, -Vector3.UnitZ, [Behind]));
    }

    [Fact]
    public void OutOfReach_IsNotPicked()
    {
        var far = Ahead with { Center = Ahead.Center - new Vector3(0f, 0f, 3f) };
        var picker = new InteractionPicker();
        Assert.Equal(-1, picker.Update(Eye, -Vector3.UnitZ, [far]));
    }

    [Fact]
    public void AimedVehicle_BeatsACloserOne_InTheCone()
    {
        var aimed = Ahead with { Center = Ahead.Center - new Vector3(0f, 0f, 0.9f) }; // Hit 1.2 m ahead.
        var near = new OrientedBox(new Vector3(0.4f, 1.5f, -1f), new Vector3(0.15f), Quaternion.Identity); // 0.9 m, 17° off.
        var picker = new InteractionPicker();
        Assert.Equal(1, picker.Update(Eye, -Vector3.UnitZ, [near, aimed]));
        Assert.Equal(0, picker.Update(Eye, -Vector3.UnitZ, [near])); // Alone, picked through the cone.
    }

    [Fact]
    public void Raycast_HitsTheNearFace()
    {
        var box = new OrientedBox(new Vector3(0f, 0f, -5f), Vector3.One, Quaternion.Identity);
        Assert.True(box.Raycast(Vector3.Zero, -Vector3.UnitZ, 10f, out var distance));
        Assert.Equal(4f, distance, precision: 4);
        Assert.False(box.Raycast(Vector3.Zero, Vector3.UnitZ, 10f, out _));
    }
}
