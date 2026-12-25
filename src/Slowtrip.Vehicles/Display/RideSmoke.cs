using System.Numerics;
using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.Vehicles.Display;

/// <summary>One puff of <see cref="RideSmoke"/> as it is now, round the vehicle.</summary>
/// <param name="Opacity">0 to 1.</param>
public readonly record struct RidePuff(Vector3 Center, float Radius, float Opacity);

/// <summary>
/// Smoke out of the exhausts of a <see cref="BlueprintRide"/>. What leaves the pipes is noted once, with the ride; where a
/// puff is follows from its age alone. So it costs a handful of puffs a frame, and any moment can be gone to at once.
/// Allocates only when created. The same looks as <see cref="ExhaustSmoke"/>, in game.
/// </summary>
public sealed class RideSmoke
{
    /// <summary>In the air at once, at most.</summary>
    public const int MaxPuffs = 2 * PerPipe;

    private const int PerPipe = (int)(Rate * Life) + 1;
    private const float Rate = 22f; // Per pipe and second.
    private const float Life = 1.6f; // s
    private const float Drag = 2.5f; // 1/s, towards still air.
    private const float Rise = 0.7f; // m/s²: hot.
    private const float Carried = 0.65f; // Share of the vehicle's speed a puff leaves with: more than in game, to stay in the picture.
    private const float FadeIn = 0.03f; // Share of its life: short, or it would show only far behind the pipe.
    private const float StandingShare = 0.18f; // Standing still, the puffs pile up in one place: thinner.
    private const float SmallestPipe = 0.035f; // m
    private const float BurstTime = 0.7f; // s, as the engine catches.

    private readonly List<Emission> _emissions = []; // One per pipe every 1 / Rate s, pipe after pipe.
    private readonly Vector3 _tip;
    private readonly Vector3 _outwards;
    private readonly float _pipeRadius;
    private readonly float _soot;
    private readonly int _pipes;
    private float _burst = -1f; // Below 0: the engine has not caught yet.

    /// <summary>What left a pipe, where the vehicle was then: Z from the start of the ride, not from the vehicle.</summary>
    private readonly record struct Emission(Vector3 Position, Vector3 Velocity, float Strength);

    public RideSmoke(ExhaustDefinition exhaust)
    {
        _tip = exhaust.Path[^1].Position;
        _outwards = Vector3.Normalize(_tip - exhaust.Path[^2].Position);
        _pipeRadius = MathF.Max(exhaust.Radius, SmallestPipe);
        _soot = exhaust.Soot;
        _pipes = exhaust.Mirrored ? 2 : 1;
    }

    /// <summary>Notes what leaves the pipes up to a moment of the ride; moments must follow each other.</summary>
    /// <param name="clock">s of the ride, slowed with it.</param>
    /// <param name="body">Rest to now.</param>
    /// <param name="distance">Driven, m.</param>
    /// <param name="speed">m/s.</param>
    /// <param name="load">Of the engine, 0 to 1.</param>
    internal void Record(float clock, in Matrix4x4 body, float distance, float speed, bool running, float load)
    {
        while (_emissions.Count / _pipes < clock * Rate)
        {
            _burst = !running ? -1f : _burst < 0f ? 1f : MathF.Max(_burst - (1f / (Rate * BurstTime)), 0f);
            var strength = running ? 0.3f + (0.15f * _soot) + ((0.2f + (0.25f * _soot)) * load) + (0.35f * _burst) : 0f;
            strength *= float.Lerp(StandingShare, 1f, MathF.Min(MathF.Abs(speed), 1f));
            for (var pipe = 0; pipe < _pipes; pipe++)
            {
                var side = new Vector3(pipe == 0 ? 1f : -1f, 1f, 1f);
                var index = _emissions.Count;
                var jitter = new Vector3(Noise(index, 0) - 0.5f, Noise(index, 1) - 0.5f, Noise(index, 2) - 0.5f) * 0.5f;
                var velocity = (Vector3.TransformNormal(_outwards * side, body) * (1.2f + (2f * load))) + jitter - new Vector3(0f, 0f, Carried * speed);
                _emissions.Add(new Emission(Vector3.Transform(_tip * side, body) - new Vector3(0f, 0f, distance), velocity, MathF.Min(strength, 1f)));
            }
        }
    }

    /// <summary>The puffs in the air at a moment of the ride. Returns how many.</summary>
    /// <param name="offset">How far the pipes are from their place now, in an exploded view: the smoke still leaves from them.</param>
    /// <param name="puffs">Room for <see cref="MaxPuffs"/>.</param>
    internal int Place(float clock, float distance, Vector3 offset, Span<RidePuff> puffs)
    {
        var count = 0;
        var last = Math.Min((int)(clock * Rate), (_emissions.Count / _pipes) - 1);
        for (var i = last; i >= 0; i--)
        {
            var age = clock - (i / Rate);
            if (age >= Life)
            {
                break;
            }

            var share = age / Life;
            var slowed = (1f - MathF.Exp(-Drag * age)) / Drag;
            var up = Rise / Drag * (age - slowed);
            for (var pipe = 0; pipe < _pipes; pipe++)
            {
                var index = (i * _pipes) + pipe;
                var emission = _emissions[index];
                if (emission.Strength <= 0f)
                {
                    continue;
                }

                var center = emission.Position + (emission.Velocity * slowed) + (offset * (1f - share)) + new Vector3(0f, up, distance);
                var radius = _pipeRadius * (1.8f + ((7f + (5f * Noise(index, 3))) * MathF.Sqrt(share)));
                puffs[count++] = new RidePuff(center, radius, emission.Strength * MathF.Min(share / FadeIn, 1f) * (1f - share));
            }
        }

        return count;
    }

    /// <summary>0..1, always the same for a puff.</summary>
    private static float Noise(int index, int salt)
    {
        var x = ((uint)index * 0x9E3779B1u) ^ ((uint)(salt + 1) * 0x85EBCA6Bu);
        x = (x ^ (x >> 15)) * 0x2C1B3C6Du;
        x ^= x >> 13;
        return (x & 0xFFFFFFu) / (float)0x1000000;
    }
}
