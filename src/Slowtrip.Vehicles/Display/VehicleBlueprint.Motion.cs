using System.Numerics;
using Slowtrip.Physics;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Interiors;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.Vehicles.Display;

/// <summary>Parts that move on their own: tipping bed, doors, ramps, legs, drawbar, post and fifth wheel.</summary>
public sealed partial class VehicleBlueprint
{
    private const float UnfoldedFold = 0.65f; // Of the most an articulated vehicle folds: all of it crowds the drawing.
    private const float PostRest = 0.2f; // m a gooseneck's post hangs under the neck while it waits, as in game.
    private const float SlideShare = 0.4f; // Of a ramp's way: out of its slot...
    private const float HookShare = 0.2f; // ...then up onto its hinge; the rest, down.

    /// <summary>It has something to open, put down or raise: see <see cref="Unfolded"/>.</summary>
    public bool Unfolds => Definition.Interior != null || Definition.Tipper != null || Definition.Articulation != null || Definition.Trailer is { Deck: not null } or { Coupling: CouplingKind.Gooseneck }
        || Array.Exists(Definition.Hitches, h => h.Kind.IsLifted());

    /// <summary>How far its ramps reach behind it once down, m; 0 without any.</summary>
    public float RampReach => Definition.Trailer?.Deck is { } deck ? deck.Ramps.Length * MathF.Cos(deck.RampDown(Definition.Chassis)) : 0f;

    /// <summary>Everything it has open, down or raised, <paramref name="share"/> of the way, on top of <paramref name="motion"/>.</summary>
    public BlueprintMotion Unfolded(in BlueprintMotion motion, float share)
    {
        var lift = 0f;
        foreach (var hitch in Definition.Hitches)
        {
            lift = hitch.Kind.IsLifted() ? hitch.RaisedHeight - hitch.Height : lift;
        }

        return motion with
        {
            Doors = share,
            InnerDoors = share,
            Ramps = share,
            Tip = share,
            Fold = share * UnfoldedFold,
            Stands = share,
            NeckRamps = share,
            PostDown = MathF.Max(motion.PostDown, share),
            HitchLift = motion.Hitched ? motion.HitchLift : lift * share,
        };
    }

    /// <summary>Bit per kind of part that is enough to tell a vehicle by its outline.</summary>
    public static readonly ulong Silhouette = MaskOf(BlueprintPartKind.Body) | MaskOf(BlueprintPartKind.Cab) | MaskOf(BlueprintPartKind.Turret) | MaskOf(BlueprintPartKind.Tipper) | MaskOf(BlueprintPartKind.HingedBody) | MaskOf(BlueprintPartKind.Tire) | MaskOf(BlueprintPartKind.Track)
        | MaskOf(BlueprintPartKind.Hitch);

