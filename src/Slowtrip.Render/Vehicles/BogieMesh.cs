using System.Numerics;
using Slowtrip.Physics;
using Slowtrip.Render.Props;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Display;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.Render.Vehicles;

/// <summary>Dev look of a wheel bogie (<see cref="BogieShape"/>) and of the tracks over its wheels: a plate and its cleat per link. Poses are in the space of the frame that carries it. Allocation-free.</summary>
internal static class BogieMesh
{
    private const int TubeSides = 10;
    private const float CaseTube = 0.105f; // Less than half the height of a beam.
    private const float LinkFill = 0.72f; // Of the pitch: daylight shows between plates.
    private const float CleatShare = 0.45f; // Of the thickness.

    private static readonly Vector3 CaseColor = VehicleDevRenderer.AxleColor;
    private static readonly Vector3 BeamColor = new(0.92f, 0.56f, 0.16f);
    private static readonly Vector3 PinColor = new(0.30f, 0.31f, 0.34f);
    private static readonly Vector3 PlateColor = new(0.36f, 0.37f, 0.39f);
    private static readonly Vector3 CleatColor = new(0.52f, 0.50f, 0.46f);

    /// <summary>The case across the frame, and the two beams where their wheels hold them.</summary>
    /// <param name="first">Its first axle.</param>
    public static void Add(ref PropMeshBuilder solid, VehicleDefinition d, int first, scoped ReadOnlySpan<WheelPose> wheels, in Matrix4x4 world)
    {
        var axle = d.Axles[first];
        var offset = BogieShape.BeamOffset(axle);
        var half = BogieShape.BeamHalf(d, first);
        var inner = offset - half.X; // The case stops at the beams, and goes where they are: nothing of it comes out of them.
        solid.AddRod(Vector3.Transform(Middle(0, wheels) with { X = -inner }, world), Vector3.Transform(Middle(1, wheels) with { X = inner }, world), CaseTube, TubeSides, CaseColor);
        for (var side = 0; side < 2; side++)
        {
            var (front, rear) = (wheels[(first * 2) + side].Center, wheels[(first * 2) + side + 2].Center);
            var x = side == 0 ? -offset : offset;
            var beam = Matrix4x4.CreateRotationX(MathF.Atan2(front.Y - rear.Y, rear.Z - front.Z)) * Matrix4x4.CreateTranslation(Middle(side, wheels) with { X = x }) * world;
            solid.AddBox(beam, half, BeamColor);
            var out_ = new Vector3(side == 0 ? -half.X - 0.02f : half.X + 0.02f, 0f, 0f);
            solid.AddRod(Vector3.Transform(Vector3.Zero, beam), Vector3.Transform(out_, beam), half.Y * 0.8f, TubeSides, PinColor);
            Hub(ref solid, front, x, world);
            Hub(ref solid, rear, x, world);
        }

        Vector3 Middle(int side, ReadOnlySpan<WheelPose> on) => (on[(first * 2) + side].Center + on[(first * 2) + side + 2].Center) * 0.5f;

        static void Hub(ref PropMeshBuilder mesh, Vector3 hub, float x, in Matrix4x4 at) =>
            mesh.AddRod(Vector3.Transform(hub with { X = x }, at), Vector3.Transform(hub, at), 0.08f, TubeSides, PinColor);
    }

    /// <summary>Links of one track: as many whatever its beam does.</summary>
    public static int LinkCount(VehicleDefinition d, int first)
    {
        var tracks = d.BogieTracks!;
        return (int)MathF.Round((2f * d.BogieSpan(first) + (MathF.Tau * (d.Axles[first].Wheel.Radius + (tracks.Thickness * 0.5f)))) / tracks.LinkPitch);
    }

