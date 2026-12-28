using System.Numerics;
using Slowtrip.Physics;
using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.Vehicles.Simulation;

/// <summary>Damage points, what costs some (hits, suspension bottoming out), and what they do to the engine.</summary>
public sealed partial class Vehicle
{
    /// <summary>Share of the durability from which the engine loses power and stalls.</summary>
    public const float WornLevel = 0.8f;

    /// <summary>Points always left by the hit that would break the engine: the last chance. Only a hit taken from there breaks it.</summary>
    public const float LastChancePoints = 1f;

    private const float HitFree = 1.5f; // m/s (5 km/h) a hit takes away for free.
    private const float HitPoints = 3f; // Per (m/s)² above it: 7 at 3 m/s, 60 at 6, 170 at 9.
    private const float BottomingFree = 3f; // m/s a bump stop takes away for free: a landing at about 4.5 m/s, a 1 m fall...
    private const float AxleBottomingFree = 4.5f; // ...and at 5.5 to 7 m/s for a beam axle, made for it.
    private const float BottomingPoints = 6f; // Per (m/s)² above it, all the wheels at once.
    private const float MostPerImpact = 300f; // Points one impact costs at most, for a durability of 1000...
    private const float MostGrowth = 2f; // ...and times this for each 1000 more: 424 at 1500, 600 at 2000.
    private const float LightProp = 0.01f; // Of the vehicle's mass: what is lighter cannot be what stopped it.
    private const float ImpactTime = 0.3f; // s without a new point that end an impact: a crash is several hits at once.
    private const float LastChanceTime = 2f; // s without damage once at the last chance: the same crash does not finish it off.
    private const float PlacedTime = 1.5f; // s without damage once put somewhere: it may be dropped (VehicleFleet.Recover).
    private const float WornPowerLoss = 0.15f; // Share of the power lost at WornLevel...
    private const float LastPowerLoss = 0.5f; // ...and at the end.
    private const float WornStallTime = 40f; // Mean seconds between stalls at WornLevel...
    private const float LastStallTime = 10f; // ...and at the end.

    private readonly ImpactMeter[] _bottoming; // Per wheel.
    private readonly float _mostPerImpact;
    private ImpactMeter _hits;
    private float _damage;
    private float _quiet; // s since the last point.
    private float _shield; // s left without damage.
    private float _rigidStop; // m/s that rims and underbody parts took away this step, against what stopped them.
    private float _stepTime;
    private PhysicsWorld? _hitWorld; // Of the coming physics step.
    private Vector3 _freeVelocity; // The body's after the coming physics step, if it meets nothing.
    private float _stallIn = 1f; // Until the next stall, in mean times between two.
    private uint _random = 0x9E3779B9u;

    /// <summary>Damage taken, points: 0 intact, <see cref="VehicleDefinition.Durability"/> broken.</summary>
    public float Damage => _damage;

    /// <summary>Damage as a share of the durability, 0..1.</summary>
    public float DamageLevel => !Definition.TakesDamage ? 0f : _damage / Definition.Durability;

    /// <summary>The engine is dead: it does not start until <see cref="Repair"/>.</summary>
    public bool EngineBroken => Definition.TakesDamage && _damage >= Definition.Durability;

    /// <summary>The damaged engine stopped by itself, and was not started since.</summary>
    public bool Stalled { get; private set; }

    /// <summary>All the points hits ever cost, repaired or not: it only grows, so a reader sees new damage by comparing.</summary>
    public float TotalDamageTaken { get; private set; }

    /// <summary>Points of the current impact, or of the last one: hits close together make one, however many parts they reach.</summary>
    public float ImpactDamage { get; private set; }

    /// <summary>Sets the damage, points, up to the durability: the engine is then broken.</summary>
    public void SetDamage(float points)
    {
        _damage = Math.Clamp(points, 0f, Definition.Durability);
        if (EngineBroken)
        {
            StopEngine();
        }
    }

    /// <summary>As new. The engine stays off if it was.</summary>
    public void Repair()
    {
        _damage = 0f;
        Stalled = false;
        _stallIn = 1f;
    }

