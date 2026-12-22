using System.Numerics;
using Slowtrip.Sim.Anchors;

namespace Slowtrip.Sim.Courses;

/// <summary>Winching area, left of the spawn, and the anchors winches hook to over the whole course.</summary>
public sealed partial class LabCourse
{
    private const float WinchAreaGap = 14f; // From the spawn's left edge to the start line.
    private const float WinchAreaSetback = 6f; // Of the area's axis behind the spawn's centre: clear of the mountain road.
    private const float WinchAreaLength = 64f;
    private const float WinchAreaLeft = 16f; // Of the axis...
    private const float WinchAreaRight = 26f; // ...and on its other side.
    private const float PlatformHalfWidth = 3.5f;
    private const float PitDepth = 1.6f;
    private const float PitFloor = 13f; // The longest vehicle fits in.
    private const float AnchorRockSize = 0.4f; // Smaller rocks would roll away.

    private static readonly Vector3 Leaves = new(0.20f, 0.36f, 0.17f);

    private readonly List<AnchorPoint> _anchors = [];
    private AnchorPoint[] _anchorList = [];

    /// <summary>Every fixed point a winch can hook to: bollards, big rocks, stumps and trees. Which ones are offered is settled here, for good.</summary>
    public ReadOnlySpan<AnchorPoint> Anchors => _anchorList;

    /// <summary>
    /// Driven away from the spawn. Left: a pit with walls no vehicle climbs, a bollard and a tree beyond it. Middle and
    /// right: slopes up to platforms, each with another anchor on top, steeper than tires hold on concrete but for the
    /// first on the right. A few props on the ground at the end.
    /// </summary>
    private void LayWinching(in CourseFrame f)
    {
        var solid = _solids[(int)StationId.Winching];
        Fill(f, -WinchAreaRight, WinchAreaLeft, -StartLineWidth * 0.5f, StartLineWidth * 0.5f, Yellow, LineLift);
        Line(f.PointXZ(WinchAreaLeft, 0.2f), f.PointXZ(WinchAreaLeft, WinchAreaLength), White, StartLineWidth);
        Line(f.PointXZ(-WinchAreaRight, 0.2f), f.PointXZ(-WinchAreaRight, WinchAreaLength), White, StartLineWidth);
        Name(StationId.Winching, f, 0f, -3f, 2f * WinchAreaLeft);

        WinchPit(f, solid);
        WinchClimb(f, solid, 0f, 14f, 45f, 5f, 14f, AnchorKind.Bollard);
        WinchClimb(f, solid, -11f, 14f, 35f, 2.5f, 9f, AnchorKind.Tree);
        WinchClimb(f, solid, -11f, 40f, 50f, 3f, 9f, AnchorKind.Rock);
        WinchClimb(f, solid, -21f, 14f, 45f, 4f, 10f, AnchorKind.Stump);
        WinchClimb(f, solid, -21f, 45f, 40f, 2f, 9f, AnchorKind.Bollard);
        WinchGrove(f, solid);

        AddStation(StationId.Winching, f.Point(0f, -EntryRunUp, 0f), f.Forward,
            StationArea.Rectangle(f, -WinchAreaRight - 1f, WinchAreaLeft + 1f, -EntryRunUp - 4f, WinchAreaLength + AreaMargin));
    }

    /// <summary>Bank with a flat-floored pit across it: 60° walls, too steep and too high to drive out of.</summary>
    private void WinchPit(in CourseFrame f, CourseMesh solid)
    {
        const float U0 = 6.5f;
        const float U1 = 14.5f;
        const float Center = (U0 + U1) * 0.5f;
        const float Bank = 4f;
        var ramp = PitDepth / MathF.Tan(Radians(15f));
        var wall = PitDepth / MathF.Tan(Radians(60f));
        var a = 6f + ramp;
        var b = a + Bank + wall;
        var c = b + PitFloor;
        var d = c + wall + Bank;
        // Two banks: the pit's floor is the ground itself.
        solid.AddProfile(f, [new(a - ramp, 0f), new(a, PitDepth), new(a + Bank, PitDepth), new(b, 0f)], U0, U1, Concrete, smooth: false);
        solid.AddProfile(f, [new(c, 0f), new(c + wall, PitDepth), new(d, PitDepth), new(d + ramp, 0f)], U0, U1, Concrete, smooth: false);
        Value(f, 3f, FormattableString.Invariant($"{PitDepth:0.0} m"), u: Center);
        Bollard(solid, f.Point(Center, d + ramp + 4f, 0f));
        Bollard(solid, f.Point(Center, 3f, 0f) + f.Direction(5f, 0f, 0f));
        Tree(solid, f.Point(Center - 3f, d + ramp + 9f, 0f), 0.3f, 6.5f, 1);
    }

