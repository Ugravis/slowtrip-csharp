using System.Numerics;
using Slowtrip.Vehicles.Display;

namespace Slowtrip.Render.Holograms;

/// <summary>
/// The track of a <see cref="CycleRide"/> as a ribbon of light, in slices of one hologram part each. They turn over into place ahead of the wheels and
/// drop behind them. Only the parts move: the geometry stays on the GPU.
/// </summary>
public static class RibbonHologram
{
    private const int Slices = 90; // One part each.
    private const int Steps = 6; // Of a slice, along.
    private const float HalfWidth = 0.5f; // m
    private const float Shoulder = 0.42f; // Of a second line inside each edge.
    private const float Tick = 0.07f; // Half of one on the way through the air.
    private const float Placing = 6f; // m along which a slice comes into place...
    private const float Falling = 7f; // ...and drops.
    private const float SliceLength = (CycleTrack.Length + (2f * CycleTrack.Margin)) / Slices;

    public static void Build(CycleTrack track, HologramMesh mesh)
    {
        mesh.Clear();
        for (var slice = 0; slice < Slices; slice++)
        {
            var origin = track.At(Middle(slice)).Position;
            for (var i = 0; i < Steps; i++)
            {
                var from = Middle(slice) + (SliceLength * (((float)i / Steps) - 0.5f));
                var to = from + (SliceLength / Steps);
                var (a, b) = (track.At(from), track.At(to));
                if (CycleTrack.IsGap((from + to) * 0.5f)) // Nothing to ride on: only the way it flies, as on a plan.
                {
                    if (i % 2 == 0)
                    {
                        Along(0f, 0.9f);
                        mesh.AddLine(slice, Point(a, -Tick), Point(a, Tick), 0.6f);
                    }

                    continue;
                }

                Along(-HalfWidth, 1f);
                Along(HalfWidth, 1f);
                Along(-Shoulder, 0.35f);
                Along(Shoulder, 0.35f);
                Along(0f, 0.25f);
                if (i % 2 == 0)
                {
                    mesh.AddLine(slice, Point(a, -HalfWidth), Point(a, HalfWidth), i == 0 ? 0.7f : 0.3f);
                }

                void Along(float x, float brightness) => mesh.AddLine(slice, Point(a, x), Point(b, x), brightness);
            }

            Vector3 Point(in TrackFrame at, float x) => at.Position + (at.Right * x) - origin;
        }
    }

    /// <param name="ahead">How far ahead of the bicycle it is in place, m...</param>
    /// <param name="behind">...and behind.</param>
    /// <param name="wave">How far the shock of the landing has got, m; negative for none.</param>
    /// <param name="waveStrength">0 to 1.</param>
    public static void Place(CycleRide ride, float ahead, float behind, Span<HologramPart> parts, Vector3 color, float wave, float waveStrength)
    {
        for (var i = 0; i < Slices; i++)
        {
            var at = Middle(i);
            var away = at - ride.Place;
            var coming = Math.Clamp((away - ahead) / Placing, 0f, 1f);
            var falling = Math.Clamp((-away - behind) / Falling, 0f, 1f);
            var frame = ride.Track.At(at);
            var side = i % 2 == 0 ? 1f : -1f;
            var turned = side * ((coming * coming * 2.6f) - (falling * falling * 1.4f));
            var moved = (frame.Up * (coming * coming * -1.4f)) - (Vector3.UnitY * (falling * falling * 2.5f));
            var strength = wave >= 0f ? waveStrength * MathF.Exp(-(MathF.Abs(at - CycleTrack.Landing) - wave) * (MathF.Abs(at - CycleTrack.Landing) - wave) / 4f) : 0f;
            var near = MathF.Exp(-away * away / 5f); // It lights up under the wheels.
            ref var part = ref parts[i];
            part.World = Matrix4x4.CreateFromAxisAngle(frame.Forward, turned) * Matrix4x4.CreateTranslation(frame.Position + moved);
            part.Color = new Vector4(Vector3.Lerp(color, Vector3.One, MathF.Max(strength * 0.7f, near * 0.35f)), (1f - coming) * (1f - falling) * (1f + (2f * strength) + (0.8f * near)));
            part.State = new Vector4(0f, 0f, 0f, 1f);
        }
    }

    private static float Middle(int slice) => ((slice + 0.5f) * SliceLength) - CycleTrack.Margin;
}
