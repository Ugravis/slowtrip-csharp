using System.Numerics;
using Slowtrip.Physics;
using Slowtrip.Sim.Cargo;
using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.Vehicles.Simulation;

/// <summary>Goods on board, and the weight and balance they give the vehicle.</summary>
public sealed partial class Vehicle
{
    /// <summary>
    /// Part of the squat under the goods the load leveler takes back. The rest shows that the vehicle is loaded.
    /// </summary>
    private const float Leveling = 0.7f;

    private const float LeastPressure = 0.3f; // An air spring's, against that of the empty vehicle: relieved, it keeps enough to hold its shape.

    private readonly Vector3 _emptyInertiaBox;
    private readonly float _mainMass; // Of the body, empty: without the hinged frame of an articulated vehicle.
    private readonly Vector3 _mainCenter;
    private readonly SuspensionDefinition[] _suspensions; // Per axle: this vehicle's own, set for what it carries.
    private int _weighedCargo; // CargoStock.Version the mass was last worked out for.

    /// <summary>What it carries. Change its contents at any time: the vehicle weighs them at its next step.</summary>
    public CargoHold Cargo { get; }

    /// <summary>Goods can go in and out of it now: not in a bed that holds a gooseneck.</summary>
    public bool TakesGoods => Definition.LoadsGoods && !BedTaken;

    /// <summary>Total mass, goods included, kg.</summary>
    public float Mass { get; private set; }

    /// <summary>Of the vehicle and its goods, in vehicle space.</summary>
    public Vector3 CenterOfMass { get; private set; }

    /// <summary>Back to what it starts with: nothing, or a tank's liquid.</summary>
    private void ResetCargo()
    {
        Cargo.Contents.Clear();
        if (Cargo.Only is { } liquid)
        {
            Cargo.Contents[liquid] = Definition.Cargo.Litres / CargoCatalog.Of(liquid).Volume;
        }

        WeighCargo();
    }

    /// <summary>
    /// The goods or the vehicles on board changed: a new mass, centre of mass and inertia for the body. They lie evenly on the floor of the cargo
    /// box, as high as their volume. Only then: the rest of the time, a step compares two numbers. Allocates.
    /// </summary>
    private void WeighCargo()
    {
        if (_weighedCargo == Cargo.Contents.Version && !_loadsChanged)
        {
            return;
        }

        _loadsChanged = false;
        _weighedCargo = Cargo.Contents.Version;
        var empty = Definition.RunningMass;
        float goods = Cargo.Contents.Weight;
        var (center, half) = Goods();
        var emptyCenter = EmptyCenterOfMass;
        var tracks = TracksOn(hinged: false);
        Mass = empty + goods + TracksMass;
        foreach (var load in _loads)
        {
            Mass += load.Mass;
        }

        CenterOfMass = _weighedCenter = LadenCenter(center);
        if (Articulation != null)
        {
            WeighFrames(center, half * 2f, goods);
            UpdateBalance();
            return;
        }

        var inertia = PhysicsBody.BoxInertia(_emptyInertiaBox, empty, emptyCenter - CenterOfMass)
            + PhysicsBody.BoxInertia(half * 2f, goods, center - CenterOfMass) + PhysicsBody.BoxInertia(tracks.Size, tracks.Mass, tracks.Center - CenterOfMass) + LoadsInertia(CenterOfMass);
        Body.SetMass(Mass, CenterOfMass, inertia); // Awake: it settles on its springs.
        UpdateBalance();
        LevelSuspension();
        TowedBy?.LevelSuspension(); // It weighs on the hitch.
        if (StrappedTo is { } carrier)
        {
            carrier._loadsChanged = true;
        }
    }

    /// <summary>Each frame of an articulated vehicle takes the goods and the tracks it carries. Nothing for one that takes neither: both have their own mass, once and for all.</summary>
    private void WeighFrames(Vector3 goodsCenter, Vector3 goodsSize, float goods)
    {
        if (!Definition.HasCargo && BogieTracks == null)
        {
            return;
        }

        var hinge = Definition.Articulation!;
        for (var i = 0; i < _frames.Length; i++)
        {
            var hinged = i == 1;
            var (empty, center, size) = hinged ? (hinge.Mass, hinge.CenterOfMass, _hingedInertiaBox) : (_mainMass, _mainCenter, _emptyInertiaBox);
            var load = Definition.CargoHinged == hinged ? goods : 0f;
            var (tracks, tracksCenter, tracksSize) = TracksOn(hinged);
            var mass = empty + load + tracks;
            var middle = ((center * empty) + (goodsCenter * load) + (tracksCenter * tracks)) / mass;
            _frames[i].Body.SetMass(mass, middle, PhysicsBody.BoxInertia(size, empty, center - middle) + PhysicsBody.BoxInertia(goodsSize, load, goodsCenter - middle)
                + PhysicsBody.BoxInertia(tracksSize, tracks, tracksCenter - middle));
        }
    }

    /// <summary>The goods on the floor of the cargo box, wherever a tipping bed holds it: their middle and half their size, along the bed.</summary>
    private (Vector3 Center, Vector3 HalfExtents) Goods()
    {
        var (center, half) = Definition.Cargo.Filled(Cargo.VolumeShare);
        return (Tipper is { Lowered: false } tipper ? Vector3.Transform(center, tipper.Definition.Tilt(tipper.Angle)) : center, half);
    }