    /// <summary>Slope, a flat platform with an anchor at its end, then the usual way down.</summary>
    private void WinchClimb(in CourseFrame f, CourseMesh solid, float u, float start, float slope, float rise, float platform, AnchorKind anchor)
    {
        var lane = f.Offset(u, start);
        var run = rise / MathF.Tan(Radians(slope));
        var top = run + platform;
        var down = rise / MathF.Tan(Radians(RampDescent));
        SlopeValue(lane, run * 0.5f, rise * 0.5f, slope);
        solid.AddProfile(lane, [new(0f, 0f), new(run, rise), new(top, rise), new(top + down, 0f)], -PlatformHalfWidth, PlatformHalfWidth, Concrete, smooth: false);
        var ground = lane.Point(0f, top - 1f, rise);
        switch (anchor)
        {
            case AnchorKind.Bollard:
                Bollard(solid, ground);
                break;
            case AnchorKind.Rock:
                Rock(solid, ground, 0.8f, 7001);
                break;
            case AnchorKind.Stump:
                Stump(solid, ground, 0.35f, 0.7f);
                break;
            default:
                Tree(solid, ground, 0.3f, 6f, 2);
                break;
        }
    }

    /// <summary>A small clump on the ground, close enough together that only some are offered.</summary>
    private void WinchGrove(in CourseFrame f, CourseMesh solid)
    {
        Stump(solid, f.Point(9f, 55f, 0f), 0.35f, 0.6f);
        Rock(solid, f.Point(12f, 57f, 0f), 0.7f, 7002);
        Tree(solid, f.Point(8f, 60f, 0f), 0.24f, 6f, 3);
        Tree(solid, f.Point(13f, 61.5f, 0f), 0.28f, 6.5f, 4);
        Stump(solid, f.Point(10.5f, 61f, 0f), 0.28f, 0.5f);
        Bollard(solid, f.Point(-6f, 5f, 0f));
    }

    /// <summary>Mooring post: a yellow steel post with a wider head that keeps the cable on.</summary>
    private void Bollard(CourseMesh solid, Vector3 ground)
    {
        const float Height = 0.9f;
        solid.AddCylinder(ground - new Vector3(0f, CourseMesh.Sink, 0f), ground + new Vector3(0f, Height, 0f), 0.16f, 14, Yellow, Yellow);
        solid.AddCylinder(ground + new Vector3(0f, Height, 0f), ground + new Vector3(0f, Height + 0.12f, 0f), 0.24f, 14, Steel, Steel);
        _anchors.Add(new AnchorPoint(AnchorKind.Bollard, ground + new Vector3(0f, Height * 0.75f, 0f), 0.16f));
    }

    private void Stump(CourseMesh solid, Vector3 ground, float radius, float height)
    {
        solid.AddCylinder(ground - new Vector3(0f, CourseMesh.Sink, 0f), ground + new Vector3(0f, height, 0f), radius, 10, Bark, Wood);
        _anchors.Add(new AnchorPoint(AnchorKind.Stump, ground + new Vector3(0f, height * 0.6f, 0f), radius));
    }

    /// <summary>Bare trunk under two blobs of leaves, high enough for the tallest vehicle to pass.</summary>
    private void Tree(CourseMesh solid, Vector3 ground, float radius, float height, int index)
    {
        var crown = height * 0.32f;
        solid.AddCylinder(ground - new Vector3(0f, CourseMesh.Sink, 0f), ground + new Vector3(0f, height, 0f), radius, 8, Bark, Wood);
        var tint = Leaves * (0.85f + (0.3f * Random01(index, 0x75u)));
        solid.AddRock(ground + new Vector3(0f, height, 0f), new Vector3(crown, crown * 0.85f, crown), 0f, Seed + (ulong)(9000 + index), tint);
        solid.AddRock(ground + new Vector3(0f, height + (crown * 0.8f), 0f), new Vector3(crown * 0.65f), 1f, Seed + (ulong)(9500 + index), tint);
        _anchors.Add(new AnchorPoint(AnchorKind.Tree, ground + new Vector3(0f, 0.8f, 0f), radius));
    }
}
