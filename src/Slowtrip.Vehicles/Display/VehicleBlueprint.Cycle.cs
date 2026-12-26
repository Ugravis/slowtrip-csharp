using System.Numerics;
using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.Vehicles.Display;

/// <summary>A two-wheeler taken apart.</summary>
public sealed partial class VehicleBlueprint
{
    /// <summary>As drawn: wheels straight, cranks level, the right one ahead.</summary>
    public CyclePose CyclePose => new(Definition, _wheels[0], _wheels[2], MathF.PI * 0.5f);

    private BlueprintPart[] BuildCycleParts(CycleDefinition cycle)
    {
        const float ShownGear = 2.5f; // Turns of the wheels for one of the cranks.
        var half = cycle.Motor != null ? 0.12f : 0.055f; // Of the frame.
        var parts = new List<BlueprintPart>();
        var d = Definition;
        var frame = cycle.Frame;
        var bar = cycle.Handlebar;
        var middle = cycle.Middle;
        var unit = d.Chassis.Height;
        var (front, rear) = (_wheels[0].Center, _wheels[2].Center);
        var up = Vector3.UnitY * unit;
        var ahead = -Vector3.UnitZ * unit;
        var aside = Vector3.UnitX * unit;
        var tube = frame.TubeRadius;

        Add(BlueprintPartKind.Frame, new Vector3(-half, middle.Y - tube, frame.HeadBottom.Position.Z), new Vector3(half, frame.HeadTop.Height, rear.Z), Vector3.Zero);
        Add(BlueprintPartKind.Fork, new Vector3(-half - 0.025f, front.Y, front.Z), new Vector3(half + 0.025f, frame.HeadBottom.Height, frame.HeadBottom.Position.Z), ahead * 0.3f);
        var reach = bar.Drop ? HandlebarDefinition.HoodReach + 0.05f : 0.02f;
        Add(BlueprintPartKind.Handlebar, new Vector3(-bar.HalfWidth, bar.Height - (bar.Drop ? 0.14f : 0.03f), bar.Position.Z - reach), new Vector3(bar.HalfWidth, bar.Height + 0.03f, bar.Position.Z + 0.05f), (up * 0.3f) + (ahead * 0.1f));
        var saddle = frame.Saddle.Position;
        Add(BlueprintPartKind.Seat, new Vector3(-0.07f, frame.SeatTop.Height, saddle.Z - 0.13f), new Vector3(0.07f, frame.Saddle.Height, saddle.Z + 0.13f), up * 0.3f);
        if (cycle.Pedals is { } pedals)
        {
            AddPedals(pedals.Crank);
        }
        else
        {
            AddMotor(cycle.Motor!);
        }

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

        void AddPedals(CrankDefinition crank)
        {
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
        }

        void AddMotor(MotorcycleDefinition motor)
        {
            Box(BlueprintPartKind.Engine, 0, Layout.Engine.Center, Layout.Engine.HalfExtents, -aside * 0.35f);
            Box(BlueprintPartKind.Gearbox, 0, Layout.Gearbox.Center, Layout.Gearbox.HalfExtents, -aside * 0.6f);
            Box(BlueprintPartKind.Radiator, 0, d.Engine.Radiator.Position, d.Engine.Radiator.HalfExtents, (ahead * 0.15f) - (aside * 0.4f));
            Box(BlueprintPartKind.Battery, 0, d.Engine.Battery.Position, d.Engine.Battery.HalfExtents, up * 0.2f);
            var exhaust = d.Engine.Exhaust;
            var (low, high) = (exhaust.Path[0].Position, exhaust.Path[0].Position);
            foreach (var point in exhaust.Path)
            {
                (low, high) = (Vector3.Min(low, point.Position), Vector3.Max(high, point.Position));
            }

            Add(BlueprintPartKind.Exhaust, low - new Vector3(exhaust.MufflerRadius), high + new Vector3(exhaust.MufflerRadius), aside * 0.35f);
            for (var i = 0; i < d.Fuel.Tanks.Length; i++)
            {
                Box(BlueprintPartKind.FuelTank, i, d.Fuel.Tanks[i].Position, d.Fuel.Tanks[i].HalfExtents, up * 0.55f);
            }

            for (var i = 0; i < motor.Panels.Length; i++)
            {
                var panel = motor.Panels[i];
                Box(BlueprintPartKind.Body, i, panel.Position, panel.HalfExtents, panel.Offset == 0f ? up * 0.8f : aside * (MathF.Sign(panel.Offset) * 0.6f));
            }

            Add(BlueprintPartKind.Chain, new Vector3(-0.12f, rear.Y - 0.1f, middle.Z), new Vector3(-0.09f, rear.Y + 0.1f, rear.Z + 0.1f), -aside * 0.2f);
        }

        void Box(BlueprintPartKind kind, int index, Vector3 center, Vector3 half, Vector3 explode) =>
            parts.Add(new BlueprintPart { Kind = kind, Index = index, Center = center, HalfExtents = half, Explode = explode });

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
