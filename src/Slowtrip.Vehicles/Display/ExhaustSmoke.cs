using System.Numerics;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.Vehicles.Display;

/// <summary>One puff of <see cref="ExhaustSmoke"/>, in world space. Dead once <see cref="Age"/> reaches <see cref="Life"/>.</summary>
public struct SmokePuff
{
    public Vector3 Position;
    public Vector3 Velocity;
    public float Age;
    public float Life;

    /// <summary>Radius as it leaves the pipe, and what it gains over its life, m.</summary>
    public float Radius;
    public float Growth;

    /// <summary>Grey level, 0 black to 1 white.</summary>
    public float Shade;

    /// <summary>As it leaves the pipe, 0..1.</summary>
    public float Opacity;
}

/// <summary>
/// Smoke out of the exhausts, frame after frame: coughs on the starter, a dark burst as the engine catches, a haze at
/// idle, thicker with the revs and the load, darker for diesels and worn engines. Looks only. One fixed pool for all
/// vehicles, the oldest puffs replaced first: allocation-free after construction, and nothing to do without a running engine.
/// </summary>
public sealed class ExhaustSmoke
{
    private const int Capacity = 192; // Rate times life, for two pipes.
    private const float Drag = 2.5f; // 1/s, towards still air.
    private const float Rise = 0.7f; // m/s²: hot.
    private const float Carried = 0.35f; // Share of the vehicle's speed a puff leaves with: the wake holds the rest back.
    private const float BurstTime = 0.7f; // s
    private const float SmallestPipe = 0.035f; // m: thinner ones smoke as if this wide, to be seen at all.
    private const float MaxOpacity = 0.75f;
    private const float Jump = 5f; // m in a frame: moved there, no smoke in between.

    private readonly SmokePuff[] _puffs = new SmokePuff[Capacity];
    private readonly Pipe[] _pipes;
    private int _next;
    private float _longest; // s until the last puff is gone.
    private uint _random = 0x2545F491u;

    public ExhaustSmoke(int maxVehicles)
    {
        _pipes = new Pipe[maxVehicles];
    }

    /// <summary>The whole pool, dead puffs included, in no order.</summary>
    public ReadOnlySpan<SmokePuff> Puffs => _puffs;

    /// <summary>Some puffs may be alive.</summary>
    public bool Any => _longest > 0f;

    /// <summary>Moves the puffs, and lets new ones out of <paramref name="vehicles"/>, drawn at <paramref name="alpha"/> between their last two steps.</summary>
    /// <param name="dt">Seconds since the last frame; 0 while paused.</param>
    public void Update(ReadOnlySpan<Vehicle> vehicles, float alpha, float dt)
    {
        if (dt <= 0f)
        {
            return;
        }

        if (Any)
        {
            Move(dt);
        }

        for (var i = 0; i < Math.Min(vehicles.Length, _pipes.Length); i++)
        {
            Emit(vehicles[i], ref _pipes[i], alpha, dt);
        }
    }

    private void Move(float dt)
    {
        _longest -= dt;
        var kept = MathF.Exp(-Drag * dt);
        foreach (ref var puff in _puffs.AsSpan())
        {
            if (puff.Age < puff.Life)
            {
                puff.Age += dt;
                puff.Velocity = (puff.Velocity * kept) + new Vector3(0f, Rise * dt, 0f);
                puff.Position += puff.Velocity * dt;
            }
        }
    }

    private void Emit(Vehicle vehicle, ref Pipe pipe, float alpha, float dt)
    {
        var running = vehicle.EngineRunning;
        if (!running && !vehicle.Cranking)
        {
            pipe = default;
            return;
        }

        if (running && pipe.Cranked)
        {
            pipe.Burst = 1f;
        }

        pipe.Cranked = !running;
        pipe.Burst = MathF.Max(pipe.Burst - (dt / BurstTime), 0f);

        var d = vehicle.Definition;
        var exhaust = d.Engine.Exhaust;
        vehicle.InterpolateBodywork(alpha, out var position, out var rotation);
        var tip = exhaust.Path[^1].Position;
        var outwards = Vector3.Normalize(tip - exhaust.Path[^2].Position);
        var from = pipe.Placed && Vector3.DistanceSquared(position, pipe.LastPosition) < Jump * Jump ? pipe.LastPosition : position;
        pipe.LastPosition = position;
        pipe.Placed = true;

        var revs = Math.Clamp(vehicle.EngineRpm / d.Powertrain.MaxRpm, 0f, 1f);
        var load = running ? vehicle.EngineLoad : 0f;
        var worn = Math.Clamp((vehicle.DamageLevel - Vehicle.WornLevel) / (1f - Vehicle.WornLevel), 0f, 1f);
        var soot = exhaust.Soot;
        var rate = running ? 9f + (16f * revs) + (8f * load) + (20f * pipe.Burst) : 6f; // Per pipe and second.
        var opacity = running
            ? 0.26f + (0.1f * soot) + ((0.12f + (0.25f * soot)) * load) + ((0.3f + (0.15f * soot)) * pipe.Burst) + (0.3f * worn)
            : 0.25f + (0.1f * soot);
        var dark = MathF.Max(MathF.Max(soot * (0.35f + (0.5f * load)), (0.4f + (0.4f * soot)) * pipe.Burst), 0.8f * worn);

        pipe.Due += rate * dt;
        var count = (int)pipe.Due;
        pipe.Due -= count;
        count = Math.Min(count, 8); // A long frame.
        for (var i = 0; i < count; i++)
        {
            var at = Vector3.Lerp(from, position, (i + 1f) / count); // All along the way: no gaps at speed.
            Add(exhaust, tip, outwards);
            if (exhaust.Mirrored)
            {
                var mirror = new Vector3(-1f, 1f, 1f);
                Add(exhaust, tip * mirror, outwards * mirror);
            }

            void Add(ExhaustDefinition e, Vector3 local, Vector3 way)
            {
                var size = MathF.Max(e.Radius, SmallestPipe);
                ref var puff = ref _puffs[_next];
                _next = (_next + 1) % Capacity;
                puff.Position = at + Vector3.Transform(local, rotation);
                puff.Velocity = (Carried * vehicle.Body.LinearVelocity) + (Vector3.Transform(way, rotation) * (0.8f + (3f * revs)))
                    + (new Vector3(Random() - 0.5f, Random() - 0.5f, Random() - 0.5f) * 0.5f);
                puff.Age = 0f;
                puff.Life = 0.9f + (0.9f * Random());
                puff.Radius = 1.8f * size;
                puff.Growth = (7f + (5f * Random())) * size;
                puff.Shade = float.Lerp(0.95f, 0.14f, MathF.Min(dark, 1f));
                puff.Opacity = MathF.Min(opacity, MaxOpacity);
                _longest = MathF.Max(_longest, puff.Life);
            }
        }
    }

    /// <summary>0..1, xorshift32.</summary>
    private float Random()
    {
        _random ^= _random << 13;
        _random ^= _random >> 17;
        _random ^= _random << 5;
        return _random / (float)uint.MaxValue;
    }

    /// <summary>What one vehicle's exhaust remembers of the last frame.</summary>
    private struct Pipe
    {
        public Vector3 LastPosition;
        public bool Placed;
        public bool Cranked;
        public float Burst; // 1 as the engine catches, down to 0.
        public float Due; // Puffs, the fraction not let out yet.
    }
}