    private void TakeDamage(float points)
    {
        if (points <= 0f || _shield > 0f || EngineBroken)
        {
            return;
        }

        if (_quiet > ImpactTime)
        {
            ImpactDamage = 0f; // A new one.
        }

        _quiet = 0f;
        var before = _damage;
        points = MathF.Min(points, _mostPerImpact - ImpactDamage);
        var last = Definition.Durability - LastChancePoints;
        _damage = MathF.Min(before + points, Definition.Durability);
        if (before < last && _damage >= last)
        {
            _damage = last;
            _shield = LastChanceTime;
        }
        else if (EngineBroken)
        {
            StopEngine();
        }

        TotalDamageTaken += _damage - before;
        ImpactDamage += _damage - before;
    }

    /// <summary>A worn engine is weaker and stalls, more and more. Also for a sleeping vehicle: its engine may be idling.</summary>
    private void WearEngine(float dt)
    {
        var worn = (DamageLevel - WornLevel) / (1f - WornLevel);
        if (worn < 0f)
        {
            _powertrain.PowerLoss = 0f;
            return;
        }

        worn = MathF.Min(worn, 1f);
        _powertrain.PowerLoss = float.Lerp(WornPowerLoss, LastPowerLoss, worn);
        if (!EngineRunning)
        {
            return;
        }

        _stallIn -= dt / float.Lerp(WornStallTime, LastStallTime, worn);
        if (_stallIn <= 0f)
        {
            StopEngine();
            Stalled = true;
            DrawStall();
        }
    }

    /// <summary>The next stall comes after 0.5 to 1.5 times the mean time. Deterministic, like the rest of the simulation.</summary>
    private void DrawStall()
    {
        _random ^= _random << 13; // xorshift32.
        _random ^= _random >> 17;
        _random ^= _random << 5;
        _stallIn = 0.5f + (_random / (float)uint.MaxValue);
    }

    /// <summary>
    /// Every force of the step is applied: where they alone take the body. Whatever else the physics step
    /// does to its velocity is contacts, exactly, wherever they are: no contact callback needed.
    /// </summary>
    private void ExpectVelocity(PhysicsWorld world, float dt)
    {
        _stepTime = dt;
        _hitWorld = world;
        _freeVelocity = WholeVelocity + (((WholeForce / Mass) + world.Gravity) * dt);
    }

    /// <summary>
    /// After the physics step: the hits of the body, rims and underbody, and the springs on their bump stops.
    /// Against the static world only: other vehicles, loose props and its trailer cost nothing.
    /// </summary>
    private void MeasureDamage()
    {
        if (!Body.IsActive || _stepTime <= 0f || !Definition.TakesDamage) // Nothing to break.
        {
            _quiet = ImpactTime + 1f; // Asleep or just placed: the impact is over.
            return;
        }

        var dt = _stepTime;
        var pulled = Trailer != null ? _joint!.Impulse / Mass : Vector3.Zero; // By its trailer: no hit.
        pulled += TowBar != null ? TowBar.ImpulseFrom(this) / Mass : Vector3.Zero; // Nor by a tow bar.
        var hit = Vector3.Distance(WholeVelocity, _freeVelocity - pulled);
        if (hit > ImpactMeter.Fade * dt && (_hitWorld!.TouchesMovable(Body, LightProp * Mass) || (_hingedBody != null && _hitWorld.TouchesMovable(_hingedBody, LightProp * Mass)))) // Rare: only a hit asks.
        {
            hit = 0f;
        }

        var laden = Mass / Definition.RunningMass;
        var points = _hits.Step(hit + _rigidStop, HitFree, HitPoints, dt); // Rims and underbody only meet the static world.
        for (var i = 0; i < _wheels.Length; i++)
        {
            if (_axles[_layout[i].Axle].Suspension.IsUnsprung)
            {
                continue; // No suspension to bottom out.
            }

            var lost = _wheels[i].BumpForce * Gravity / (_layout[i].StaticLoad * laden) * dt; // Of the mass the wheel carries.
            var independent = !Definition.Axles[_layout[i].Axle].Suspension.IsBeam;
            points += _bottoming[i].Step(lost, independent ? BottomingFree : AxleBottomingFree, BottomingPoints / _wheels.Length, dt);
        }

        _rigidStop = 0f;
        _quiet += dt;
        TakeDamage(points);
        _shield = MathF.Max(_shield - dt, 0f);
    }

    /// <summary>Put somewhere: what it was hitting is over, and it may land hard.</summary>
    private void ForgetHits()
    {
        _hits = default;
        Array.Clear(_bottoming);
        _rigidStop = 0f;
        _stepTime = 0f;
        _shield = PlacedTime;
    }
}