    /// <summary>
    /// Both tracks of a bogie, round its tires as these are squashed, and over what stands between the wheels. For how they come on, see <see cref="BogieTracks"/>.
    /// </summary>
    /// <param name="grown">How much of them is there, <see cref="BogieTracks.Grown"/>.</param>
    /// <param name="tires">Of the whole vehicle: distances from each hub to its ground, less the thickness of the tracks (<see cref="TireShape"/>).</param>
    /// <param name="ground">What rays find it in; null for even ground.</param>
    public static void AddTracks(ref PropMeshBuilder solid, VehicleDefinition d, int first, scoped ReadOnlySpan<WheelPose> wheels, float grown, ReadOnlySpan<WheelInstance> tires, PhysicsWorld? ground, in GroundScope scope, in Matrix4x4 world)
    {
        var tracks = d.BogieTracks!;
        var radius = d.Axles[first].Wheel.Radius;
        var links = LinkCount(d, first);
        Span<float> bulge = stackalloc float[SpanSamples];
        for (var side = 0; side < 2; side++)
        {
            var i = (first * 2) + side;
            var loop = new Loop(wheels[i].Center, wheels[i + 2].Center, radius, tracks.Thickness);
            ReadOnlySpan<float> front = tires[i].Ground;
            ReadOnlySpan<float> rear = tires[i + 2].Ground;
            MeasureSpan(loop, front, rear, wheels[i].Center.X, tracks, ground, scope, world, bulge);
            var pitch = loop.Length / links;
            var phase = wheels[i].Spin * radius / tracks.LinkPitch;
            phase -= MathF.Floor(phase);
            var plate = new Vector3(tracks.Width, tracks.Thickness * (1f - CleatShare), pitch * LinkFill) * 0.5f;
            var cleat = new Vector3(tracks.Width * 0.5f, tracks.Thickness * CleatShare * 0.5f, pitch * 0.1f);
            for (var link = 0; link < links; link++)
            {
                // From the middle of the lower run, backwards: half the length either way.
                var at = ((link + phase) * pitch) - (loop.Length * 0.5f);
                var up = MathF.Abs(at) / (loop.Length * 0.5f); // 0 below, 1 on top.
                var size = Math.Clamp((grown * (1f + GrowOver) - up) / GrowOver, 0f, 1f);
                if (size <= 0f)
                {
                    continue;
                }

                var from = loop.At(at - (pitch * 0.5f), front, rear, bulge);
                var to = loop.At(at + (pitch * 0.5f), front, rear, bulge);
                var middle = (from + to) * 0.5f;
                var place = Matrix4x4.CreateRotationX(MathF.Atan2(from.Y - to.Y, from.X - to.X)) * Matrix4x4.CreateTranslation(wheels[i].Center.X, middle.Y, -middle.X) * world; // Its -Y outwards.
                solid.AddBox(Matrix4x4.CreateTranslation(0f, cleat.Y, 0f) * place, plate * size, PlateColor);
                solid.AddBox(Matrix4x4.CreateTranslation(0f, -plate.Y, 0f) * place, cleat * size, CleatColor);
            }
        }
    }

    private const int SpanSamples = 9; // Along the lower run, both ends included.
    private const float MostBulge = 0.5f; // m.
    private const float GrowOver = 0.15f; // Share of a side of the loop over which plates come up.

    /// <summary>How much higher than from wheel to wheel the lower run passes, to clear what is under it: tight from one height to the next.</summary>
    private static void MeasureSpan(in Loop loop, ReadOnlySpan<float> front, ReadOnlySpan<float> rear, float x, BogieTracksDefinition tracks, PhysicsWorld? ground, in GroundScope scope, in Matrix4x4 world, Span<float> bulge)
    {
        bulge.Clear();
        if (ground == null)
        {
            return;
        }

        Span<float> stands = stackalloc float[SpanSamples];
        stands.Clear();
        for (var k = 1; k < SpanSamples - 1; k++)
        {
            var share = k / (float)(SpanSamples - 1);
            var hub = Vector2.Lerp(loop.Front, loop.Rear, share);
            var line = loop.Depth(share, front, rear);
            var reach = line + tracks.Thickness;
            var way = Vector3.TransformNormal(new Vector3(0f, loop.Down.Y, -loop.Down.X) * reach, world);
            for (var across = -1; across <= 1; across++)
            {
                var origin = Vector3.Transform(new Vector3(x + (across * tracks.Width * 0.45f), hub.Y, -hub.X), world);
                var depth = ground.CastDistance(scope, origin, way) * reach;
                stands[k] = MathF.Max(stands[k], Math.Clamp(line + (tracks.Thickness * 0.5f) - depth, 0f, MostBulge));
            }
        }

        for (var k = 1; k < SpanSamples - 1; k++) // The lowest line over them all that does not sag.
        {
            for (var a = 0; a <= k; a++)
            {
                for (var b = k; b < SpanSamples; b++)
                {
                    bulge[k] = MathF.Max(bulge[k], a == b ? stands[k] : float.Lerp(stands[a], stands[b], (k - a) / (float)(b - a)));
                }
            }
        }
    }

