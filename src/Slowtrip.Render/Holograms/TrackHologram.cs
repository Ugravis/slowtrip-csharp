using System.Numerics;
using Slowtrip.Render.Props;
using Slowtrip.Sim.Courses;
using Slowtrip.Vehicles.Display;

namespace Slowtrip.Render.Holograms;

/// <summary>
/// The ground of a <see cref="BlueprintRide"/> as a net of light: both laps in slices, one hologram part each, that go round
/// under the vehicle and fade out far from it; then the cable of its winch and what it hooks to. Only the parts move: the
/// geometry stays on the GPU.
/// </summary>
public static class TrackHologram
{
    private const float SliceLength = 4f; // Units of the track.
    private const int Steps = 8; // Of a slice, along.
    private const int MaxSlices = 70; // One part each: a round with the hill.
    private const int Cable = MaxSlices; // The parts after them.
    private const int Hook = MaxSlices + 1;
    private const int Rock = MaxSlices + 2;
    private const int Sling = MaxSlices + 3; // Round the rock.
    private const int Straps = MaxSlices + 4; // Over a load, one part each.
    private const int StrapCount = RideLoad.MostStraps;
    private const float RockReach = 1.05f; // From its middle to the hook, units.
    private const float RockOpacity = 0.14f;

    private static readonly Vector3 Stone = new(0.66f, 0.62f, 0.56f);
    private const int Strands = 12; // On each side of the middle.
    private const float HalfWidth = 9f; // Units of the track.
    private const float Clear = 26f; // Units ahead and behind it shows in full...
    private const float Gone = 52f; // ...and no longer.

    public static void Build(BlueprintRide ride, HologramMesh mesh)
    {
        var track = ride.Track;
        mesh.Clear();
        AddWinching(mesh, track.Scale, ride.AnchorHeight);
        for (var slice = 0; slice < SlicesOf(track); slice++)
        {
            var start = slice * SliceLength;
            for (var i = 0; i < Steps; i++)
            {
                var from = SliceLength * i / Steps;
                var to = SliceLength * (i + 1) / Steps;
                for (var k = -Strands; k <= Strands; k++)
                {
                    mesh.AddLine(slice, Point(k, from), Point(k, to), k == 0 ? 0.5f : 0.28f);
                    if (k < Strands && i % 2 == 0)
                    {
                        mesh.AddLine(slice, Point(k, from), Point(k + 1, from), i == 0 && slice % 3 == 0 ? 0.8f : 0.35f);
                    }
                }
            }

            Vector3 Point(int strand, float along)
            {
                // Closer together in the middle, where the wheels go.
                var share = (float)strand / Strands;
                var x = share * (0.45f + (0.55f * MathF.Abs(share))) * HalfWidth * track.Scale;
                return new Vector3(x, track.Height(x, (start + along) * track.Scale), -along * track.Scale);
            }
        }
    }

    private static int SlicesOf(RideTrack track) => (int)MathF.Round(track.Round / SliceLength);

    /// <summary>The cable is one metre of line, stretched later; the hook a small ring; the anchor a rock, as on the Lab map, with a sling round it.</summary>
    private static void AddWinching(HologramMesh mesh, float scale, float height)
    {
        mesh.AddLine(Cable, Vector3.Zero, Vector3.UnitZ);
        for (var i = 0; i < StrapCount; i++)
        {
            mesh.AddLine(Straps + i, Vector3.Zero, Vector3.UnitZ);
        }

        mesh.AddCircle(Hook, Vector3.Zero, Vector3.UnitZ, 0.07f * scale, 16);
        mesh.AddCircle(Hook, Vector3.Zero, Vector3.UnitX, 0.07f * scale, 16);

        var size = 2f * height; // Hooked half way up.
        var radii = new Vector3(1.25f, 1.35f, 1.2f) * size;
        var middle = new Vector3(0f, -height, -RockReach * scale);
        var course = new CourseMesh();
        course.AddRock(middle + new Vector3(0f, size - radii.Y, 0f), radii, 0.7f, 11UL, Stone);
        var faces = new PropVertex[course.Indices.Length];
        for (var i = 0; i < faces.Length; i++)
        {
            var vertex = course.Vertices[course.Indices[i]];
            faces[i] = new PropVertex { Position = vertex.Position, Normal = VertexPacking.PackSnorm(vertex.Normal), Color = VertexPacking.PackUnorm(vertex.Color) };
        }

        mesh.AddSolid(Rock, faces, 0.7f);
        AddSling(mesh, faces);
    }