    /// <summary>Where a part goes from where it is at rest, assembled, in vehicle space.</summary>
    public Matrix4x4 Move(in BlueprintPart part, in BlueprintMotion motion)
    {
        var d = Definition;
        if (motion.Fold != 0f && d.Articulation is { } hinge)
        {
            return Folded(part, motion.Fold * hinge.Most);
        }

        switch (part.Kind)
        {
            case BlueprintPartKind.Door when motion.Doors > 0f:
                var door = d.Interior!.Doors[part.Index / DoorShape.MaxLeaves];
                var leaf = part.Index % DoorShape.MaxLeaves;
                return Between(DoorShape.Leaf(d, door, leaf, 0f), DoorShape.Leaf(d, door, leaf, motion.Doors));
            case BlueprintPartKind.Tipper or BlueprintPartKind.Cargo or BlueprintPartKind.Ram or BlueprintPartKind.Tailgate when motion.Tip > 0f && d.Tipper is { } tipper:
                return Tipped(tipper, part, motion.Tip);
            case BlueprintPartKind.Shower when motion.InnerDoors > 0f && part.Index >= d.Interior!.Furniture.Length:
                var inner = d.Interior.Doors[part.Index - d.Interior.Furniture.Length];
                return Between(DoorShape.Leaf(d, inner, 0, 0f), DoorShape.Leaf(d, inner, 0, motion.InnerDoors));
            case BlueprintPartKind.LandingLegs when part.Index == Stands:
                var hung = Vehicle.StandTop(d.Chassis, 0).Y;
                var raised = 1f - (Vehicle.StandRaisedFoot(d.Chassis) / hung);
                return Matrix4x4.CreateScale(1f, float.Lerp(raised, 1f, motion.Stands), 1f, new Vector3(0f, hung, 0f));
            case BlueprintPartKind.Ramp when motion.NeckRamps > 0f && part.Index >= 2:
                var deck = d.Trailer!.Deck!;
                var down = deck.NeckRampDown(d.Chassis);
                return Between(deck.NeckRamp(d.Chassis, part.Index - 2, down), deck.NeckRamp(d.Chassis, part.Index - 2, float.Lerp(down, MathF.PI, motion.NeckRamps)));
            case BlueprintPartKind.Ramp when motion.Ramps > 0f && part.Index < 2:
                return Between(RampAt(part.Index, 0f), RampAt(part.Index, motion.Ramps));
            case BlueprintPartKind.LandingLegs when part.Index == 0 && motion.LegsUp > 0f:
                var legs = d.Trailer!.Legs;
                var raise = legs.RaisedHeight * motion.LegsUp;
                return legs.Offset > 0f // Into their sheaths; a jockey wheel goes up whole.
                    ? Matrix4x4.CreateScale(1f, (legs.Top - raise) / legs.Top, 1f, new Vector3(0f, legs.Top, 0f))
                    : Matrix4x4.CreateTranslation(0f, raise, 0f);
            case BlueprintPartKind.Drawbar when motion.DrawbarShift != 0f:
                var coupler = d.Trailer!.Coupler;
                var root = DrawbarRoot(d, d.Trailer);
                return Matrix4x4.CreateRotationX(MathF.Asin(motion.DrawbarShift / (root.Z - coupler.Z)), root);
            case BlueprintPartKind.Coupler when d.Trailer!.Coupling == CouplingKind.Gooseneck:
                return Matrix4x4.CreateTranslation(0f, (d.NoseBottom - PostRest - d.Trailer.CouplerHeight) * (1f - motion.PostDown), 0f);
            case BlueprintPartKind.Coupler when motion.DrawbarShift != 0f:
                return Matrix4x4.CreateTranslation(0f, motion.DrawbarShift, 0f);
            case BlueprintPartKind.Hitch when motion.HitchLift != 0f && d.Hitches[part.Index].Kind.IsLifted():
                return Matrix4x4.CreateTranslation(0f, motion.HitchLift, 0f);
            default:
                return Matrix4x4.Identity;
        }
    }

    /// <summary>Where a part of an articulated vehicle goes from where it is straight ahead when it is folded by <paramref name="angle"/>, radians, to the right.</summary>
    internal Matrix4x4 Folded(in BlueprintPart part, float angle)
    {
        var d = Definition;
        if (d.Articulation is not { } hinge)
        {
            return Matrix4x4.Identity;
        }

        var turned = hinge.Turn(angle);
        if (part.Kind != BlueprintPartKind.Ram)
        {
            var axle = part.Kind switch
            {
                BlueprintPartKind.HalfShaft or BlueprintPartKind.Wheel or BlueprintPartKind.Tire => part.Index / 2,
                BlueprintPartKind.Track when d.BogieTracks != null => BogieAxle(part.Index),
                BlueprintPartKind.AxleBeam or BlueprintPartKind.Suspension or BlueprintPartKind.Differential or BlueprintPartKind.Propshaft => part.Index, // The shaft up to the hinge comes after every axle.
                _ => int.MaxValue,
            };
            var along = part.Kind switch // Of what may be on either frame.
            {
                BlueprintPartKind.EngineBay or BlueprintPartKind.Engine or BlueprintPartKind.Radiator or BlueprintPartKind.Fan or BlueprintPartKind.Battery or BlueprintPartKind.Exhaust
                    or BlueprintPartKind.Gearbox or BlueprintPartKind.TransferCase or BlueprintPartKind.InputShaft or BlueprintPartKind.OilTank => d.Engine.Block.Forward,
                BlueprintPartKind.FuelTank or BlueprintPartKind.FuelFiller or BlueprintPartKind.Cargo or BlueprintPartKind.TailLamps => -part.Center.Z,
                _ => float.NaN,
            };
            if (part.Kind == BlueprintPartKind.Propshaft && part.Index == Layout.HingeShaft)
            {
                return Layout.IsHinged(part.Index) ? turned : Matrix4x4.Identity;
            }

            return (!float.IsNaN(along) && d.IsHingedAt(along)) || part.Kind is BlueprintPartKind.HingedFrame or BlueprintPartKind.HingedBody || (part.Kind == BlueprintPartKind.TowPoint && d.IsHinged(d.TowPoints[part.Index].Side)) || (part.Kind == BlueprintPartKind.Winch && d.IsHinged(d.Winches[part.Index].Side)) || (axle < d.Axles.Length && d.IsHinged(axle)) ? turned : Matrix4x4.Identity;
        }

        if (part.Index >= hinge.Rams.Length * 2)
        {
            return Matrix4x4.Identity; // Under the cab.
        }

        var ram = hinge.Rams[part.Index / 2];
        var shut = hinge.ShutLength(ram);
        var (from, to) = (RamPose.Of(ram, Matrix4x4.Identity, shut), RamPose.Of(ram, turned, shut));
        var (before, after) = (from.Tip - from.Base, to.Tip - to.Base);
        var turn = Matrix4x4.CreateRotationY(MathF.Atan2(after.X, after.Z) - MathF.Atan2(before.X, before.Z)); // They lie level.
        return part.Index % 2 == 0
            ? Matrix4x4.CreateTranslation(-from.Base) * turn * Matrix4x4.CreateTranslation(to.Base)
            : Matrix4x4.CreateTranslation(-from.Tip) * turn * Matrix4x4.CreateTranslation(to.Tip);
    }

