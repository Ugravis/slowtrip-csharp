using System.Numerics;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Parking;
using Slowtrip.Vehicles.Simulation;
using Slowtrip.Vehicles.Towing;
using Xunit;

namespace Slowtrip.Vehicles.Tests;

public class TowBarTests
{
    private const float Gap = 1.3f; // m between the two bodies.

    public static readonly string[] All =
    [
        "military_10x10", "pickup_hd_coil_leaf", "pickup_hd_ifs_leaf", "pickup_ifs", "race_gt3", "rigid_6x4", "suv_compact",
        "tractor_4x2", "tractor_6x4", "tractor_low", "truck_6x6", "van_camper_4x4", "van_cargo",
    ];

    public static TheoryData<string> Ids => [.. All];

    /// <summary>The first vehicle, driven and facing +Z, with the second one in line at <paramref name="side"/> of it, showing it <paramref name="end"/>.</summary>
    private static VehicleFleet CreateFleet(TestWorld world, string tow, string towed, VehicleSide side, VehicleSide end, float gap = Gap)
    {
        string[] ids = [tow, towed];
        var definitions = Array.ConvertAll(ids, TestWorld.Load);
        var parking = ParkingLayout.Create(Array.ConvertAll(definitions, d => new Vector2(d.Chassis.Width, d.Chassis.Length)), Vector2.Zero, 0.5f);
        var fleet = new VehicleFleet(world.World, definitions, parking, (_, z) => world.GroundHeight(z));
        var way = side == VehicleSide.Front ? 1f : -1f;
        var heading = side == end ? -1f : 1f; // Nose to nose, or tail to tail.
        var towEdge = way * ((definitions[0].Chassis.Length * 0.5f) + (way * definitions[0].Chassis.BodyForward));
        var outwards = end == VehicleSide.Front ? 1f : -1f;
        var towedEdge = (definitions[1].Chassis.Length * 0.5f) + (outwards * definitions[1].Chassis.BodyForward);
        fleet.Place(fleet.Vehicles[0], Vector2.Zero, Vector2.UnitY);
        fleet.Place(fleet.Vehicles[1], new Vector2(0f, towEdge + (way * (gap + towedEdge))), new Vector2(0f, heading));
        fleet.Enter();
        Run(fleet, 1f);
        return fleet;
    }

    private static TowBar Attach(VehicleFleet fleet)
    {
        var selector = new TowBarSelector();
        selector.Update(fleet.Active, fleet.Vehicles);
        Assert.Equal(1, selector.Fits.Length);
        Assert.True(fleet.AttachTowBar(selector.Fits[0]));
        return fleet.TowBars[0];
    }

    private static void Drive(VehicleFleet fleet, TowBar bar)
    {
        bar.Tow.HandbrakeEngaged = false;
        bar.Towed.HandbrakeEngaged = false;
        bar.Tow.ToggleIgnition();
    }

    private static void Run(VehicleFleet fleet, float seconds, Action? each = null)
    {
        var steps = (int)MathF.Round(seconds / TestWorld.Step);
        for (var i = 0; i < steps; i++)
        {
            fleet.Tick(TestWorld.Step);
            each?.Invoke();
        }
    }

    private static float Strain(TowBar bar) => MathF.Max(
        MathF.Abs(Vector3.Distance(bar.Fit.Tip(), bar.Fit.Foot(-1)) - bar.LeftArm),
        MathF.Abs(Vector3.Distance(bar.Fit.Tip(), bar.Fit.Foot(1)) - bar.RightArm));

    private static Vector3 Forward(Vehicle vehicle) => Vector3.Transform(-Vector3.UnitZ, vehicle.Body.Rotation);

    [Theory]
    [MemberData(nameof(Ids))]
    public void EveryVehicle_TowsAndIsTowed_ByBothEnds(string id)
    {
        foreach (var side in (VehicleSide[])[VehicleSide.Front, VehicleSide.Rear])
        {
            foreach (var end in (VehicleSide[])[VehicleSide.Front, VehicleSide.Rear])
            {
                using var world = new TestWorld();
                var bar = Attach(CreateFleet(world, id, id, side, end));
                Assert.Equal(side, bar.Tow.Definition.TowPoints[bar.Fit.TowPoint].Side);
                Assert.Equal(end, bar.End);
            }
        }
    }

    [Theory]
    [InlineData(0.3f)]
    [InlineData(4f)]
    public void TooCloseOrTooFar_NothingIsOffered(float gap)
    {
        using var world = new TestWorld();
        var fleet = CreateFleet(world, "pickup_ifs", "suv_compact", VehicleSide.Rear, VehicleSide.Front, gap);
        var selector = new TowBarSelector();
        selector.Update(fleet.Active, fleet.Vehicles);
        Assert.Equal(0, selector.Fits.Length);
    }

