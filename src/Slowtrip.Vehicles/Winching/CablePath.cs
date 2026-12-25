using System.Numerics;
using Slowtrip.Physics;

namespace Slowtrip.Vehicles.Winching;

/// <summary>
/// Way of a taut cable between two moving ends, bent over the static ground and obstacles in between. It keeps its
/// bends from one update to the next: they slide along the edge they rest on, new ones appear where the cable
/// meets something, and those it no longer presses on go. Vehicles are not obstacles, but for the floor of a trailer when asked. A straight cable costs one ray
/// per update. Allocation-free.
/// </summary>
public sealed class CablePath
{
    /// <summary>Most bends: past it, the cable goes through what is left.</summary>
    public const int MaxBends = 8;

    private const float Lift = 0.03f; // m between a bend and the surface it rests on.
    private const float StartGap = 0.15f; // m at each end where nothing is looked for.
    private const float MinSpacing = 0.05f; // m between two points of the path.
    private const float MaxSlide = 0.05f; // m along an edge per update.
    private const float MinSlide = 0.002f;
    private const float Below = 0.05f; // m under a bend, to read the faces on each side of it.
    private const float SideCost = 2f; // Going around must be this much shorter than going over.
    private const float MinEdge = 0.2f; // Sine between two faces that make an edge.
    private const float FirstReach = 1.5f; // m from the stretch an obstacle is looked at from, then farther...
    private const float ReachGrowth = 2.8f;
    private const float LastReach = 13f; // ...up to this.
    private const int Samples = 9;
    private const int Refinements = 4;

    private readonly Bend[] _bends = new Bend[MaxBends];
    private float _startGap;
    private float _endGap;

    /// <summary>What it met besides the static world at the last update.</summary>
    public GroundScope Scope { get; private set; }

    public Vector3 From { get; private set; }

    public Vector3 To { get; private set; }

    public int BendCount { get; private set; }

    /// <summary>Length of the whole path, m.</summary>
    public float Length { get; private set; }

    /// <summary>Unit direction the cable leaves <see cref="From"/> in.</summary>
    public Vector3 FromDirection => Direction(From, Point(1));

    /// <summary>Unit direction the cable leaves <see cref="To"/> in, back along itself.</summary>
    public Vector3 ToDirection => Direction(To, Point(BendCount));

    /// <summary>Point <paramref name="index"/> of the path: 0 is <see cref="From"/>, then the bends, then <see cref="To"/>.</summary>
    public Vector3 Point(int index) => index == 0 ? From : index <= BendCount ? _bends[index - 1].Point : To;

    public void Clear()
    {
        BendCount = 0;
        Length = 0f;
    }

    /// <param name="endGap">Distance to <paramref name="to"/> within which nothing blocks: what the cable is tied to.</param>
    /// <param name="scope">What it meets besides the static world: the floor its winch stands on.</param>
    public void Update(PhysicsWorld world, Vector3 from, Vector3 to, float endGap, in GroundScope scope = default)
    {
        Scope = scope;
        From = from;
        To = to;
        _startGap = StartGap;
        _endGap = MathF.Max(endGap, StartGap);
        Slide(world);
        Prune(world);
        Insert(world);
        Length = 0f;
        for (var i = 0; i <= BendCount; i++)
        {
            Length += Vector3.Distance(Point(i), Point(i + 1));
        }
    }

    /// <summary>Each bend goes to where the path is the shortest along its edge, as long as the edge is there.</summary>
    private void Slide(PhysicsWorld world)
    {
        for (var i = 0; i < BendCount; i++)
        {
            ref var bend = ref _bends[i];
            if (bend.Edge == Vector3.Zero)
            {
                continue;
            }

            var a = Point(i) - bend.Point;
            var b = Point(i + 2) - bend.Point;
            var alongA = Vector3.Dot(a, bend.Edge);
            var alongB = Vector3.Dot(b, bend.Edge);
            var offA = (a - (bend.Edge * alongA)).Length();
            var offB = (b - (bend.Edge * alongB)).Length();
            var slide = Math.Clamp(((alongA * offB) + (alongB * offA)) / MathF.Max(offA + offB, 1e-3f), -MaxSlide, MaxSlide);
            if (MathF.Abs(slide) < MinSlide)
            {
                continue;
            }

            var above = bend.Point + (bend.Edge * slide) + (bend.Out * Below);
            var reach = 3f * Below;
            var share = world.CastDistance(Scope, above, bend.Out * -reach);
            if (share is > 0f and < 1f)
            {
                bend.Point = above - (bend.Out * ((share * reach) - Lift));
            }
        }
    }

