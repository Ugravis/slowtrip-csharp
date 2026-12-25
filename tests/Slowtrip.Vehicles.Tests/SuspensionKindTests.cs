using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Simulation;
using Xunit;

namespace Slowtrip.Vehicles.Tests;

/// <summary>What sets air and rubber springs apart from steel ones.</summary>
public class SuspensionKindTests
{
    [Theory]
    [InlineData(SpringKind.Coil)]
    [InlineData(SpringKind.Air)]
    [InlineData(SpringKind.RubberTorsion)]
    public void StaticFlex_IsTheInverseOfStaticForce(SpringKind kind)
    {
        var s = Spring(kind);
        foreach (var flex in (ReadOnlySpan<float>)[0.01f, 0.08f, 0.19f])
        {
            Assert.Equal(flex, Suspension.StaticFlex(s, Suspension.StaticForce(s, flex)), 1e-4f);
        }
    }

    [Theory]
    [InlineData(SpringKind.Air)]
    [InlineData(SpringKind.RubberTorsion)]
    public void ProgressiveSprings_StiffenAsTheyBend(SpringKind kind)
    {
        var s = Spring(kind);
        Assert.True(Suspension.StaticForce(s, 0.2f) > 2.2f * Suspension.StaticForce(s, 0.1f));
    }

    [Fact]
    public void Rubber_GivesBackLessThanItTakes()
    {
        var s = Spring(SpringKind.RubberTorsion);
        var up = Suspension.SpringForce(s, 0.1f, 0.05f);
        var down = Suspension.SpringForce(s, 0.1f, -0.05f);
        Assert.InRange(up / down, 1.3f, 1.4f);
    }

    [Theory]
    [InlineData("semi_curtain")]
    [InlineData("semi_mega")]
    [InlineData("trailer_central_axle")]
    public void AirSprings_HoldTheRideHeight_WhateverTheLoad(string id)
    {
        using var world = new TestWorld();
        var trailer = world.Spawn(TestWorld.LoadTrailer(id));
        world.Run(trailer, 5f);
        var empty = trailer.Wheels[2].SpringCompression;
        trailer.Cargo.FillTo(1f);
        world.Run(trailer, 6f);
        Assert.InRange(trailer.Wheels[2].Load / trailer.Layout[2].StaticLoad, 2f, 8f);
        Assert.InRange(trailer.Wheels[2].SpringCompression - empty, -0.015f, 0.015f);
    }

    /// <summary>The bar gives what is asked until one wheel carries the whole axle, whatever the side; never more.</summary>
    [Theory]
    [InlineData(1000f, 0f, 1000f)]
    [InlineData(50000f, 0f, 10000f)]
    [InlineData(-50000f, 0f, -10000f)]
    [InlineData(50000f, 5000f, 5000f)]
    [InlineData(50000f, 12000f, 0f)]
    public void BeamAntiRoll_StopsWhenTheAxleLiftsAWheel(float asked, float difference, float expected) =>
        Assert.Equal(expected, Suspension.BeamAntiRoll(asked, total: 10000f, difference, springRatio: 0.5f), 1e-2f);

    [Fact]
    public void RubberTorsionAxle_WheelsMoveOnTheirOwn_AndSinkUnderLoad()
    {
        using var world = new TestWorld();
        var trailer = world.Spawn(TestWorld.LoadTrailer("trailer_compact"));
        Assert.False(trailer.Definition.Axles[0].Suspension.IsBeam);
        world.Run(trailer, 4f);
        var empty = trailer.Wheels[0].SpringCompression;
        trailer.Cargo.FillTo(1f);
        world.Run(trailer, 4f);
        Assert.InRange(trailer.Wheels[0].SpringCompression - empty, 0.01f, 0.08f);
        Assert.True(trailer.AtRest);
    }

    private static SuspensionDefinition Spring(SpringKind kind) =>
        new() { Kind = SuspensionKind.Independent, Spring = kind, Stiffness = 50000f, Damping = 0f, Travel = 0.2f };
}