    [Fact]
    public void OnFoot_OnlyPointsNearby_OfEitherVehicle()
    {
        using var world = new TestWorld();
        var fleet = CreateFleet(world, "pickup_ifs", "suv_compact", VehicleSide.Rear, VehicleSide.Front);
        var selector = new TowBarSelector();
        selector.Update(new Vector3(2f, 1.7f, -3.5f), 8f, fleet.Vehicles);
        Assert.Equal(2, selector.Fits.Length); // Either may pull the other.
        selector.Update(new Vector3(40f, 1.7f, 0f), 8f, fleet.Vehicles);
        Assert.Equal(0, selector.Fits.Length);
    }

    [Theory]
    [InlineData("pickup_ifs", "suv_compact", VehicleSide.Rear, VehicleSide.Front)]
    [InlineData("pickup_ifs", "suv_compact", VehicleSide.Rear, VehicleSide.Rear)]
    [InlineData("pickup_ifs", "suv_compact", VehicleSide.Front, VehicleSide.Front)]
    [InlineData("suv_compact", "van_cargo", VehicleSide.Rear, VehicleSide.Front)]
    [InlineData("truck_6x6", "race_gt3", VehicleSide.Rear, VehicleSide.Front)]
    [InlineData("military_10x10", "tractor_6x4", VehicleSide.Rear, VehicleSide.Front)]
    [InlineData("military_10x10", "truck_6x6", VehicleSide.Rear, VehicleSide.Rear)]
    [InlineData("pickup_hd_coil_leaf", "tractor_4x2", VehicleSide.Rear, VehicleSide.Front)]
    [InlineData("tracked_transport", "pickup_ifs", VehicleSide.Rear, VehicleSide.Front)]
    [InlineData("truck_6x6", "crawler_carrier_bogie", VehicleSide.Rear, VehicleSide.Front)]
    [InlineData("tracked_transport", "crawler_fast_bogie", VehicleSide.Rear, VehicleSide.Front)]
    public void Pulled_FollowsRoundABend_AndStopsWithTheOther(string tow, string towed, VehicleSide side, VehicleSide end)
    {
        using var world = new TestWorld();
        var fleet = CreateFleet(world, tow, towed, side, end);
        var bar = Attach(fleet);
        Drive(fleet, bar);
        var pull = side == VehicleSide.Rear ? 0.5f : -0.5f;
        var strain = 0f;
        Run(fleet, 2f);
        bar.Tow.Controls = new VehicleControls { Drive = pull };
        Run(fleet, 5f, () => strain = MathF.Max(strain, Strain(bar)));
        Assert.True(MathF.Abs(bar.Tow.ForwardSpeed) > 1f, $"{bar.Tow.ForwardSpeed}");
        Assert.True(bar.Load > 0f);

        bar.Tow.Controls = new VehicleControls { Drive = pull * (bar.Tow.IsTracked ? 0.8f : 0.4f), Steer = 0.4f }; // Belts drag sideways in a bend.
        Run(fleet, 6f, () => strain = MathF.Max(strain, Strain(bar)));
        Assert.True(strain < 0.05f, $"The bar gives {strain} m.");
        var facing = Vector3.Dot(Forward(bar.Tow), Forward(bar.Towed)) * (side == end ? -1f : 1f);
        Assert.True(facing > 0.6f, $"Folded: {facing}.");
        Assert.True(MathF.Abs(Forward(bar.Tow).X) > 0.2f || Forward(bar.Tow).Z < 0f, "It did not turn.");

        bar.Tow.Controls = VehicleControls.None;
        bar.Tow.HandbrakeEngaged = true;
        Run(fleet, 8f);
        Assert.True(bar.Tow.Body.LinearVelocity.Length() < 0.05f);
        Assert.True(bar.Towed.Body.LinearVelocity.Length() < 0.05f);
        Assert.Equal(1f, Vector3.Transform(Vector3.UnitY, bar.Towed.Body.Rotation).Y, 0.02f);
        Assert.Equal(0f, bar.Tow.TotalDamageTaken);
        Assert.Equal(0f, bar.Towed.TotalDamageTaken);
    }

    [Fact]
    public void PushedBackwards_StaysOnItsBar()
    {
        using var world = new TestWorld();
        var fleet = CreateFleet(world, "pickup_ifs", "suv_compact", VehicleSide.Rear, VehicleSide.Front);
        var bar = Attach(fleet);
        Drive(fleet, bar);
        Run(fleet, 2f);
        var from = bar.Towed.Body.Position;
        bar.Tow.Controls = new VehicleControls { Drive = -0.4f };
        Run(fleet, 4f);
        Assert.True(from.Z - bar.Towed.Body.Position.Z > 2f);
        Assert.True(Strain(bar) < 0.05f);
    }