    private static Matrix4x4 Tipped(TipperDefinition tipper, in BlueprintPart part, float share)
    {
        var angle = tipper.Highest * share;
        var tilt = tipper.Tilt(angle);
        if (part.Kind == BlueprintPartKind.Tailgate)
        {
            return tipper.Swing(MathF.Min(angle, tipper.Tailgate!.MaxAngle * (MathF.PI / 180f))) * tilt;
        }

        if (part.Kind != BlueprintPartKind.Ram)
        {
            return tilt;
        }

        var ram = tipper.Rams[part.Index / 2];
        var (from, to) = (RamPose.Of(ram, Matrix4x4.Identity), RamPose.Of(ram, tilt));
        var (before, after) = (from.Tip - from.Base, to.Tip - to.Base);
        var turn = Matrix4x4.CreateRotationX(MathF.Atan2(-after.Y, after.Z) - MathF.Atan2(-before.Y, before.Z));
        return part.Index % 2 == 0
            ? Matrix4x4.CreateTranslation(-from.Base) * turn * Matrix4x4.CreateTranslation(to.Base)
            : Matrix4x4.CreateTranslation(-from.Tip) * turn * Matrix4x4.CreateTranslation(to.Tip);
    }

    /// <summary>Index of the rear stands among the <see cref="BlueprintPartKind.LandingLegs"/>. Their shape is down, on the ground.</summary>
    public const int Stands = 2;

    private static Vector3 DrawbarRoot(VehicleDefinition d, TrailerDefinition trailer) => trailer.DrawbarRoot is { } root
        ? new Vector3(0f, root.Height, -root.Forward)
        : new Vector3(0f, d.FrameTop, -trailer.FrameFront(d.Chassis));

    /// <summary>A loading ramp on its way, 0 stowed to 1 on the ground.</summary>
    private ColliderBox RampAt(int side, float way)
    {
        var deck = Definition.Trailer!.Deck!;
        var c = Definition.Chassis;
        if (deck.Ramps.Stow == RampStow.Upright)
        {
            return deck.Ramp(c, side, 1f, 1f, float.Lerp(RampMotion.Upright, deck.RampDown(c), way));
        }

        var slid = MathF.Min(way / SlideShare, 1f);
        var hooked = Math.Clamp((way - SlideShare) / HookShare, 0f, 1f);
        var down = Math.Clamp((way - SlideShare - HookShare) / (1f - SlideShare - HookShare), 0f, 1f);
        return deck.Ramp(c, side, slid, hooked, deck.RampDown(c) * down);
    }

    private static Matrix4x4 Between(in ColliderBox from, in ColliderBox to) =>
        Matrix4x4.CreateTranslation(-from.Center) * Matrix4x4.CreateFromQuaternion(Quaternion.Conjugate(from.Rotation)) * Matrix4x4.CreateFromQuaternion(to.Rotation)
            * Matrix4x4.CreateTranslation(to.Center);

    /// <summary>The upright box around a turned one: its middle and half its size.</summary>
    private static (Vector3 Center, Vector3 Half) Around(in ColliderBox box)
    {
        var h = box.HalfExtents;
        var x = Vector3.Abs(Vector3.Transform(new Vector3(h.X, 0f, 0f), box.Rotation));
        var y = Vector3.Abs(Vector3.Transform(new Vector3(0f, h.Y, 0f), box.Rotation));
        var z = Vector3.Abs(Vector3.Transform(new Vector3(0f, 0f, h.Z), box.Rotation));
        return (box.Center, x + y + z);
    }