    /// <summary>Drops the bends the cable pulls away from, and those it can do without.</summary>
    private void Prune(PhysicsWorld world)
    {
        for (var i = 0; i < BendCount;)
        {
            var a = Point(i);
            var b = Point(i + 2);
            var c = _bends[i].Point;
            var pull = Direction(c, a) + Direction(c, b);
            if (Vector3.Dot(pull, _bends[i].Out) > 0f || Vector3.Distance(a, c) < MinSpacing || Vector3.Distance(c, b) < MinSpacing
                || !IsBlocked(world, a, b, i == 0, i + 1 == BendCount))
            {
                _bends.AsSpan(i + 1, BendCount - i - 1).CopyTo(_bends.AsSpan(i));
                BendCount--;
            }
            else
            {
                i++;
            }
        }
    }

    private void Insert(PhysicsWorld world)
    {
        for (var i = 0; i <= BendCount;)
        {
            var a = Point(i);
            var b = Point(i + 1);
            if (BendCount < MaxBends && IsBlocked(world, a, b, i == 0, i == BendCount) && TryFindBend(world, a, b, i == 0, i == BendCount, out var bend)
                && Vector3.Distance(a, bend.Point) > MinSpacing && Vector3.Distance(b, bend.Point) > MinSpacing)
            {
                _bends.AsSpan(i, BendCount - i).CopyTo(_bends.AsSpan(i + 1));
                _bends[i] = bend;
                BendCount++; // Then the same stretch again, up to the new bend.
            }
            else
            {
                i++;
            }
        }
    }

    private bool IsBlocked(PhysicsWorld world, Vector3 a, Vector3 b, bool first, bool last) =>
        Trim(ref a, ref b, first, last) && world.CastDistance(Scope, a, b - a) < 1f;

    /// <summary>Leaves out the gaps at the ends of the cable. False when nothing is left.</summary>
    private bool Trim(ref Vector3 a, ref Vector3 b, bool first, bool last)
    {
        var length = Vector3.Distance(a, b);
        var start = first ? _startGap : 0f;
        var end = last ? _endGap : 0f;
        if (length <= start + end + MinSpacing)
        {
            return false;
        }

        var direction = (b - a) / length;
        a += direction * start;
        b -= direction * end;
        return true;
    }

    /// <summary>
    /// The point of what blocks a stretch that stands out the most from it, going over or around, whichever is shorter.
    /// What stands out the most is always on the tightened cable; the rest follows from the two halves.
    /// </summary>
    private bool TryFindBend(PhysicsWorld world, Vector3 a, Vector3 b, bool first, bool last, out Bend bend)
    {
        bend = default;
        if (!Trim(ref a, ref b, first, last) || !world.CastRay(Scope, a, b - a, out var near))
        {
            return false;
        }

        var length = Vector3.Distance(a, b);
        var along = (b - a) / length;
        var enter = near.Fraction * length;
        var leave = world.CastRay(Scope, b, a - b, out var far) ? (1f - far.Fraction) * length : enter;
        if (leave <= enter)
        {
            leave = MathF.Min(enter + (2f * MinSpacing), length);
        }

        var side = Vector3.Cross(along, Vector3.UnitY);
        side = side.LengthSquared() > 1e-4f ? Vector3.Normalize(side) : Vector3.UnitX;
        var up = Vector3.Cross(side, along);
        var best = float.MaxValue;
        for (var way = 0; way < 3; way++)
        {
            var direction = way == 0 ? up : way == 1 ? side : -side;
            if (TryClimb(world, Scope, a, along, enter, leave, direction, out var at, out var height) && height * (way == 0 ? 1f : SideCost) < best)
            {
                best = height * (way == 0 ? 1f : SideCost);
                bend = new Bend(a + (along * at) + (direction * (height + Lift)), direction, Vector3.Zero);
            }
        }

        if (best == float.MaxValue)
        {
            return false;
        }

        bend = bend with { Edge = EdgeAt(world, Scope, a, b, bend) };
        return true;
    }