    /// <summary>A sling pulled tight round the rock at the height of the hook, which is the origin: the convex outline of both.</summary>
    private static void AddSling(HologramMesh mesh, PropVertex[] faces)
    {
        var points = new List<Vector3> { Vector3.Zero };
        for (var i = 0; i < faces.Length; i++)
        {
            var a = faces[i].Position;
            var b = faces[i % 3 == 2 ? i - 2 : i + 1].Position;
            if (a.Y < 0f != b.Y < 0f)
            {
                points.Add(Vector3.Lerp(a, b, a.Y / (a.Y - b.Y)));
            }
        }

        // From the hook, always on to the point that leaves all the others on the same side.
        var from = Vector3.Zero;
        for (var i = 0; i < points.Count; i++)
        {
            var to = from;
            foreach (var point in points)
            {
                var side = Vector3.Cross(to - from, point - from).Y;
                if (to == from || side > 0f || (side == 0f && Vector3.Distance(from, point) > Vector3.Distance(from, to)))
                {
                    to = point;
                }
            }

            mesh.AddLine(Sling, from, to);
            from = to;
            if (from == Vector3.Zero)
            {
                break;
            }
        }
    }

    /// <summary>Moves the slices to where the ride is, and the cable of its winch.</summary>
    /// <param name="loadRaised">How high the load of a trailer is off its place, m, with its straps.</param>
    /// <param name="wave">Distance reached by the shock of the landing, units of the track; negative for none.</param>
    /// <param name="waveStrength">0 to 1.</param>
    public static void Place(BlueprintRide ride, float loadRaised, Span<HologramPart> parts, Vector3 color, Vector3 cableColor, float wave, float waveStrength)
    {
        PlaceCable(ride, parts, cableColor);
        PlaceStraps(ride, loadRaised, parts, cableColor);
        var scale = ride.Track.Scale;
        for (var i = 0; i < SlicesOf(ride.Track); i++)
        {
            var ahead = MathF.IEEERemainder((i * SliceLength) - (ride.Distance / scale), ride.Track.Round);
            var middle = MathF.Abs(ahead + (SliceLength * 0.5f));
            var shows = 1f - Math.Clamp((middle - Clear) / (Gone - Clear), 0f, 1f);
            var crest = wave >= 0f ? waveStrength * MathF.Exp(-(middle - wave) * (middle - wave) / 12f) : 0f;
            ref var part = ref parts[i];
            part.World = Matrix4x4.CreateTranslation(0f, 0f, -ahead * scale);
            part.Color = new Vector4(Vector3.Lerp(color, Vector3.One, crest * 0.6f), shows * shows * (1f + (2.5f * crest)));
            part.State = new Vector4(0f, 0f, 0f, 1f);
        }
    }

    /// <summary>They are pulled from the load down to the floor.</summary>
    private static void PlaceStraps(BlueprintRide ride, float raised, Span<HologramPart> parts, Vector3 color)
    {
        var straps = ride.Straps;
        for (var i = 0; i < StrapCount; i++)
        {
            ref var part = ref parts[Straps + i];
            part.Color = new Vector4(color, i < straps.Length ? 1f : 0f);
            part.State = new Vector4(0.5f, 0f, 0f, 1f);
            if (i < straps.Length)
            {
                var way = straps[i].Floor - straps[i].Load;
                part.World = Matrix4x4.CreateScale(1f, 1f, MathF.Max(way.Length() * ride.Strapped, 0.01f))
                    * Matrix4x4.CreateWorld(straps[i].Load + new Vector3(0f, raised, 0f), -Vector3.Normalize(way), Vector3.UnitY);
            }
        }
    }

    private static void PlaceCable(BlueprintRide ride, Span<HologramPart> parts, Vector3 color)
    {
        var shown = ride.CableReach > 0f ? 1f : 0f;
        var away = MathF.Abs(ride.Anchor.Z) / ride.Track.Scale;
        var line = ride.CableEnd - ride.CableStart;
        var length = MathF.Max(line.Length(), 0.01f);
        var facing = Matrix4x4.CreateWorld(Vector3.Zero, -line / length, Vector3.UnitY); // +Z along the cable.
        parts[Cable].World = Matrix4x4.CreateScale(1f, 1f, length) * facing * Matrix4x4.CreateTranslation(ride.CableStart);
        parts[Cable].Color = new Vector4(color, shown);
        parts[Cable].State = new Vector4(0.5f, 1f, 0f, 1f);
        parts[Hook].World = facing * Matrix4x4.CreateTranslation(ride.CableEnd);
        parts[Hook].Color = new Vector4(color, shown);
        parts[Hook].State = new Vector4(0.5f, 0f, 0f, 1f);
        parts[Sling].World = parts[Rock].World = Matrix4x4.CreateTranslation(ride.Anchor);
        parts[Sling].Color = new Vector4(color, ride.CableReach >= 1f ? 1f : 0f);
        parts[Sling].State = new Vector4(0.5f, 0f, 0f, 1f);
        parts[Rock].Color = new Vector4(Stone, ride.Track.HasHill ? 1f - Math.Clamp((away - Clear) / (Gone - Clear), 0f, 1f) : 0f);
        parts[Rock].State = new Vector4(0f, 0f, RockOpacity, 1f);
    }
}