    /// <summary>What a trailer has and a vehicle has not.</summary>
    /// <param name="up">Of the exploded view: the height of the vehicle.</param>
    private void AddTrailer(List<BlueprintPart> parts, TrailerDefinition trailer, Vector3 up)
    {
        var d = Definition;
        var c = d.Chassis;
        var ahead = new Vector3(0f, 0f, -0.35f * up.Y);
        var at = trailer.Coupler;
        if (trailer.Coupling.HasDrawbar())
        {
            var (low, high) = Empty;
            for (var side = -1f; side <= 1f; side += 2f)
            {
                Include(Vehicle.DrawbarBeam(d, at, side));
                if (trailer.DrawbarRoot is { } root)
                {
                    Include(Vehicle.DrawbarHanger(d, root, side));
                }
            }

            Add(BlueprintPartKind.Drawbar, 0, low, high, (up * 0.55f) + ahead);
            Add(BlueprintPartKind.Coupler, 0, at - new Vector3(0.1f, 0.04f, 0.1f), at + new Vector3(0.1f, 0.08f, 0.15f), (up * 0.55f) + (ahead * 2f));

            void Include(in ColliderBox box)
            {
                var (center, half) = Around(box);
                (low, high) = (Vector3.Min(low, center - half), Vector3.Max(high, center + half));
            }
        }
        else if (trailer.Coupling == CouplingKind.Gooseneck)
        {
            Add(BlueprintPartKind.Coupler, 0, at - new Vector3(0.09f, 0.04f, 0.09f), at with { Y = d.NoseBottom } + new Vector3(0.09f, 0f, 0.09f), ahead);
        }
        else
        {
            const float Plate = 0.42f;
            Add(BlueprintPartKind.Coupler, 0, at - new Vector3(Plate, 0.09f, Plate), at + new Vector3(Plate, 0.03f, Plate), ahead);
        }

        var legs = trailer.Legs;
        var foot = new Vector3(legs.Offset + 0.13f, 0f, 0.13f);
        Add(BlueprintPartKind.LandingLegs, 0, new Vector3(-foot.X, 0f, -legs.Forward - foot.Z), new Vector3(foot.X, legs.Top, -legs.Forward + foot.Z), Vector3.Zero);
        if (legs.Offset > 0f)
        {
            var sheath = new Vector3(legs.Offset + 0.07f, 0f, 0.07f);
            Add(BlueprintPartKind.LandingLegs, 1, new Vector3(-sheath.X, legs.RaisedHeight, -legs.Forward - sheath.Z), new Vector3(sheath.X, legs.Top, -legs.Forward + sheath.Z), up * 0.55f);
        }

        if (trailer.Deck is not { } deck)
        {
            return;
        }

        var (bottom, top) = Empty;
        foreach (var floor in deck.Floors(c))
        {
            bottom = Vector3.Min(bottom, floor.Center - floor.HalfExtents);
            top = Vector3.Max(top, floor.Center + floor.HalfExtents);
        }

        var left = Vehicle.StandTop(c, 0);
        var right = Vehicle.StandTop(c, 1);
        var plate = new Vector3(0.1f, 0f, 0.1f);
        Add(BlueprintPartKind.LandingLegs, Stands, (left with { Y = 0f }) - plate, right + plate, Vector3.Zero);
        Add(BlueprintPartKind.Deck, 0, bottom, top, up * 0.9f);
        for (var i = 0; i < (deck.NeckRampLength > 0f ? 4 : 2); i++)
        {
            var (center, half) = Around(i < 2 ? RampAt(i, 0f) : deck.NeckRamp(c, i - 2, deck.NeckRampDown(c)));
            Add(BlueprintPartKind.Ramp, i, center - half, center + half, (up * 1.2f) + (i < 2 ? -ahead : Vector3.Zero));
        }

        void Add(BlueprintPartKind kind, int index, Vector3 min, Vector3 max, Vector3 explode) =>
            parts.Add(new BlueprintPart { Kind = kind, Index = index, Center = (min + max) * 0.5f, HalfExtents = (max - min) * 0.5f, Explode = explode });
    }

    private static (Vector3 Min, Vector3 Max) Empty => (new Vector3(float.MaxValue), new Vector3(float.MinValue));
}