    /// <summary>Centre of <see cref="Mass"/>: the vehicle, its goods and the vehicles strapped on it.</summary>
    private Vector3 LadenCenter(Vector3 goods)
    {
        var moment = (EmptyCenterOfMass * Definition.RunningMass) + (goods * Cargo.Contents.Weight);
        foreach (var hinged in (ReadOnlySpan<bool>)[false, true])
        {
            var (tracks, center, _) = TracksOn(hinged);
            moment += center * tracks;
        }

        foreach (var load in _loads)
        {
            moment += LoadCenter(load) * load.Mass;
        }

        return moment / Mass;
    }

    /// <summary>
    /// Load leveler: stiffens each axle's springs for the load it really carries, so that the body goes down by
    /// 1 - <see cref="Leveling"/> of what the definition's springs would give, and stays about level. The dampers follow,
    /// to damp as well as when empty. Air springs give up nothing: they hold their height. An empty vehicle keeps the definition's springs exactly.
    /// </summary>
    private void LevelSuspension()
    {
        var hitched = Trailer?.CouplerLoad ?? 0f; // Goods like others, at the hitch.
        var added = hitched + _rideWeight;
        var weight = (Mass * Gravity) + added;
        var center = ((Mass * Gravity * -CenterOfMass.Z) + (hitched * (HitchInUse?.Forward ?? 0f)) + _rideMoment) / weight;
        StaticShares(Definition, center, out var share, out var slope);
        for (var a = 0; a < Definition.Axles.Length; a++)
        {
            var set = Definition.Axles[a].Suspension;
            var empty = _layout[a * 2].StaticLoad;
            var laden = MathF.Max(weight * (share + (slope * SupportForward(Definition, a))) * 0.5f, 0f);
            var stiffer = 1f;
            var damping = 1f;
            if (set.Spring == SpringKind.Air)
            {
                // Its valves hold the ride height, loaded or relieved: rate, pressure and load go together.
                stiffer = damping = MathF.Max(laden / MathF.Max(empty, 1f), LeastPressure);
            }
            else if ((Mass > Definition.RunningMass || added > 0f) && laden > empty)
            {
                stiffer = laden / (empty + ((1f - Leveling) * (laden - empty)));
                damping = MathF.Sqrt(stiffer * laden / MathF.Max(empty, 1f)); // Critical damping goes with √(rate × mass).
            }

            _suspensions[a].Stiffness = set.Stiffness * stiffer;
            _suspensions[a].Damping = set.Damping * damping;
            _suspensions[a].AntiRoll = set.AntiRoll * MathF.Max(stiffer, 1f);
        }
    }

    private const float RideFollow = 0.5f; // s for the leveler to follow what drives on or off the floor.
    private const float RideStep = 0.01f; // Share of the weight that is worth setting the springs again.

    private float _rideWeight; // N, of the vehicles loose on its floor, as the springs are set for...
    private float _rideMoment; // ...and that times how far ahead of the origin.
    private float _rideFelt; // The same, followed step by step.
    private float _rideFeltMoment;

    /// <summary>
    /// Vehicles come and go on the floor: the springs follow, those of the tractor too, as if they were goods already. Strapping them then changes nothing.
    /// </summary>
    internal void LevelForRide(float weight, float moment, float dt)
    {
        if (!Body.IsActive)
        {
            return;
        }

        var follow = MathF.Min(dt / RideFollow, 1f);
        _rideFelt += (weight - _rideFelt) * follow;
        _rideFeltMoment += (moment - _rideFeltMoment) * follow;
        var step = RideStep * Mass * Gravity;
        if (MathF.Abs(weight - _rideFelt) > step)
        {
            Body.ResetSleepTimer();
        }

        if (MathF.Abs(_rideFelt - _rideWeight) > step || MathF.Abs(_rideFeltMoment - _rideMoment) > step)
        {
            SetRide(_rideFelt, _rideFeltMoment);
            LevelSuspension();
            TowedBy?.LevelSuspension();
        }
    }

    private void SetRide(float weight, float moment)
    {
        (_rideWeight, _rideMoment) = weight < RideStep * Mass * Gravity ? (0f, 0f) : (weight, moment);
        (_rideFelt, _rideFeltMoment) = (weight, moment);
    }

    /// <summary>What depends on the mass and where it is: braking, tipping, mean wheel load.</summary>
    private void UpdateBalance()
    {
        var braking = 0f;
        var halfTrack = float.MaxValue;
        foreach (var axle in Definition.Axles)
        {
            braking += 2f * axle.BrakeTorque / (axle.Wheel.Radius * Mass);
            halfTrack = MathF.Min(halfTrack, axle.Track * 0.5f);
        }

        var height = MathF.Max(CenterOfMass.Y, 0.01f);
        var forward = -CenterOfMass.Z;
        var toAxle = MathF.Min(MathF.Abs(Definition.Axles[0].Forward - forward), MathF.Abs(Definition.Axles[^1].Forward - forward));
        FullBraking = braking;
        _tipThreshold = Definition.Cycle is { } cycle ? cycle.Cornering : halfTrack / height; // A rider leans.
        RollTipAngle = Definition.Cycle != null ? FallenAngle : MathF.Atan(_tipThreshold);
        PitchTipAngle = MathF.Atan(toAxle / height);
        NominalWheelLoad = Mass * Gravity / Definition.WheelCount;
    }
}
