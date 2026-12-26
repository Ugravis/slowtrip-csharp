using System.Numerics;
using Slowtrip.Input;
using Slowtrip.Render;
using Slowtrip.Render.Props;
using Xunit;

namespace Slowtrip.Input.Tests;

public class FootMotionTests
{
    private const float Dt = 1f / 60f;
    private static readonly Vector3 Walk = new(0f, 0f, -3.4f);
    private static readonly Vector3 Run = new(0f, 0f, -8f);
    private static readonly Camera Steady = Camera.Create(new Vector3(1f, 2f, 3f), 0.4f, 0.1f);

    private static float Farthest(Vector3 velocity, float strength = 1f)
    {
        var motion = default(FootCameraMotion);
        var farthest = 0f;
        for (var i = 0; i < 180; i++)
        {
            motion.Update(velocity, true, Dt);
            farthest = MathF.Max(farthest, Vector3.Distance(motion.Apply(Steady, strength).Position, Steady.Position));
        }

        return farthest;
    }

    private static FootCameraMotion Landed(float fallSpeed, float dt, float after)
    {
        var motion = default(FootCameraMotion);
        motion.Update(new Vector3(0f, -fallSpeed, 0f), false, dt);
        for (var i = 0; i < (int)MathF.Round(after / dt); i++)
        {
            motion.Update(Vector3.Zero, true, dt);
        }

        return motion;
    }

    [Fact]
    public void Sway_is_slight_and_grows_with_the_pace()
    {
        Assert.InRange(Farthest(Walk), 0.005f, 0.015f);
        Assert.InRange(Farthest(Run), Farthest(Walk), 0.03f);
    }

    [Fact]
    public void Nothing_moves_at_rest_or_without_strength()
    {
        Assert.Equal(0f, Farthest(Vector3.Zero));
        Assert.Equal(0f, Farthest(Run, strength: 0f));
    }

    [Fact]
    public void Sway_fades_in_the_air_and_after_stopping()
    {
        foreach (var grounded in new[] { false, true })
        {
            var motion = default(FootCameraMotion);
            for (var i = 0; i < 60; i++)
            {
                motion.Update(Run, true, Dt);
            }

            for (var i = 0; i < 120; i++)
            {
                motion.Update(grounded ? Vector3.Zero : Run, grounded, Dt);
            }

            Assert.Equal(Steady.Position, motion.Apply(Steady, 1f).Position);
        }
    }

    [Fact]
    public void View_widens_running_only_and_stays_so_in_a_jump()
    {
        Assert.Equal(0f, Widened(Walk, 1f), 5);
        Assert.Equal(0f, Widened(Run, 0f), 5);
        Assert.InRange(Widened(Run, 1f), 3.9f, 4.01f);
        Assert.Equal(Widened(Run, 1f), Widened(Run, 1f, grounded: false), 3);
    }

    /// <summary>Degrees.</summary>
    private static float Widened(Vector3 velocity, float strength, bool grounded = true)
    {
        var motion = default(FootCameraMotion);
        for (var i = 0; i < 120; i++)
        {
            motion.Update(velocity, grounded, Dt);
        }

        return (motion.Apply(Steady, strength).FovY - Steady.FovY) * (180f / MathF.PI);
    }

    [Fact]
    public void Landing_dips_with_the_fall_then_recovers()
    {
        Assert.Equal(0f, Landed(1f, Dt, 0.07f).Dip);
        var jump = Landed(4f, Dt, 0.07f).Dip;
        Assert.InRange(jump, 0.015f, 0.03f);
        Assert.InRange(Landed(50f, Dt, 0.07f).Dip, jump, 0.0601f);
        Assert.InRange(Landed(50f, Dt, 1.5f).Dip, -1e-4f, 1e-4f);
    }

    [Fact]
    public void Dip_does_not_depend_on_the_frame_rate() =>
        Assert.Equal(Landed(8f, 0.01f, 0.1f).Dip, Landed(8f, 0.05f, 0.1f).Dip, 4);

    [Fact]
    public void Item_comes_up_and_is_ready_only_in_hand()
    {
        var motion = default(HeldItemMotion);
        motion.Update(HeldItem.Flashlight, default, 0f, Dt);
        Assert.Equal(HeldItem.Flashlight, motion.Item);
        Assert.False(motion.Ready);
        Assert.True(motion.Offset.Y < -0.3f);
        Advance(ref motion, HeldItem.Flashlight, 0.3f);
        Assert.True(motion.Ready);
        Assert.Equal(Vector3.Zero, motion.Offset);
        Assert.Equal(0f, motion.Pitch);
    }

    [Fact]
    public void Changing_items_puts_the_old_one_away_first()
    {
        var motion = default(HeldItemMotion);
        motion.Snap(HeldItem.Flashlight);
        Assert.True(motion.Ready);
        Advance(ref motion, HeldItem.TowBar, 0.1f);
        Assert.Equal(HeldItem.Flashlight, motion.Item);
        Assert.False(motion.Ready);
        Advance(ref motion, HeldItem.TowBar, 0.4f);
        Assert.Equal(HeldItem.TowBar, motion.Item);
        Assert.True(motion.Ready);
        Advance(ref motion, HeldItem.None, 0.3f);
        Assert.Equal(HeldItem.None, motion.Item);
    }

    private static void Advance(ref HeldItemMotion motion, HeldItem wanted, float seconds)
    {
        for (var t = 0f; t < seconds; t += Dt)
        {
            motion.Update(wanted, default, 0f, Dt);
        }
    }
}
