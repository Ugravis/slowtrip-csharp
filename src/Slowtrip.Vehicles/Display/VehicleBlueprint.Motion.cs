using System.Numerics;
using Slowtrip.Physics;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Interiors;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.Vehicles.Display;

/// <summary>Parts that move on their own: doors, ramps, legs, drawbar, post and fifth wheel.</summary>
public sealed partial class VehicleBlueprint
{
    private const float PostRest = 0.2f; // m a gooseneck's post hangs under the neck while it waits, as in game.
    private const float SlideShare = 0.4f; // Of a ramp's way: out of its slot...
    private const float HookShare = 0.2f; // ...then up onto its hinge; the rest, down.

    /// <summary>Bit per kind of part that <see cref="BlueprintMotion.Doors"/> or <see cref="BlueprintMotion.Ramps"/> opens.</summary>
    public static readonly ulong Openings = MaskOf(BlueprintPartKind.Door) | MaskOf(BlueprintPartKind.Ramp);

    /// <summary>Bit per kind of part that is enough to tell a vehicle by its outline.</summary>
    public static readonly ulong Silhouette = MaskOf(BlueprintPartKind.Body) | MaskOf(BlueprintPartKind.Cab) | MaskOf(BlueprintPartKind.Tire)
        | MaskOf(BlueprintPartKind.Hitch);

    /// <summary>Where a part goes from where it is at rest, assembled, in vehicle space.</summary>
    public Matrix4x4 Move(in BlueprintPart part, in BlueprintMotion motion)
    {
        var d = Definition;
        switch (part.Kind)
        {
            case BlueprintPartKind.Door when motion.Doors > 0f:
                var door = d.Interior!.Doors[part.Index / DoorShape.MaxLeaves];
                var leaf = part.Index % DoorShape.MaxLeaves;
                return Between(DoorShape.Leaf(d, door, leaf, 0f), DoorShape.Leaf(d, door, leaf, motion.Doors));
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
