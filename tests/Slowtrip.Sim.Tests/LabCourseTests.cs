using System.Numerics;
using Slowtrip.Sim.Anchors;
using Slowtrip.Sim.Courses;
using Slowtrip.Sim.Terrain;
using Xunit;

namespace Slowtrip.Sim.Tests;

public class LabCourseTests
{
    private static readonly TerrainSettings Settings = TerrainSettings.Lab;

    // About the spawn the Lab map gets once grown around its parking row.
    private static readonly LabCourse Course = LabCourse.Build(new SpawnZone(Settings.SpawnCenter, new Vector2(22f, 14f)), TerrainSettings.LabGroundHeight);

    [Fact]
    public void Build_EveryStation_IsLaidOutInItsOwnSlot()
    {
        var stations = Course.Stations;
        Assert.Equal(Enum.GetValues<StationId>().Length, stations.Length);
        for (var i = 0; i < stations.Length; i++)
        {
            Assert.Equal((StationId)i, stations[i].Id);
            Assert.Equal(1f, stations[i].Heading.Length(), precision: 4);
        }
    }

    [Fact]
    public void Build_Geometry_StaysInsideTheMap()
    {
        const float Margin = 5f;
        foreach (var mesh in Course.Solids)
        {
            AssertInside(mesh);
        }

        AssertInside(Course.Paint);
        foreach (var station in Course.Stations)
        {
            Assert.InRange(station.Entry.X, Margin, Settings.WorldSizeX - Margin);
            Assert.InRange(station.Entry.Z, Margin, Settings.WorldSizeZ - Margin);
        }

        static void AssertInside(CourseMesh mesh)
        {
            foreach (var v in mesh.Vertices)
            {
                Assert.InRange(v.Position.X, Margin, Settings.WorldSizeX - Margin);
                Assert.InRange(v.Position.Z, Margin, Settings.WorldSizeZ - Margin);
            }
        }
    }

    [Fact]
    public void Locate_AtAndAheadOfEachEntry_FindsThatStation()
    {
        foreach (var station in Course.Stations)
        {
            var entry = new Vector2(station.Entry.X, station.Entry.Z);
            Assert.Equal((int)station.Id, Course.Locate(entry));
            Assert.Equal((int)station.Id, Course.Locate(entry + (station.Heading * 20f)));
        }
    }

    [Fact]
    public void Locate_OnTheSpawn_FindsNothing() =>
        Assert.Equal(-1, Course.Locate(Settings.SpawnCenter));

    [Fact]
    public void MountainRoad_NeverCrossesAnotherStation()
    {
        var stations = Course.Stations;
        foreach (var p in Course.Road.Points)
        {
            for (var i = 0; i < stations.Length; i++)
            {
                if (stations[i].Id != StationId.MountainRoad)
                {
                    Assert.False(stations[i].Area.Contains(p), $"Road point {p} inside {stations[i].Id}.");
                }
            }
        }
    }

    [Fact]
    public void MountainRoad_RadiiTightenFrom80To12()
    {
        var radii = Course.Road.Segments.Where(s => s.Radius > 0f).Select(s => s.Radius).ToArray();
        Assert.Equal(80f, radii.Max());
        Assert.Equal(12f, radii.Min());
        Assert.Equal(4, Course.Road.Segments.Count(s => s.Radius <= 20f && MathF.Abs(MathF.Abs(s.Angle) - MathF.PI) < 1e-3f)); // Hairpins.
    }

    [Theory]
    [InlineData(StationId.SteppedRamp)]
    [InlineData(StationId.ContinuousRamp)]
    [InlineData(StationId.SideSlope)]
    [InlineData(StationId.Ditches)]
    [InlineData(StationId.Washboard)]
    [InlineData(StationId.RoughGround)]
    [InlineData(StationId.HardGround)]
    [InlineData(StationId.Winching)]
    public void Solids_SeenFromAbove_ShowTheirFrontFaces(StationId id)
    {
        // A wheel ray going down must meet a front face first: triangles wound counter-clockwise from above.
        var station = Course.Stations[(int)id];
        var mesh = Course.Solids[(int)id];
        var hits = 0;
        for (var d = 12f; d < 150f; d += 3.1f)
        {
            var p = new Vector2(station.Entry.X, station.Entry.Z) + (station.Heading * d);
            if (TopTriangleNormal(mesh, p, out var normal))
            {
                hits++;
                Assert.True(normal.Y > 0f, $"{id}: back face on top at {p}.");
            }
        }

        Assert.True(hits > 10, $"{id}: only {hits} hits.");
    }

    [Fact]
    public void Build_TriangleBudget_StaysModest()
    {
        var triangles = Course.Paint.TriangleCount;
        foreach (var mesh in Course.Solids)
        {
            triangles += mesh.TriangleCount;
        }

        Assert.InRange(triangles, 10_000, 400_000);
    }

    [Fact]
    public void Build_Cones_ThreeGatesAndTenSlalom()
    {
        Assert.Equal(34, Course.Cones.Count);
        // Inside the painted lane: within half a lane width of the station's axis.
        var station = Course.Stations[(int)StationId.LaneChange];
        var frame = new CourseFrame(new Vector2(station.Entry.X, station.Entry.Z), station.Heading, 0f);
        Assert.All(Course.Cones, c => Assert.InRange(frame.ToLocal(new Vector2(c.X, c.Z)).X, -LabCourse.LaneWidth * 0.5f, LabCourse.LaneWidth * 0.5f));
    }

