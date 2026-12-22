using Slowtrip.Sim.Anchors;
using System.Numerics;
using System.Text;
using Slowtrip.Sim.Terrain;

namespace Slowtrip.Sim.Courses;

/// <summary>Text painted on the ground: <see cref="Name"/> (localized by the caller) or a fixed <see cref="Text"/>.</summary>
/// <param name="Anchor">Centre of the text, in world space.</param>
/// <param name="Right">Unit reading direction.</param>
/// <param name="Up">Unit direction of the glyph tops, in the ground plane: away from the reader.</param>
/// <param name="MaxWidth">The text shrinks to fit, in meters.</param>
public readonly record struct CourseLabel(Vector3 Anchor, Vector3 Right, Vector3 Up, float Height, float MaxWidth, Vector3 Color, StationId? Name, byte[]? Text);

/// <summary>
/// Obstacle stations of the <see cref="MapKind.Lab"/> map, laid out around its spawn: parallel lanes
/// ahead (difficulty rising along each), a mountain road on their left, a winching area left of the spawn, a skid pad
/// and a long straight behind. Produces solid meshes (one per station, for collision and drawing), painted
/// markings, ground texts, cone positions and winch anchors. Deterministic. Built once per map: allocates.
/// </summary>
public sealed partial class LabCourse
{
    /// <summary>Between neighbouring lane centres, in meters.</summary>
    public const float LaneSpacing = 15f;

    public const float LaneWidth = 9f;

    /// <summary>Start line of every lane, ahead of the spawn's front edge.</summary>
    public const float LaneStartDistance = 30f;

    /// <summary>Vehicles start a station this far before its start line.</summary>
    public const float EntryRunUp = 6f;

    /// <summary>Lane 1 centre, right of the spawn centre (+X is left when facing the lanes).</summary>
    private const float FirstLaneOffset = 70f;
    private const float SkidPadDistance = 125f;
    private const float StraightDistance = 270f;
    private const float StraightLength = 700f;
    private const float AreaMargin = 8f;

    private const float FillLift = 0.003f; // Painted areas just above the ground (reversed-Z depth resolves millimetres), under the lines.
    private const float LineLift = 0.006f; // Under CourseMesh.Emerge: obstacles cover the markings.
    private const float StartLineWidth = 0.25f;
    private const float LineWidth = 0.15f;
    private const float NameHeight = 1.4f;
    private const float ValueHeight = 0.8f;
    private const ulong Seed = 0x1AB5_7A71_0Eu;

    private static readonly Vector3 Concrete = new(0.70f, 0.69f, 0.66f);
    private static readonly Vector3 Blue = new(0.22f, 0.42f, 0.78f);
    private static readonly Vector3 Orange = new(0.92f, 0.47f, 0.12f);
    private static readonly Vector3 Yellow = new(0.93f, 0.77f, 0.16f);
    private static readonly Vector3 Dirt = new(0.70f, 0.60f, 0.45f);
    private static readonly Vector3 DirtFill = new(0.66f, 0.57f, 0.43f);
    private static readonly Vector3 Clay = new(0.74f, 0.58f, 0.40f); // Ditches: a lighter brown.
    private static readonly Vector3 Steel = new(0.38f, 0.39f, 0.41f);
    private static readonly Vector3 Stone = new(0.40f, 0.40f, 0.40f);
    private static readonly Vector3 Bark = new(0.36f, 0.25f, 0.15f);
    private static readonly Vector3 Wood = new(0.68f, 0.53f, 0.33f);
    private static readonly Vector3 Twig = new(0.31f, 0.23f, 0.14f);
    private static readonly Vector3 White = new(0.93f, 0.93f, 0.90f);

    private readonly Station?[] _stations = new Station?[Enum.GetValues<StationId>().Length];
    private readonly CourseMesh[] _solids;
    private readonly List<CourseLabel> _labels = [];
    private readonly List<Vector3> _cones = [];
    private readonly float _ground;

    private LabCourse(float ground)
    {
        _ground = ground;
        _solids = new CourseMesh[_stations.Length];
        for (var i = 0; i < _solids.Length; i++)
        {
            _solids[i] = new CourseMesh();
        }
    }

    /// <summary>Every station, indexed by <see cref="StationId"/>.</summary>
    public ReadOnlySpan<Station> Stations => _stationList;

    /// <summary>Collidable geometry, one mesh per station, indexed by <see cref="StationId"/>.</summary>
    public ReadOnlySpan<CourseMesh> Solids => _solids;

    /// <summary>What a station's obstacles are made of.</summary>
    public static SurfaceKind SurfaceOf(StationId id) => id switch
    {
        StationId.RockGarden => SurfaceKind.Rock,
        StationId.ForestTrail or StationId.RoughGround => SurfaceKind.Soil,
        _ => SurfaceKind.Hard,
    };

