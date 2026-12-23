using System.Numerics;
using Slowtrip.Sim.Courses;

namespace Slowtrip.Sim.Interactables;

/// <summary>
/// A <see cref="SupplyDepot"/> and the <see cref="BaseCamp"/> it supplies, on flat ground, joined by a short painted road
/// with one bend to the right. Both stand on the right of the road. Build-time only: allocates.
/// </summary>
public sealed class SupplyRoute
{
    public const float RoadHalfWidth = 3.5f;

    /// <summary>
    /// Start on the Lab map, from the spawn's centre: past the fuel station, off to the right (-X). To drive towards -X; the
    /// road then bends away from the lanes, and passes the skid pad.
    /// </summary>
    public static readonly Vector2 LabOffset = new(-100f, -30f);

    private const float StraightLength = 18f;
    private const float BendRadius = 16f;
    private const float Gap = 2f; // Between a bay and the road's end.
    private const float DashLength = 3f; // Of the centre line, as many metres painted as not.

    private readonly float _ground;

    /// <param name="start">Middle of the depot's bay.</param>
    /// <param name="heading">Unit XZ direction driven there, towards the road.</param>
    public SupplyRoute(Vector3 start, Vector2 heading)
    {
        _ground = start.Y;
        const float BayToRoad = CargoBay.HalfLength + Gap;
        var origin = new Vector2(start.X, start.Z);
        Road = new RoadPath(origin + (heading * BayToRoad), heading).Straight(StraightLength).Arc(BendRadius, -90f).Straight(StraightLength);
        var arrival = Road.Headings[^1];
        var (depot, depotFacing) = Beside(origin, heading);
        var (camp, campFacing) = Beside(Road.End + (arrival * BayToRoad), arrival);
        Depot = SupplyDepot.Create(depot, depotFacing);
        Camp = BaseCamp.Create(camp, campFacing);
    }

    public Interactable Depot { get; }

    public Interactable Camp { get; }

    public RoadPath Road { get; }

    /// <summary>Edges of the road and its broken centre line. <paramref name="grid"/>: on ground showing the 1 m grid.</summary>
    public CourseMesh BuildPaint(bool grid)
    {
        var paint = new GroundPaint(_ground);
        paint.Mesh.Grid = grid;
        var along = 0f;
        for (var i = 0; i + 1 < Road.Points.Count; i++)
        {
            var (a, b) = (Road.Points[i], Road.Points[i + 1]);
            for (var side = -RoadHalfWidth; side <= RoadHalfWidth; side += 2f * RoadHalfWidth)
            {
                paint.Line(a + (Road.LeftAt(i) * side), b + (Road.LeftAt(i + 1) * side), GroundPaint.White);
            }

            if (along % (2f * DashLength) < DashLength)
            {
                paint.Line(a, b, GroundPaint.White);
            }

            along += Vector2.Distance(a, b);
        }

        return paint.Mesh;
    }

    /// <summary>Foot and facing of a site whose bay is at <paramref name="bay"/>, driven along <paramref name="heading"/>.</summary>
    private (Vector3 Foot, Vector2 Facing) Beside(Vector2 bay, Vector2 heading)
    {
        var left = new Vector2(heading.Y, -heading.X);
        var foot = bay - (left * CargoBay.Middle);
        return (new Vector3(foot.X, _ground, foot.Y), left);
    }
}