    [Fact]
    public void Ramps_ReachTheirSpecifiedSummits()
    {
        static float Top(CourseMesh mesh) => mesh.Vertices.ToArray().Max(v => v.Position.Y);
        Assert.Equal(23.65f, Top(Course.Solids[(int)StationId.SteppedRamp]), precision: 2);
        Assert.Equal(26.52f, Top(Course.Solids[(int)StationId.ContinuousRamp]), precision: 2);
    }

    [Fact]
    public void Solids_NeverLieOnTheGround()
    {
        // A face flush with the floor flickers against it: tops either stand clear or plunge below.
        foreach (var mesh in Course.Solids)
        {
            var vertices = mesh.Vertices;
            var indices = mesh.Indices;
            for (var k = 0; k < indices.Length; k += 3)
            {
                var flush = true;
                for (var j = 0; j < 3; j++)
                {
                    flush &= MathF.Abs(vertices[indices[k + j]].Position.Y) < 0.003f;
                }

                Assert.False(flush, $"Face flush with the floor at {vertices[indices[k]].Position}.");
            }
        }
    }

    [Fact]
    public void MountainRoad_EndsOnItsStartLineBesideTheEntry()
    {
        var station = Course.Stations[(int)StationId.MountainRoad];
        var frame = new CourseFrame(new Vector2(station.Entry.X, station.Entry.Z), station.Heading, 0f);
        var end = frame.ToLocal(Course.Road.End);
        Assert.Equal(LabCourse.EntryRunUp, end.Y, precision: 1); // On the start line.
        Assert.InRange(end.X, 15f, 50f); // To the left, beside the entry.
        Assert.True(Vector2.Dot(Course.Road.Headings[^1], station.Heading) < -0.99f); // Coming back.
    }

    [Fact]
    public void Winching_IsLeftOfTheSpawn_WithEveryKindOfAnchor()
    {
        var station = Course.Stations[(int)StationId.Winching];
        Assert.True(station.Entry.X > Settings.SpawnCenter.X + 11f); // Facing the lanes (+Z), +X is left.
        Assert.InRange(MathF.Abs(station.Entry.Z - Settings.SpawnCenter.Y), 0f, 15f);
        var kinds = new HashSet<AnchorKind>();
        foreach (var anchor in Course.Anchors)
        {
            if (anchor.Offered && station.Area.Contains(new Vector2(anchor.Position.X, anchor.Position.Z)))
            {
                kinds.Add(anchor.Kind);
            }
        }

        Assert.Equal(Enum.GetValues<AnchorKind>().Length, kinds.Count);
    }

    [Fact]
    public void Anchors_Offered_AreSpacedOut_AndBollardsAllAre()
    {
        AnchorPoint[] anchors = [.. Course.Anchors];
        Assert.Contains(anchors, a => !a.Offered);
        Assert.All(anchors, a => Assert.True(a.Offered || !a.IsBuilt));
        AnchorPoint[] offered = [.. anchors.Where(a => a.Offered)];
        for (var i = 0; i < offered.Length; i++)
        {
            for (var j = 0; j < i; j++)
            {
                Assert.True(Vector3.Distance(offered[i].Position, offered[j].Position) >= AnchorField.Spacing);
            }
        }
    }

    [Fact]
    public void Stations_WinchingArea_CrossesNoLane()
    {
        var area = Course.Stations[(int)StationId.Winching].Area;
        for (var i = 0; i < Course.Solids.Length; i++)
        {
            foreach (var v in Course.Solids[i].Vertices)
            {
                Assert.Equal(i == (int)StationId.Winching, area.Contains(new Vector2(v.Position.X, v.Position.Z)));
            }
        }
    }

    [Fact]
    public void Build_IsDeterministic()
    {
        var other = LabCourse.Build(new SpawnZone(Settings.SpawnCenter, new Vector2(22f, 14f)), TerrainSettings.LabGroundHeight);
        for (var i = 0; i < Course.Solids.Length; i++)
        {
            Assert.Equal(Course.Solids[i].VertexCount, other.Solids[i].VertexCount);
            if (Course.Solids[i].VertexCount > 0)
            {
                Assert.Equal(Course.Solids[i].Vertices[^1], other.Solids[i].Vertices[^1]);
            }
        }
    }

    /// <summary>Winding normal of the highest triangle under <paramref name="p"/>.</summary>
    private static bool TopTriangleNormal(CourseMesh mesh, Vector2 p, out Vector3 normal)
    {
        var best = float.MinValue;
        normal = default;
        var vertices = mesh.Vertices;
        var indices = mesh.Indices;
        for (var k = 0; k < indices.Length; k += 3)
        {
            var a = vertices[indices[k]].Position;
            var b = vertices[indices[k + 1]].Position;
            var c = vertices[indices[k + 2]].Position;
            var n = Vector3.Cross(b - a, c - a);
            if (MathF.Abs(n.Y) < 1e-6f)
            {
                continue; // Vertical: a ray going down slides along it.
            }

            // Barycentric in XZ.
            var v0 = new Vector2(b.X - a.X, b.Z - a.Z);
            var v1 = new Vector2(c.X - a.X, c.Z - a.Z);
            var v2 = new Vector2(p.X - a.X, p.Y - a.Z);
            var det = (v0.X * v1.Y) - (v1.X * v0.Y);
            var s = ((v2.X * v1.Y) - (v1.X * v2.Y)) / det;
            var t = ((v0.X * v2.Y) - (v2.X * v0.Y)) / det;
            if (s < 0f || t < 0f || s + t > 1f)
            {
                continue;
            }

            var y = a.Y + (s * (b.Y - a.Y)) + (t * (c.Y - a.Y));
            if (y > best)
            {
                best = y;
                normal = n;
            }
        }

        return best > float.MinValue;
    }
}