    [Fact]
    public void Offered_OnTheOtherVehicle_BaseInItsRing()
    {
        using var world = new TestWorld();
        var fleet = CreateFleet(world, "pickup_ifs", "suv_compact", VehicleSide.Rear, VehicleSide.Front);
        var selector = new TowBarSelector();
        selector.Update(fleet.Active, fleet.Vehicles);
        var towed = fleet.Vehicles[1];
        var ring = Array.Find(towed.Definition.TowPoints, p => p.Side == VehicleSide.Front)!.Hook;
        var expected = towed.Body.Position + Vector3.Transform(ring, towed.Body.Rotation);
        Assert.Equal(1, selector.Points.Length);
        Assert.True(Vector3.Distance(expected, selector.Points[0].Position) < 1e-3f);
        Assert.True(Vector3.Distance(expected, (selector.Fits[0].Foot(-1) + selector.Fits[0].Foot(1)) * 0.5f) < 1e-3f);
    }

    [Fact]
    public void WithoutTowPoint_TheBaseGoesUnderTheBody()
    {
        var d = TestWorld.Load("pickup_ifs");
        d.TowPoints = [];
        var c = d.Chassis;
        var at = TowBarFit.Base(d, VehicleSide.Rear);
        Assert.Equal(c.CollisionBottom, at.Y);
        Assert.InRange(at.Z, 0f, (c.Length * 0.5f) - c.BodyForward);
    }

    [Theory]
    [InlineData(0.6f, VehicleSide.Front)]
    [InlineData(-0.6f, VehicleSide.Front)]
    [InlineData(0.6f, VehicleSide.Rear)]
    public void FittedAskew_EvensOutWhileRolling_ThenLocks(float aside, VehicleSide end)
    {
        using var world = new TestWorld();
        var fleet = CreateFleet(world, "pickup_ifs", "suv_compact", VehicleSide.Rear, end);
        var place = fleet.Vehicles[1].Body.Position;
        var ahead = Forward(fleet.Vehicles[1]);
        fleet.Place(fleet.Vehicles[1], new Vector2(aside, place.Z), new Vector2(0f, MathF.Sign(ahead.Z)));
        Run(fleet, 1f);
        var bar = Attach(fleet);
        Assert.InRange(MathF.Abs(bar.LeftArm - bar.RightArm), 0.2f, 1f);
        Drive(fleet, bar);
        Run(fleet, 2f);
        Assert.False(bar.Locked); // Standing, nothing slides.
        bar.Tow.Controls = new VehicleControls { Drive = 0.4f };
        var strain = 0f;
        Run(fleet, 6f, () => strain = MathF.Max(strain, Strain(bar)));
        Assert.True(bar.Locked);
        Assert.Equal(bar.LeftArm, bar.RightArm, 1e-4f);
        Assert.True(strain < 0.05f, $"The bar gives {strain} m.");
        Assert.True(MathF.Abs(bar.Tow.Body.Position.X - bar.Towed.Body.Position.X) < 0.15f, "Not back in line.");
        Assert.Equal(0f, bar.Towed.TotalDamageTaken);
    }

    [Fact]
    public void FittedOnTheMove_PullsWithoutHarm()
    {
        using var world = new TestWorld();
        var fleet = CreateFleet(world, "pickup_ifs", "suv_compact", VehicleSide.Rear, VehicleSide.Front, 0.95f);
        var (tow, towed) = (fleet.Vehicles[0], fleet.Vehicles[1]);
        tow.HandbrakeEngaged = towed.HandbrakeEngaged = false;
        tow.ToggleIgnition();
        Run(fleet, 2f);
        tow.Controls = new VehicleControls { Drive = 1f };
        for (var i = 0; i < 600 && tow.ForwardSpeed < 1.5f; i++)
        {
            fleet.Tick(TestWorld.Step);
        }

        var bar = Attach(fleet);
        Run(fleet, 3f);
        Assert.True(Strain(bar) < 0.05f);
        Assert.True(towed.Body.LinearVelocity.Length() > 1.5f);
        Assert.Equal(0f, tow.TotalDamageTaken);
        Assert.Equal(0f, towed.TotalDamageTaken);
    }

