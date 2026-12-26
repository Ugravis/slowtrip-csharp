using System.Numerics;
using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.Vehicles.Display;

/// <summary>A bicycle taken apart.</summary>
public sealed partial class VehicleBlueprint
{
    /// <summary>As drawn: wheels straight, cranks level, the right one ahead.</summary>
    public CyclePose CyclePose => new(Definition, _wheels[0], _wheels[2], MathF.PI * 0.5f);

    private BlueprintPart[] BuildCycleParts(CycleDefinition cycle)
    {
        const float ShownGear = 2.5f; // Turns of the wheels for one of the cranks.
        const float HubHalfWidth = 0.055f;
        var parts = new List<BlueprintPart>();
        var d = Definition;
        var frame = cycle.Frame;
        var bar = cycle.Handlebar;
        var crank = cycle.Crank;
        var unit = d.Chassis.Height;
        var (front, rear) = (_wheels[0].Center, _wheels[2].Center);
        var up = Vector3.UnitY * unit;
        var ahead = -Vector3.UnitZ * unit;
        var aside = Vector3.UnitX * unit;
        var tube = frame.TubeRadius;

        Add(BlueprintPartKind.Frame, new Vector3(-HubHalfWidth, crank.Height - tube, frame.HeadBottom.Position.Z), new Vector3(HubHalfWidth, frame.HeadTop.Height, rear.Z), Vector3.Zero);
        Add(BlueprintPartKind.Fork, new Vector3(-0.08f, front.Y, front.Z), new Vector3(0.08f, frame.HeadBottom.Height, frame.HeadBottom.Position.Z), ahead * 0.3f);
        var reach = bar.Drop ? HandlebarDefinition.HoodReach + 0.05f : 0.02f;
        Add(BlueprintPartKind.Handlebar, new Vector3(-bar.HalfWidth, bar.Height - (bar.Drop ? 0.14f : 0.03f), bar.Position.Z - reach), new Vector3(bar.HalfWidth, bar.Height + 0.03f, bar.Position.Z + 0.05f), (up * 0.3f) + (ahead * 0.1f));
        var saddle = frame.Saddle.Position;
        Add(BlueprintPartKind.Seat, new Vector3(-0.07f, frame.SeatTop.Height, saddle.Z - 0.13f), new Vector3(0.07f, frame.Saddle.Height, saddle.Z + 0.13f), up * 0.3f);
        parts.Add(new BlueprintPart
        {
            Kind = BlueprintPartKind.Cranks,
            Center = crank.Position,
            HalfExtents = new Vector3(crank.PedalOffset + 0.045f, crank.Length, crank.Length),
            Axis = -Vector3.UnitX, // Forward is -Z.
            Ratio = 1f / ShownGear,
            Explode = (aside * 0.35f) - (up * 0.05f),
        });
        Add(BlueprintPartKind.Chain, new Vector3(0.03f, rear.Y - 0.15f, crank.Position.Z - crank.RingRadius), new Vector3(0.06f, rear.Y + 0.1f, rear.Z + 0.1f), aside * 0.2f);
        for (var a = 0; a < 2; a++)
        {
            var size = d.Axles[a].Wheel;
            var outwards = a == 0 ? ahead : -ahead;
            Wheel(BlueprintPartKind.Wheel, a * 2, size, size.RimFlangeRadius, outwards * 0.45f);
            Wheel(BlueprintPartKind.Tire, a * 2, size, size.Radius, (outwards * 0.45f) - (aside * 0.35f));
        }

        Lamp(BlueprintPartKind.Headlamps, d.Lights.Head, (up * 0.3f) + (ahead * 0.25f));
        Lamp(BlueprintPartKind.TailLamps, d.Lights.Tail, (up * 0.3f) - (ahead * 0.1f));
        parts.Add(new BlueprintPart { Kind = BlueprintPartKind.CenterOfMass, Center = d.Chassis.CenterOfMass, HalfExtents = new Vector3(CenterOfMassRadius * 0.6f) });
        return [.. parts];

        void Add(BlueprintPartKind kind, Vector3 min, Vector3 max, Vector3 explode) =>
            parts.Add(new BlueprintPart { Kind = kind, Center = (min + max) * 0.5f, HalfExtents = (max - min) * 0.5f, Explode = explode });

        void Lamp(BlueprintPartKind kind, LampDefinition lamp, Vector3 explode) =>
            parts.Add(new BlueprintPart { Kind = kind, Center = lamp.Position(1f), HalfExtents = new Vector3(lamp.Width, lamp.FaceHeight, lamp.Depth) * 0.5f, Explode = explode });

        void Wheel(BlueprintPartKind kind, int wheel, WheelDefinition size, float radius, Vector3 explode) => parts.Add(new BlueprintPart
        {
            Kind = kind,
            Index = wheel,
            Center = _wheels[wheel].Center,
            HalfExtents = new Vector3(MathF.Max(size.Width * 0.5f, 0.02f), radius, radius),
            Axis = -Vector3.UnitX,
            Ratio = 1f,
            Explode = explode,
        });
    }
}
