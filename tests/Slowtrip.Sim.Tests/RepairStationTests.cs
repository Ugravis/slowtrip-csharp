using System.Numerics;
using Slowtrip.Sim.Courses;
using Slowtrip.Sim.Interactables;
using Slowtrip.Sim.Terrain;
using Xunit;

namespace Slowtrip.Sim.Tests;

public class RepairStationTests
{
    [Fact]
    public void Boxes_StandOnTheGroundOrOnAnother_ClearOfTheBay()
    {
        foreach (var box in RepairStation.Boxes)
        {
            var bottom = box.Center.Y - box.HalfExtents.Y;
            var held = MathF.Abs(bottom) < 1e-4f;
            foreach (var other in RepairStation.Boxes)
            {
                held |= MathF.Abs(other.Center.Y + other.HalfExtents.Y - bottom) < 1e-4f;
            }

            Assert.True(held, $"Box at {box.Center} floats.");
            Assert.True(box.Center.Z - box.HalfExtents.Z > -RepairStation.BayNear + 0.5f);
        }
    }

    /// <summary>A 2 m wide vehicle parked anywhere along the middle of the bay is reached.</summary>
    [Fact]
    public void Reach_CoversTheBay()
    {
        var side = ((RepairStation.BayNear + RepairStation.BayFar) * 0.5f) - 1f;
        Assert.True(new Vector2(RepairStation.BayHalfLength - 2f, side).Length() < RepairStation.Reach);
    }

    /// <summary>Where the game puts it, on the Lab map: no course around, nor the fuel station's lanes.</summary>
    [Fact]
    public void LabGround_AroundIt_HoldsNoStation()
    {
        var spawn = new SpawnZone(TerrainSettings.Lab.SpawnCenter, new Vector2(29f, 18f));
        var course = LabCourse.Build(spawn, TerrainSettings.LabGroundHeight);
        var station = spawn.Center + new Vector2(-70f, 8f);
        for (var x = -5f; x <= 8f; x += 0.5f)
        {
            for (var z = -10f; z <= 10f; z += 0.5f)
            {
                Assert.Equal(-1, course.Locate(station + new Vector2(x, z)));
            }
        }

        Assert.True(8f - RepairStation.BayHalfLength - 2f > -15f + FuelStation.LaneHalfLength);
    }
}