    /// <summary>Flat markings on the ground: drawn, not collided.</summary>
    public CourseMesh Paint { get; } = new();

    public IReadOnlyList<CourseLabel> Labels => _labels;

    /// <summary>Base centres of the traffic cones, on the ground.</summary>
    public IReadOnlyList<Vector3> Cones => _cones;

    private Station[] _stationList = [];

    /// <summary>Lays the course out around <paramref name="spawn"/>, on flat ground at <paramref name="ground"/>.</summary>
    public static LabCourse Build(in SpawnZone spawn, float ground)
    {
        var course = new LabCourse(ground);
        course.Lay(spawn);
        return course;
    }

    /// <summary>Station whose area holds world point <paramref name="xz"/>, or -1. Allocation-free.</summary>
    public int Locate(Vector2 xz)
    {
        var stations = _stationList;
        for (var i = 0; i < stations.Length; i++)
        {
            if (stations[i].Area.Contains(xz))
            {
                return i;
            }
        }

        return -1;
    }

    private void Lay(in SpawnZone spawn)
    {
        var startZ = spawn.Max.Y + LaneStartDistance;
        var lane1X = spawn.Center.X + FirstLaneOffset;
        ReadOnlySpan<StationId> lanes =
        [
            StationId.SteppedRamp, StationId.ContinuousRamp, StationId.SideSlope, StationId.CrossAxle, StationId.StepsAndStairs,
            StationId.Ditches, StationId.LaneChange, StationId.Washboard, StationId.RockGarden, StationId.ForestTrail,
            StationId.SpeedHumps, StationId.Jumps, StationId.RoughGround, StationId.HardGround,
        ];
        for (var i = 0; i < lanes.Length; i++)
        {
            var frame = new CourseFrame(new Vector2(lane1X - (i * LaneSpacing), startZ), Vector2.UnitY, _ground);
            LayLane(lanes[i], frame);
        }

        LayMountainRoad(new CourseFrame(new Vector2(lane1X + LaneSpacing, startZ), Vector2.UnitY, _ground));
        LaySkidPad(new Vector2(spawn.Center.X, spawn.Center.Y - SkidPadDistance));
        LayStraight(new CourseFrame(new Vector2(spawn.Center.X - (StraightLength * 0.5f), spawn.Center.Y - StraightDistance), Vector2.UnitX, _ground));
        LayWinching(new CourseFrame(new Vector2(spawn.Max.X + WinchAreaGap, spawn.Center.Y - WinchAreaSetback), Vector2.UnitX, _ground));
        _anchorList = AnchorField.Thin(_anchors);
        _stationList = [.. _stations.Select(s => s ?? throw new InvalidOperationException("A station was not laid out."))];
    }

    private void LayLane(StationId id, in CourseFrame f)
    {
        var solid = _solids[(int)id];
        var width = id == StationId.HardGround ? 12f : LaneWidth;
        var length = id switch
        {
            StationId.SteppedRamp => SteppedRamp(f, solid),
            StationId.ContinuousRamp => ContinuousRamp(f, solid),
            StationId.SideSlope => SideSlope(f, solid),
            StationId.CrossAxle => CrossAxle(f, solid),
            StationId.StepsAndStairs => StepsAndStairs(f, solid),
            StationId.Ditches => Ditches(f, solid),
            StationId.LaneChange => LaneChange(f),
            StationId.Washboard => Washboard(f, solid),
            StationId.RockGarden => RockGarden(f, solid),
            StationId.ForestTrail => ForestTrail(f, solid),
            StationId.SpeedHumps => SpeedHumps(f, solid),
            StationId.Jumps => Jumps(f, solid),
            StationId.RoughGround => RoughGround(f, solid),
            _ => HardGround(f, solid),
        };

        // Yellow start line across the lane, edges included; white edges from its far side, butted so that none overlaps.
        var half = width * 0.5f;
        const float Side = StartLineWidth * 0.5f;
        Fill(f, -half - Side, half + Side, -Side, Side, Yellow, LineLift);
        Line(f.PointXZ(half, Side), f.PointXZ(half, length), White, StartLineWidth);
        Line(f.PointXZ(-half, Side), f.PointXZ(-half, length), White, StartLineWidth);
        Name(id, f, 0f, -3f, LaneSpacing - 2f);
        var half3 = LaneSpacing * 0.5f;
        AddStation(id, f.Point(0f, -EntryRunUp, 0f), f.Forward, StationArea.Rectangle(f, -half3, half3, -EntryRunUp - AreaMargin, length + AreaMargin));
    }

    private void AddStation(StationId id, Vector3 entry, Vector2 heading, StationArea area) =>
        _stations[(int)id] = new Station(id, entry, Vector2.Normalize(heading), area);

    // ---- Paint helpers ----