    /// <summary>Highest point over the stretch between two distances along it, seen from a side: from as near as clears the obstacle.</summary>
    private static bool TryClimb(PhysicsWorld world, in GroundScope scope, Vector3 a, Vector3 along, float enter, float leave, Vector3 direction, out float at, out float height)
    {
        var margin = MathF.Min(0.02f, (leave - enter) * 0.25f);
        enter += margin;
        leave -= margin;
        var step = (leave - enter) / (Samples - 1);
        for (var reach = FirstReach; reach < LastReach; reach *= ReachGrowth)
        {
            at = 0f;
            height = 0f;
            var outside = true;
            for (var i = 0; i < Samples && outside; i++)
            {
                var distance = enter + (i * step);
                outside = Raise(world, scope, a, along, distance, direction, reach, ref at, ref height)
                    || (i > 0 && Height(world, scope, a + (along * distance), direction, reach * ReachGrowth) <= reach); // Nothing there, or looking from inside the obstacle?
            }

            if (!outside)
            {
                continue;
            }

            for (var i = 0; i < Refinements; i++)
            {
                step *= 0.5f;
                var middle = at;
                Raise(world, scope, a, along, MathF.Max(middle - step, enter), direction, reach, ref at, ref height);
                Raise(world, scope, a, along, MathF.Min(middle + step, leave), direction, reach, ref at, ref height);
            }

            return true;
        }

        at = 0f;
        height = 0f;
        return false;
    }

    /// <summary>Keeps the highest point. False when nothing stands there.</summary>
    private static bool Raise(PhysicsWorld world, in GroundScope scope, Vector3 a, Vector3 along, float distance, Vector3 direction, float reach, ref float at, ref float height)
    {
        var h = Height(world, scope, a + (along * distance), direction, reach);
        if (h > height)
        {
            height = h;
            at = distance;
        }

        return h > 0f;
    }

    /// <summary>How far the surface stands from <paramref name="point"/>, seen from <paramref name="reach"/> away; 0 for nothing there.</summary>
    private static float Height(PhysicsWorld world, in GroundScope scope, Vector3 point, Vector3 direction, float reach) =>
        (1f - world.CastDistance(scope, point + (direction * reach), direction * -reach)) * reach;

    /// <summary>Unit direction of the edge between the faces the cable meets on each side of a bend; zero when they are about the same.</summary>
    private static Vector3 EdgeAt(PhysicsWorld world, in GroundScope scope, Vector3 a, Vector3 b, in Bend bend)
    {
        var under = bend.Point - (bend.Out * Below);
        if (!world.CastRay(scope, a, (under - a) * 1.2f, out var before) || !world.CastRay(scope, b, (under - b) * 1.2f, out var after))
        {
            return Vector3.Zero;
        }

        var edge = Vector3.Cross(before.Normal, after.Normal);
        var sine = edge.Length();
        return sine > MinEdge ? edge / sine : Vector3.Zero;
    }

    private static Vector3 Direction(Vector3 from, Vector3 to)
    {
        var span = to - from;
        var length = span.Length();
        return length > 1e-4f ? span / length : Vector3.Zero;
    }

    /// <param name="Out">Unit direction out of the surface it rests on.</param>
    /// <param name="Edge">Unit direction it slides along; zero when it stays put.</param>
    private record struct Bend(Vector3 Point, Vector3 Out, Vector3 Edge);
}