    /// <summary>Backing up at full lock folds the two: the arms stop against the vehicle that pulls, wheels included.</summary>
    [Theory]
    [InlineData("pickup_ifs", "suv_compact", 1f)]
    [InlineData("pickup_ifs", "pickup_hd_coil_leaf", -1f)]
    [InlineData("truck_6x6", "van_cargo", 1f)]
    public void Folded_ArmsDoNotGoThroughTheOther(string tow, string towed, float steer)
    {
        using var world = new TestWorld();
        var fleet = CreateFleet(world, tow, towed, VehicleSide.Rear, VehicleSide.Front);
        var bar = Attach(fleet);
        Drive(fleet, bar);
        Run(fleet, 2f);
        bar.Tow.Controls = new VehicleControls { Drive = -0.5f, Steer = steer };
        var c = bar.Tow.Definition.Chassis;
        var rear = (c.Length * 0.5f) - c.BodyForward;
        var (deepest, straightest) = (0f, 1f);
        Run(fleet, 12f, () =>
        {
            straightest = MathF.Min(straightest, Vector3.Dot(Forward(bar.Tow), Forward(bar.Towed)));
            foreach (var side in (ReadOnlySpan<int>)[-1, 1])
            {
                for (var share = 0.3f; share <= 1f; share += 0.1f)
                {
                    var at = bar.Tow.ToLocal(Vector3.Lerp(bar.Tip(1f), bar.Foot(side, 1f), share));
                    if (MathF.Abs(at.X) < c.Width * 0.5f)
                    {
                        deepest = MathF.Max(deepest, MathF.Min(rear - at.Z, (c.Width * 0.5f) - MathF.Abs(at.X)));
                    }
                }
            }
        });
        Assert.True(straightest < 0.6f, $"Not folded: {straightest}.");
        Assert.True(deepest < 0.05f, $"{deepest} m into the other.");
        Assert.True(Strain(bar) < 0.05f);
        Assert.Equal(0f, bar.Towed.TotalDamageTaken);
    }

    [Fact]
    public void ParkedPair_FallsAsleep()
    {
        using var world = new TestWorld();
        var fleet = CreateFleet(world, "pickup_ifs", "suv_compact", VehicleSide.Rear, VehicleSide.Front);
        var bar = Attach(fleet);
        bar.Towed.ToggleHandbrake();
        fleet.Leave();
        Run(fleet, 10f);
        Assert.False(bar.Tow.Body.IsActive);
        Assert.False(bar.Towed.Body.IsActive);
    }

    [Fact]
    public void Detached_StaysBraked_AndTheOtherLeavesAlone()
    {
        using var world = new TestWorld();
        var fleet = CreateFleet(world, "pickup_ifs", "suv_compact", VehicleSide.Rear, VehicleSide.Front);
        var bar = Attach(fleet);
        Drive(fleet, bar);
        Run(fleet, 1f);
        Assert.True(fleet.DetachTowBar(bar.Towed));
        Assert.Equal(0, fleet.TowBars.Length);
        Assert.Null(bar.Tow.TowBar);
        Assert.True(bar.Towed.HandbrakeEngaged);
        var from = bar.Towed.Body.Position;
        bar.Tow.Controls = new VehicleControls { Drive = 0.5f };
        Run(fleet, 3f);
        Assert.False(bar.Towed.Assist.Active);
        Assert.True(Vector3.Distance(from, bar.Towed.Body.Position) < 0.1f);
        Assert.True(Vector3.Distance(bar.Tow.Body.Position, bar.Towed.Body.Position) > 8f);
    }

    [Fact]
    public void MovedByHand_LosesItsBar()
    {
        using var world = new TestWorld();
        var fleet = CreateFleet(world, "pickup_ifs", "suv_compact", VehicleSide.Rear, VehicleSide.Front);
        Attach(fleet);
        fleet.Recover(fleet.Active);
        Assert.Equal(0, fleet.TowBars.Length);
    }

    [Fact]
    public void ABar_IsNotOfferedASecondOne()
    {
        using var world = new TestWorld();
        var fleet = CreateFleet(world, "pickup_ifs", "suv_compact", VehicleSide.Rear, VehicleSide.Front);
        var bar = Attach(fleet);
        Assert.False(fleet.AttachTowBar(bar.Fit));
        Assert.Same(bar, fleet.FindTowBar(bar.Fit.Tip() + Vector3.UnitX, 5f));
        Assert.Null(fleet.FindTowBar(bar.Fit.Tip() + (Vector3.UnitX * 9f), 5f));
    }

    [Fact]
    public void ChoosingAndTowing_AllocateNothing()
    {
        using var world = new TestWorld();
        var fleet = CreateFleet(world, "pickup_ifs", "suv_compact", VehicleSide.Rear, VehicleSide.Front);
        var selector = new TowBarSelector();
        Allocations.AssertNone(() => selector.Update(fleet.Active, fleet.Vehicles));
        var bar = Attach(fleet);
        Drive(fleet, bar);
        bar.Tow.Controls = new VehicleControls { Drive = 0.4f, Steer = 0.2f };
        Run(fleet, 2f);
        Allocations.AssertNone(() => Run(fleet, 0.5f));
    }
}