    /// <summary>Painted line between two ground points.</summary>
    private void Line(Vector2 a, Vector2 b, Vector3 color, float width = LineWidth, float lift = LineLift)
    {
        var d = b - a;
        if (d.LengthSquared() < 1e-8f)
        {
            return;
        }

        var side = Vector2.Normalize(new Vector2(d.Y, -d.X)) * (width * 0.5f);
        Paint.AddGroundQuad(a - side, b - side, b + side, a + side, _ground + lift, color);
    }

    /// <summary>Painted area: rectangle u0..u1, v0..v1 of <paramref name="f"/>.</summary>
    private void Fill(in CourseFrame f, float u0, float u1, float v0, float v1, Vector3 color, float lift = FillLift) =>
        Paint.AddGroundQuad(f.PointXZ(u0, v0), f.PointXZ(u1, v0), f.PointXZ(u1, v1), f.PointXZ(u0, v1), _ground + lift, color);

    /// <summary>Painted circle line, or a filled disc when <paramref name="width"/> is 0.</summary>
    private void Circle(Vector2 center, float radius, float width, Vector3 color, float lift = LineLift)
    {
        var segments = Math.Clamp((int)(radius * 1.5f), 24, 160);
        for (var s = 0; s < segments; s++)
        {
            var (s0, c0) = MathF.SinCos(MathF.Tau * s / segments);
            var (s1, c1) = MathF.SinCos(MathF.Tau * (s + 1) / segments);
            var d0 = new Vector2(c0, s0);
            var d1 = new Vector2(c1, s1);
            if (width <= 0f)
            {
                var y = _ground + lift;
                Paint.AddFace(new Vector3(center.X, y, center.Y), new Vector3(center.X + (d0.X * radius), y, center.Y + (d0.Y * radius)),
                    new Vector3(center.X + (d1.X * radius), y, center.Y + (d1.Y * radius)), Vector3.UnitY, color);
                continue;
            }

            var inner = radius - (width * 0.5f);
            var outer = radius + (width * 0.5f);
            Paint.AddGroundQuad(center + (d0 * inner), center + (d1 * inner), center + (d1 * outer), center + (d0 * outer), _ground + lift, color);
        }
    }

    /// <summary>Station name, read by a driver going along <paramref name="f"/>, centred on (u, v).</summary>
    private void Name(StationId id, in CourseFrame f, float u, float v, float maxWidth) =>
        _labels.Add(new CourseLabel(f.Point(u, v, LineLift), -f.Direction(1f, 0f, 0f), f.Direction(0f, 1f, 0f), NameHeight, maxWidth, White, id, null));

    /// <summary>A value beside the lane, on its right, at <paramref name="v"/>; or at (u, v) when <paramref name="u"/> is given.</summary>
    private void Value(in CourseFrame f, float v, string text, float? u = null, float height = ValueHeight, float maxWidth = 4.6f) =>
        _labels.Add(new CourseLabel(f.Point(u ?? -((LaneWidth * 0.5f) + 2.6f), v, LineLift), -f.Direction(1f, 0f, 0f), f.Direction(0f, 1f, 0f),
            height, maxWidth, White, null, Encoding.UTF8.GetBytes(text)));

    /// <summary>
    /// Slope value painted on the slope itself: on the centre line at (v, h),
    /// for a climb of <paramref name="degrees"/> (negative going down), read going along <paramref name="f"/>.
    /// </summary>
    private void SlopeValue(in CourseFrame f, float v, float h, float degrees, string? text = null)
    {
        var (sin, cos) = MathF.SinCos(Radians(degrees));
        var along = f.Direction(0f, cos, sin); // Unit: up the slope, or down it.
        var normal = f.Direction(0f, -sin, cos);
        _labels.Add(new CourseLabel(f.Point(0f, v, h) + (normal * 0.03f), -f.Direction(1f, 0f, 0f), along, 1.2f, LaneWidth - 2f,
            White, null, Encoding.UTF8.GetBytes(text ?? Slope(MathF.Abs(degrees)))));
    }

    private static float Radians(float degrees) => degrees * MathF.PI / 180f;

    /// <summary>"30° · 58 %": a slope in degrees and in percent.</summary>
    private static string Slope(float degrees) => $"{degrees:0}° · {MathF.Tan(Radians(degrees)) * 100f:0} %";

    /// <summary>Smooth 0 to 1 over [0, 1].</summary>
    private static float SmoothStep(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return t * t * (3f - (2f * t));
    }

    /// <summary>Deterministic value in [0, 1) for item <paramref name="i"/> of stream <paramref name="salt"/>.</summary>
    private static float Random01(int i, uint salt, int k = 0) =>
        (Noise.LatticeHash.SignedUnit(Noise.LatticeHash.Hash(Seed, i, k, salt)) * 0.5f) + 0.5f;
}
