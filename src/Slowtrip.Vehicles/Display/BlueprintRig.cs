using System.Numerics;
using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.Vehicles.Display;

/// <summary>A trailer on the hitch of a vehicle, both blueprints standing on level ground: where it goes, and how large they are together. In the space of the vehicle.</summary>
public sealed class BlueprintRig
{
    private BlueprintRig(VehicleBlueprint tow, VehicleBlueprint trailer, HitchDefinition hitch)
    {
        Tow = tow;
        Trailer = trailer;
        Hitch = hitch;
        var definition = trailer.Definition.Trailer!;
        HitchPoint = hitch.PositionFor(definition.Coupling);
        var shift = definition.DrawbarShift(HitchPoint.Y);
        Coupler = definition.Coupler + new Vector3(0f, shift, 0f);
        Lift = HitchPoint.Y - Coupler.Y;
        AxlesBehind = AxlesBehindCoupler(trailer);
        Placement = Place(HitchPoint, MathF.Asin(Lift / AxlesBehind), 0f);
        TrailerMotion = new BlueprintMotion { LegsUp = 1f, PostDown = 1f, DrawbarShift = shift };
        TowMotion = new BlueprintMotion { Hitched = true, HitchLift = HitchPoint.Y - hitch.Height };

        var back = trailer.Middle - Coupler + HitchPoint; // As if level: the slope is slight.
        var front = MathF.Min(tow.Middle.Z - (tow.Size.Z * 0.5f), back.Z - (trailer.Size.Z * 0.5f));
        var rear = MathF.Max(tow.Middle.Z + (tow.Size.Z * 0.5f), back.Z + (trailer.Size.Z * 0.5f));
        Size = new Vector3(MathF.Max(tow.Size.X, trailer.Size.X), MathF.Max(tow.Size.Y, trailer.Size.Y), rear - front);
        Middle = new Vector3(0f, 0f, (front + rear) * 0.5f);
    }

    public VehicleBlueprint Tow { get; }

    public VehicleBlueprint Trailer { get; }

    public HitchDefinition Hitch { get; }

    /// <summary>What the trailer turns about, in the space of the vehicle...</summary>
    public Vector3 HitchPoint { get; }

    /// <summary>...and in its own, its drawbar at the height of the hitch.</summary>
    public Vector3 Coupler { get; }

    /// <summary>How much higher the hitch holds it than it stands level, m.</summary>
    public float Lift { get; }

    /// <summary>Middle of the trailer's axles behind its coupler, m.</summary>
    public float AxlesBehind { get; }

    /// <summary>Space of the trailer to that of the vehicle.</summary>
    public Matrix4x4 Placement { get; }

    /// <summary>What moves on each once coupled.</summary>
    public BlueprintMotion TowMotion { get; }

    public BlueprintMotion TrailerMotion { get; }

    /// <summary>Overall width, height and length.</summary>
    public Vector3 Size { get; }

    /// <summary>Middle of its length, on the ground.</summary>
    public Vector3 Middle { get; }

    /// <summary>The trailer takes the room of the goods.</summary>
    public bool BedTaken => Hitch.Kind == HitchKind.Gooseneck;

    /// <summary>The hitch of a vehicle for a trailer, null for none.</summary>
    public static HitchDefinition? HitchFor(VehicleDefinition tow, VehicleDefinition trailer) => trailer.Trailer is { } towed
        ? Array.Find(tow.Hitches, h => h.Kind.Accepts(towed.Coupling))
        : null;

    /// <summary>The two together, whichever is the trailer; null if they do not go together.</summary>
    public static BlueprintRig? Create(VehicleBlueprint a, VehicleBlueprint b)
    {
        var (tow, trailer) = a.Definition.Trailer == null ? (a, b) : (b, a);
        return HitchFor(tow.Definition, trailer.Definition) is { } hitch ? new BlueprintRig(tow, trailer, hitch) : null;
    }

    /// <summary>Space of the trailer to that of <paramref name="at"/>, where its coupler is.</summary>
    /// <param name="pitch">Nose up, rad.</param>
    /// <param name="roll">Right side up, rad.</param>
    public Matrix4x4 Place(Vector3 at, float pitch, float roll) =>
        Matrix4x4.CreateTranslation(-Coupler) * Matrix4x4.CreateRotationX(pitch) * Matrix4x4.CreateRotationZ(roll) * Matrix4x4.CreateTranslation(at);

    private static float AxlesBehindCoupler(VehicleBlueprint trailer)
    {
        var middle = 0f;
        foreach (var wheel in trailer.Wheels)
        {
            middle += wheel.Center.Z / trailer.Wheels.Length;
        }

        return middle - trailer.Definition.Trailer!.Coupler.Z;
    }
}
