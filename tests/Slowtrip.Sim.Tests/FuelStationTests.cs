using System.Numerics;
using Slowtrip.Sim.Courses;
using Slowtrip.Sim.Interactables;
using Slowtrip.Sim.Terrain;
using Xunit;

namespace Slowtrip.Sim.Tests;

public class FuelStationTests
{
    [Fact]
    public void ToWorld_PutsTheFrontAlongTheHeading()
    {
        var station = FuelStation.Create(new Vector3(10f, 2f, 5f), Vector2.UnitX);
        var ahead = station.ToWorld(new Vector3(0f, 1f, -3f));
        Assert.Equal(0f, Vector3.Distance(new Vector3(13f, 3f, 5f), ahead), precision: 4);
    }

    [Fact]
    public void Solid_StandsOnTheGround_WithinItsBoxes()
    {
        var station = FuelStation.Create(Vector3.Zero, new Vector2(0f, -1f)); // Its own axes are the world's.
        var min = new Vector3(float.MaxValue);
        var max = new Vector3(float.MinValue);
        foreach (var vertex in FuelStation.BuildSolid(station).Vertices)
        {
            min = Vector3.Min(min, vertex.Position);
            max = Vector3.Max(max, vertex.Position);
        }

        Assert.Equal(0f, min.Y, precision: 4);
        Assert.Equal(-FuelStation.PumpHalfExtents.Z, min.Z, precision: 4);
        Assert.Equal(FuelStation.TankCenter.Z + FuelStation.TankRadius, max.Z, precision: 3);
        Assert.Equal(FuelStation.TankHalfLength, max.X, precision: 4);
        Assert.Equal(FuelStation.TankBoxCenter.Y + FuelStation.TankBoxHalfExtents.Y, max.Y, precision: 3);
    }

    [Fact]
    public void Texts_PointToTheLaneWithThePumpOnTheirSide()
    {
        var station = FuelStation.Create(Vector3.Zero, Vector2.UnitX);
        var right = FuelStation.Label(station, FuelStationText.FillerRight);
        var left = FuelStation.Label(station, FuelStationText.FillerLeft);
        Assert.True(Vector3.Dot(-right.Anchor, right.Right) > 1f); // The pump, at the origin, is on the reader's right.
        Assert.True(Vector3.Dot(-left.Anchor, left.Right) < -1f);
        Assert.True(Vector3.Dot(-right.Anchor, right.Up) > 9f); // And ahead.
    }

    /// <summary>Where the game puts it, on the Lab map.</summary>
    [Fact]
    public void LabGround_AroundThePump_HoldsNoStation()
    {
        var spawn = new SpawnZone(TerrainSettings.Lab.SpawnCenter, new Vector2(29f, 18f));
        var course = LabCourse.Build(spawn, TerrainSettings.LabGroundHeight);
        var pump = spawn.Center + new Vector2(-70f, -15f);
        for (var x = -11f; x <= 6.5f; x += 0.5f)
        {
            for (var z = -14f; z <= 10f; z += 0.5f)
            {
                Assert.Equal(-1, course.Locate(pump + new Vector2(x, z)));
            }
        }
    }
}
