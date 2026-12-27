using System.Numerics;
using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.Render.Vehicles;

/// <summary>
/// Dev look of what is between the belts (<see cref="TrackChassisKind"/>), in a few boxes. Looks only: what
/// runs into things is <see cref="VehicleDefinition.Hull"/>. Allocation-free.
/// </summary>
internal static class TrackChassis
{
    public const int MostBoxes = 4;

    /// <summary>Of the bar that holds the rollers of one belt.</summary>
    public const float BarRadius = 0.04f;

    private const float RailWidth = 0.09f;
    private const float RailHeight = 0.3f;

    /// <summary>A box, from its own space to the vehicle's.</summary>
    public readonly record struct Piece(Matrix4x4 Place, Vector3 HalfExtents);

    /// <summary>Where the bar that holds the rollers of one belt is: on their inner side, clear of them and of the wheels at its ends.</summary>
    public static float BarX(VehicleDefinition d) => (d.Axles[0].Track * 0.5f) - (d.Tracks!.BeltWidth * 0.3f) - 0.01f - BarRadius;

    /// <returns>How many boxes.</returns>
    public static int Build(VehicleDefinition d, Span<Piece> pieces)
    {
        var hull = d.Hull!;
        var half = new Vector3(hull.Width, hull.Top - hull.Bottom, hull.Length) * 0.5f;
        var middle = new Vector3(0f, hull.Bottom + half.Y, -hull.Forward);
        switch (d.Tracks!.Chassis)
        {
            case TrackChassisKind.Rails:
                // Two rails, joined at both ends by a plate up to the body.
                const float Plate = 0.04f; // Half its thickness.
                for (var i = 0; i < 2; i++)
                {
                    var way = i == 0 ? -1f : 1f;
                    pieces[i] = At(new Vector3(way * (half.X - (RailWidth * 0.5f)), hull.Bottom + (RailHeight * 0.5f), middle.Z), new Vector3(RailWidth, RailHeight, hull.Length - (4f * Plate)) * 0.5f);
                    pieces[2 + i] = At(middle + new Vector3(0f, 0f, way * (half.Z - Plate)), half with { Z = Plate });
                }

                return 4;
            case TrackChassisKind.Beams:
                // Under the turntable a block, from hook to hook, and two straight beams across to the posts of the return rollers.
                const float Block = 0.32f;
                const float Beam = 0.07f; // Half its thickness.
                var t = d.Tracks;
                var level = (t.Front.Height + t.Rear.Height) * 0.5f;
                var apart = (t.Front.Forward - t.Rear.Forward) * ((t.ReturnRollers / (t.ReturnRollers + 1f)) - 0.5f);
                pieces[0] = At(new Vector3(0f, (level - Beam + hull.Top) * 0.5f, middle.Z), new Vector3(Block, (hull.Top - level + Beam) * 0.5f, half.Z));
                pieces[1] = At(new Vector3(0f, level, middle.Z - apart), new Vector3(BarX(d), Beam, Beam));
                pieces[2] = At(new Vector3(0f, level, middle.Z + apart), new Vector3(BarX(d), Beam, Beam));
                return 3;
            case TrackChassisKind.Case:
                pieces[0] = At(middle, half with { X = half.X * 0.55f });
                return 1;
            default:
                pieces[0] = At(middle, half);
                return 1;
        }

        static Piece At(Vector3 center, Vector3 halfExtents) => new(Matrix4x4.CreateTranslation(center), halfExtents);
    }
}