    /// <summary>The way of a track round two wheels, seen from the side: X ahead, Y up. Along it, 0 is the middle of the lower run, backwards from there.</summary>
    private readonly struct Loop
    {
        public readonly Vector2 Front;
        public readonly Vector2 Rear;
        public readonly Vector2 Down;
        public readonly float Length;
        private readonly Vector2 _way; // From front to rear.
        private readonly float _span;
        private readonly float _radius;
        private readonly float _half; // Of the thickness.

        public Loop(Vector3 front, Vector3 rear, float radius, float thickness)
        {
            Front = new Vector2(-front.Z, front.Y);
            Rear = new Vector2(-rear.Z, rear.Y);
            _span = Vector2.Distance(Front, Rear);
            _way = (Rear - Front) / _span;
            Down = new Vector2(-_way.Y, _way.X); // Backwards is -X: this is -Y.
            _radius = radius;
            _half = thickness * 0.5f;
            Length = 2f * (_span + (MathF.PI * (radius + _half)));
        }

        /// <summary>From the line of the hubs to the middle of the plates of the lower run, a share of the way from the front to the rear.</summary>
        public float Depth(float share, ReadOnlySpan<float> front, ReadOnlySpan<float> rear) => float.Lerp(Tire(front, 0f), Tire(rear, 0f), share) + _half;

        /// <summary>The middle of the plates there, fitted to the tires and the ground.</summary>
        public Vector2 At(float s, ReadOnlySpan<float> front, ReadOnlySpan<float> rear, ReadOnlySpan<float> bulge)
        {
            s = MathF.IEEERemainder(s, Length);
            var line = _radius + _half;
            var straight = MathF.Abs(s) - (_span * 0.5f);
            if (straight <= 0f)
            {
                var share = 0.5f + (s / _span);
                var k = Math.Clamp(share, 0f, 1f) * (SpanSamples - 1);
                var before = Math.Min((int)k, SpanSamples - 2);
                var fitted = Depth(share, front, rear) - float.Lerp(bulge[before], bulge[before + 1], k - before);
                return Vector2.Lerp(Front, Rear, share) + (Down * fitted);
            }

            var sign = MathF.Sign(s);
            var wheel = s > 0f ? Rear : Front;
            var turn = MathF.Min(straight / line, MathF.PI);
            var (sin, cos) = MathF.SinCos(turn);
            var outwards = (Down * cos) + (_way * (sign * sin));
            var round = Tire(s > 0f ? rear : front, MathF.Atan2(outwards.X, -outwards.Y)) + _half;
            var over = MathF.Max(straight - (MathF.PI * line), 0f);
            return wheel + (outwards * round) - (_way * (sign * over));
        }

        /// <summary>From a hub to the tread of its tire, squashed or not, at an angle from straight down, positive ahead.</summary>
        private float Tire(ReadOnlySpan<float> ground, float angle)
        {
            var k = (angle / TireShape.Step) + (TireShape.Samples / 2);
            if (k < 0f || k > TireShape.Samples - 1)
            {
                return _radius;
            }

            var before = Math.Min((int)k, TireShape.Samples - 2);
            var least = _radius;
            for (var line = 0; line < TireShape.Lines; line++)
            {
                var at = (line * TireShape.Samples) + before;
                least = MathF.Min(least, float.Lerp(ground[at], ground[at + 1], k - before));
            }

            return MathF.Max(least, _radius * 0.5f);
        }
    }
}
