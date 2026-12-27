using System.Numerics;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Parking;
using Slowtrip.Vehicles.Simulation;
using Slowtrip.Vehicles.Towing;
using Slowtrip.Vehicles.Winching;
using Xunit;

namespace Slowtrip.Vehicles.Tests;

/// <summary>Trailers that carry vehicles: ramps, driving up, strapping, towing the load, their winch.</summary>
public class DeckTests
{
    /// <summary>Every vehicle on the trailers made for it.</summary>
    public static TheoryData<string, string, string> Loadings => new()
    {
        { "suv_compact", "trailer_car", "suv_compact" },
        { "pickup_ifs", "trailer_car", "suv_compact" },
        { "pickup_hd_coil_leaf", "trailer_car", "race_gt3" },
        { "tractor_6x4", "semi_flatbed", "suv_compact" },
        { "tractor_6x4", "semi_flatbed", "pickup_hd_ifs_leaf" },
        { "tractor_6x4", "semi_flatbed", "truck_6x6" },
        { "tractor_6x4", "semi_flatbed", "military_10x10" },
        { "tractor_4x2", "semi_lowbed", "suv_compact" },
        { "tractor_4x2", "semi_lowbed", "pickup_ifs" },
        { "tractor_6x4", "semi_lowbed", "truck_6x6" },
        { "tractor_6x4", "semi_lowbed", "tractor_4x2" },
        { "tractor_6x4", "semi_lowbed", "military_10x10" },
        { "tractor_6x4", "semi_lowbed", "tracked_transport" },
        { "tractor_6x4", "semi_lowbed", "excavator_medium" },
        { "tractor_6x4", "semi_lowbed", "crawler_carrier" },
        { "tractor_6x4", "semi_lowbed", "crawler_carrier_bogie" },
        { "tractor_6x4", "semi_lowbed", "bulldozer" },
        { "tractor_6x4", "semi_lowbed", "crawler_fast_bogie" },
    };

    public static TheoryData<string, string> Pairs => new()
    {
        { "suv_compact", "trailer_car" },
        { "tractor_6x4", "semi_flatbed" },
        { "tractor_4x2", "semi_lowbed" },
    };

    [Theory]
    [MemberData(nameof(Pairs))]
    public void Alone_StandsLevel_ThenSleeps(string tow, string trailer)
    {
        _ = tow;
        using var world = new TestWorld();
        var alone = world.Spawn(TestWorld.LoadTrailer(trailer));
        world.Run(alone, 6f);
        Assert.True(alone.AtRest);
        Assert.InRange(Lean(alone), 0f, 1.5f);
        Assert.InRange(alone.Body.Position.Y, -0.06f, 0.06f);
    }

    [Theory]
    [MemberData(nameof(Pairs))]
    public void Towing_Empty_DrivesTurnsAndStops(string tow, string trailer)
    {
        using var yard = new Yard(tow, trailer);
        yard.DriveAround();
    }

    [Theory]
    [InlineData("suv_compact", "trailer_car", 0f)]
    [InlineData("tractor_6x4", "semi_flatbed", 0f)]
    [InlineData("tractor_6x4", "semi_lowbed", 0f)]
    [InlineData("suv_compact", "trailer_car", 6f)]
    [InlineData("tractor_6x4", "semi_flatbed", 6f)]
    [InlineData("tractor_6x4", "semi_lowbed", 6f)]
    [InlineData("tractor_6x4", "semi_flatbed", -6f)]
    public void Ramps_ComeDownOnTheGround_AndGoBack(string tow, string trailer, float slope)
    {
        using var yard = new Yard(tow, trailer, slope);
        var deck = yard.Deck;
        var before = deck.Body.Position.Y;
        yard.LowerRamps();
        yard.Run(1f);
        for (var side = 0; side < 2; side++)
        {
            Assert.InRange(yard.RampTipHeight(side), 0f, 0.015f);
        }

        Assert.InRange(MathF.Abs(deck.Body.Position.Y - before), 0f, 0.03f);
        yard.Run(5f);
        Assert.False(deck.Body.IsActive);

        Assert.True(yard.Fleet.ToggleRamps(deck));
        yard.Run(8f);
        Assert.Equal(RampState.Stowed, deck.Ramps);
        Assert.InRange(MathF.Abs(deck.Body.Position.Y - before), 0f, 0.03f);
    }

    /// <summary>Behind the trailer the ground is higher: each ramp finds it.</summary>
    [Theory]
    [InlineData("semi_flatbed", 0.4f)]
    [InlineData("semi_lowbed", 0.3f)]
    public void Ramps_ReachGroundThatIsNotLevelWithTheTrailer(string trailer, float step)
    {
        using var yard = new Yard("tractor_6x4", trailer, behind: step);
        yard.LowerRamps();
        yard.Run(1f);
        Assert.InRange(yard.RampTipHeight(0) - step, 0f, 0.05f);
        Assert.InRange(Lean(yard.Deck), 0f, 1f);
    }

    [Theory]
    [MemberData(nameof(Loadings))]
    public void DrivingUp_Strapping_TowingAndLettingGo(string tow, string trailer, string load)
    {
        using var yard = new Yard(tow, trailer, loads: [load]);
        var (fleet, deck) = (yard.Fleet, yard.Deck);
        var cargo = fleet.Vehicles[1];
        yard.LowerRamps();
        yard.DriveUp(1);
        Assert.Equal(StrapVerdict.Ready, fleet.CanStrap(deck));
        Assert.Equal(0f, cargo.Damage);

        // Its weight is on the trailer before it is strapped, as after.
        Assert.True(fleet.CanMoveRamps(deck));
        Assert.True(fleet.ToggleRamps(deck));
        yard.Run(8f);
        Assert.Equal(RampState.Stowed, deck.Ramps);
        var bare = deck.Mass;
        var on = yard.Weight();
        Assert.InRange(on, 0.97f * 9.81f * (fleet.Vehicles[0].Mass + bare + cargo.Mass), 1.03f * 9.81f * (fleet.Vehicles[0].Mass + bare + cargo.Mass));

        var place = yard.PlaceOnDeck(cargo);
        Assert.Equal(StrapVerdict.Ready, fleet.ToggleStraps(deck));
        Assert.Same(deck, cargo.StrappedTo);
        Assert.Equal(bare + cargo.Mass, deck.Mass, 1f);
        Assert.Equal(4, deck.Straps.Count);
        if (cargo.Definition.Tracks is { } tracks)
        {
            Assert.All(deck.Straps.Take(2), strap => AssertRoundTheBelt(cargo, tracks, [strap.Floor, .. strap.Over!], deck));
            Assert.All(deck.Straps.Skip(2), strap => AssertRoundTheBelt(cargo, tracks, [strap.Load, strap.Floor], deck));
        }

        Assert.False(cargo.Body.IsActive);
        yard.Run(3f);
        Assert.InRange(yard.Weight(), 0.98f * on, 1.02f * on);

        yard.DriveAround();
        Assert.InRange(Vector3.Distance(place, yard.PlaceOnDeck(cargo)), 0f, 0.001f);
        Assert.False(cargo.Body.IsActive);
        Assert.Equal(0f, cargo.Damage);

        fleet.Leave();
        yard.Run(3f);
        fleet.ToggleStraps(deck);
        Assert.Null(cargo.StrappedTo);
        Assert.Equal(bare, deck.Mass, 1f);
        yard.Run(4f);
        Assert.InRange(Vector3.Distance(place, yard.PlaceOnDeck(cargo)), 0f, 0.08f);

        // And down again, backwards.
        yard.LowerRamps();
        yard.BackDown(1);
        Assert.InRange(cargo.Body.Position.Y, -0.1f, 0.1f);
        Assert.InRange(Lean(cargo), 0f, 2f);
    }

    /// <summary>Clear of the belt all along, and tight: never far from it but between its ends and the floor.</summary>
    private static void AssertRoundTheBelt(Vehicle cargo, TracksDefinition tracks, Vector3[] way, Vehicle deck)
    {
        for (var i = 0; i + 1 < way.Length; i++)
        {
            for (var share = 0f; share <= 1f; share += 0.1f)
            {
                var at = cargo.ToLocal(deck.Body.Position + Vector3.Transform(Vector3.Lerp(way[i], way[i + 1], share), deck.Body.Rotation));
                Assert.Equal(cargo.Definition.Axles[0].Track * 0.5f, MathF.Abs(at.X), 0.35f);
                foreach (var wheel in (TrackWheelDefinition?[])[tracks.Front, tracks.Rear, tracks.Top])
                {
                    var apart = wheel != null ? Vector2.Distance(new Vector2(-at.Z, at.Y), new Vector2(wheel.Forward, wheel.Height)) - wheel.Radius - tracks.BeltThickness : 1f;
                    Assert.True(apart > 0f, $"{at} is {apart} m from the belt.");
                }
            }
        }
    }

    /// <summary>Two-wheelers, side by side anywhere across the floor, either way round: each is held by straps of its own, on what there is of floor.</summary>
    [Theory]
    [InlineData("pickup_hd_coil_leaf", "trailer_car", -0.8f, 0.8f, 0f)]
    [InlineData("pickup_hd_coil_leaf", "trailer_car", -0.7f, 0.9f, 180f)]
    [InlineData("tractor_6x4", "semi_flatbed", -1.1f, 0.2f, 0f)]
    [InlineData("tractor_6x4", "semi_flatbed", 0f, 1.15f, 180f)]
    [InlineData("tractor_6x4", "semi_flatbed", -0.6f, 0.5f, 12f)]
    public void TwoWheelers_AreStrappedWhereTheyStand(string tow, string trailer, float left, float right, float turn)
    {
        using var yard = new Yard(tow, trailer, loads: ["bike_road", "moto_road"]);
        var (fleet, deck) = (yard.Fleet, yard.Deck);
        var c = deck.Definition.Chassis;
        var turned = Quaternion.CreateFromAxisAngle(Vector3.UnitY, turn * MathF.PI / 180f);
        for (var i = 0; i < 2; i++)
        {
            var place = new Vector3(i == 0 ? left : right, c.BeltHeight + 0.03f, -c.BodyForward);
            fleet.Vehicles[i + 1].Teleport(deck.Body.Position + Vector3.Transform(place, deck.Body.Rotation), Quaternion.Normalize(deck.Body.Rotation * turned));
        }

        yard.Run(3f);
        Assert.Equal(StrapVerdict.Ready, fleet.ToggleStraps(deck));
        Assert.Equal(8, deck.Straps.Count);
        var gap = deck.Definition.Trailer!.Deck!.OpenHalfWidth;
        for (var i = 0; i < 8; i++)
        {
            var load = deck.Loads[i / 4];
            var strap = deck.Straps[i];
            var bike = yard.PlaceOnDeck(load);
            var onBike = Vector3.Transform(strap.Load - bike, Quaternion.Conjugate(turned));
            var d = load.Definition;
            Assert.True(Vector3.Distance(d.Cycle!.StrapHook(d.Axles[0], i % 4 > 1, i % 2 == 0 ? -1f : 1f), onBike) < 0.02f, $"{onBike}"); // On its fork and its frame.
            Assert.InRange(Vector3.Dot(Vector3.Transform(Vector3.UnitY, load.Body.Rotation), Vector3.Transform(Vector3.UnitY, deck.Body.Rotation)), 0.9999f, 1.0001f); // Straight up.
            Assert.InRange(Vector3.Distance(strap.Load, strap.Floor), 0.5f, 1.3f);
            Assert.InRange(MathF.Abs(strap.Floor.X), gap, c.Width * 0.5f);
            Assert.True(MathF.Abs(strap.Floor.X - bike.X) < 0.7f);
            Assert.Equal(c.BeltHeight, strap.Floor.Y, 0.01f);
        }

        yard.DriveAround();
        Assert.Same(deck, fleet.Vehicles[1].StrappedTo);

        // Let go, back on their stands.
        fleet.Leave();
        yard.Run(3f);
        fleet.ToggleStraps(deck);
        yard.Run(3f);
        for (var i = 1; i < 3; i++)
        {
            Assert.False(fleet.Vehicles[i].Fallen);
            Assert.InRange(yard.PlaceOnDeck(fleet.Vehicles[i]).Y, c.BeltHeight - 0.05f, c.BeltHeight + 0.05f);
        }
    }

    [Fact]
    public void SeveralVehicles_AndOneWithATrailer_GoTogether()
    {
        using var yard = new Yard("tractor_6x4", "semi_flatbed", loads: ["pickup_ifs"], trailers: ["trailer_compact"]);
        var fleet = yard.Fleet;
        var pickup = fleet.Vehicles[1];
        var small = fleet.Trailers[1];
        yard.LowerRamps();
        yard.HitchBehind(pickup, small);
        yard.DriveUp(1);
        Assert.Equal(StrapVerdict.Ready, fleet.CanStrap(yard.Deck));
        fleet.ToggleStraps(yard.Deck);
        Assert.Same(yard.Deck, pickup.StrappedTo);
        Assert.Same(yard.Deck, small.StrappedTo);
        Assert.Same(small, pickup.Trailer);
        fleet.ToggleRamps(yard.Deck);
        yard.Run(8f);
        yard.DriveAround();

        fleet.Leave();
        yard.Run(2f);
        fleet.ToggleStraps(yard.Deck);
        yard.Run(3f);
        Assert.Null(small.StrappedTo);
        Assert.InRange(Lean(small), 0f, 3f);
        Assert.InRange(small.Body.LinearVelocity.Length(), 0f, 0.05f);
        yard.LowerRamps();
        yard.BackDown(1, straight: false);
    }

    /// <summary>However light the trailer is for what stands on it.</summary>
    [Theory]
    [InlineData("tractor_6x4", "semi_flatbed", "pickup_ifs")]
    [InlineData("tractor_6x4", "semi_lowbed", "military_10x10")]
    [InlineData("suv_compact", "trailer_car", "suv_compact")]
    [InlineData("pickup_hd_coil_leaf", "trailer_car", "pickup_ifs")]
    public void LooseLoad_AndTrailer_BothComeToRest(string tow, string trailer, string load)
    {
        using var yard = new Yard(tow, trailer, loads: [load]);
        yard.LowerRamps();
        yard.DriveUp(1);
        yard.Run(12f);
        Assert.False(yard.Deck.Body.IsActive);
        Assert.False(yard.Fleet.Vehicles[1].Body.IsActive);
    }

    [Fact]
    public void HalfWayUp_IsNotStrapped_AndHoldsTheRamps()
    {
        using var yard = new Yard("tractor_6x4", "semi_flatbed", loads: ["pickup_ifs"]);
        yard.LowerRamps();
        yard.DriveUp(1, short_: 5.5f);
        Assert.Equal(StrapVerdict.NotWhole, yard.Fleet.CanStrap(yard.Deck));
        Assert.False(yard.Fleet.CanMoveRamps(yard.Deck));
        Assert.Equal(StrapVerdict.NotWhole, yard.Fleet.ToggleStraps(yard.Deck));
        Assert.Empty(yard.Deck.Loads);
    }

    /// <summary>More than the trailer is made for: up to the player.</summary>
    [Fact]
    public void Overloaded_IsStrappedAllTheSame()
    {
        using var yard = new Yard("pickup_hd_coil_leaf", "trailer_car", loads: ["pickup_ifs"]);
        yard.LowerRamps();
        yard.DriveUp(1);
        Assert.Equal(StrapVerdict.Ready, yard.Fleet.ToggleStraps(yard.Deck));
        Assert.True(yard.Deck.LoadsMass > yard.Deck.Definition.Trailer!.Deck!.MaxWeight);
    }

    /// <summary>The tail is held up as a car climbs: the wheels of what tows the trailer stay on the ground, loaded.</summary>
    [Theory]
    [InlineData("pickup_ifs", "suv_compact")]
    [InlineData("suv_compact", "suv_compact")]
    [InlineData("suv_compact", "race_gt3")]
    public void Climbing_DoesNotLiftTheTowingVehicle(string tow, string load)
    {
        using var yard = new Yard(tow, "trailer_car", loads: [load]);
        yard.LowerRamps();
        var rear = yard.Fleet.Vehicles[0].Wheels[^1].Load;
        var least = float.MaxValue;
        var lean = 0f;
        yard.DriveUp(1, watch: () =>
        {
            least = MathF.Min(least, yard.Fleet.Vehicles[0].Wheels[^1].Load);
            lean = MathF.Max(lean, Lean(yard.Deck));
        });
        Assert.InRange(least, 0.6f * rear, float.MaxValue);
        Assert.InRange(lean, 0f, 2.5f);
    }

    /// <summary>A tail jolted up, then sunk under a load, is raised again by its stands.</summary>
    [Fact]
    public void Stands_StayDownThroughAJolt()
    {
        using var yard = new Yard("pickup_ifs", "trailer_car");
        yard.LowerRamps();
        yard.Deck.Body.SetVelocity(new Vector3(0.6f, 0.8f, 0f), Vector3.Zero);
        for (var t = 0f; t < 3f; t += TestWorld.Step)
        {
            yard.Fleet.Tick(TestWorld.Step);
            Assert.InRange(yard.Deck.StandFoot(0), -0.2f, 0.05f);
        }
    }

    /// <summary>The springs follow the load as it comes: strapping it moves nothing.</summary>
    [Theory]
    [InlineData("tractor_4x2", "semi_lowbed", "truck_6x6")]
    [InlineData("tractor_6x4", "semi_flatbed", "truck_6x6")]
    public void Strapping_ChangesNothingToTheRide(string tow, string trailer, string load)
    {
        using var yard = new Yard(tow, trailer, loads: [load]);
        yard.LowerRamps();
        yard.DriveUp(1);
        yard.Fleet.ToggleRamps(yard.Deck);
        yard.Run(10f);
        var (deck, tractor) = (yard.Deck.Body.Position.Y, yard.Fleet.Vehicles[0].Body.Position.Y);
        var coupler = yard.Deck.CouplerLoad;
        Assert.Equal(StrapVerdict.Ready, yard.Fleet.ToggleStraps(yard.Deck));
        Assert.InRange(yard.Deck.CouplerLoad, 0.95f * coupler, 1.05f * coupler);
        yard.Run(4f);
        Assert.InRange(MathF.Abs(yard.Deck.Body.Position.Y - deck), 0f, 0.012f);
        Assert.InRange(MathF.Abs(yard.Fleet.Vehicles[0].Body.Position.Y - tractor), 0f, 0.012f);
    }

    /// <summary>Left hanging off the floor or the ramps every which way, a light trailer still comes to rest.</summary>
    [Theory]
    [InlineData("suv_compact", 3)]
    [InlineData("pickup_ifs", 7)]
    [InlineData("pickup_ifs", 15)]
    [InlineData("race_gt3", 1)]
    [InlineData("race_gt3", 8)]
    public void RoughLoading_NeverLeavesTheTrailerShaking(string load, int seed)
    {
        using var yard = new Yard("pickup_hd_coil_leaf", "trailer_car", loads: [load]);
        yard.LowerRamps();
        yard.PutBehind(1, 3f);
        yard.TakeWheel(1);
        var vehicle = yard.Fleet.Active;
        vehicle.ToggleEngine();
        vehicle.HandbrakeEngaged = false;
        var random = new Random(seed);
        var speed = 1.5f + (4f * random.NextSingle());
        for (var leg = 0; leg < 2; leg++)
        {
            var steer = 1.4f * (random.NextSingle() - 0.5f);
            var time = leg == 0 ? 2f + (4f * random.NextSingle()) : 3f * random.NextSingle();
            for (var t = 0f; t < time; t += TestWorld.Step)
            {
                var wanted = leg == 0 ? speed : -speed;
                vehicle.Controls = new VehicleControls { Drive = Math.Clamp(wanted - vehicle.ForwardSpeed, -1f, 1f), Steer = leg == 0 && t < 1.5f ? 0f : steer };
                yard.Fleet.Tick(TestWorld.Step);
            }
        }

        vehicle.Controls = VehicleControls.None;
        yard.Fleet.Leave();
        yard.Run(10f);
        for (var t = 0f; t < 1f; t += TestWorld.Step)
        {
            yard.Fleet.Tick(TestWorld.Step);
            Assert.InRange(MathF.Max(yard.Deck.Body.LinearVelocity.Length(), yard.Deck.Body.AngularVelocity.Length()), 0f, 0.005f);
        }
    }

    /// <summary>Its front axles on the neck, the longest truck comes back down: its tires reach those of the trailer through the floor, and pass.</summary>
    [Fact]
    public void Neck_LetsTheHeaviestTruckBackDown()
    {
        using var yard = new Yard("tractor_6x4", "semi_lowbed", loads: ["military_10x10"]);
        yard.LowerRamps();
        yard.DriveUp(1, ahead: 3.5f);
        Assert.InRange(yard.Fleet.Vehicles[1].Body.Position.Y, 0.95f, 2f);
        yard.BackDown(1);
        Assert.InRange(yard.Fleet.Vehicles[1].Body.Position.Y, -0.1f, 0.1f);
    }

    [Fact]
    public void NeckRamps_FoldOnTheNeck_UnlessSomethingIsInTheWay()
    {
        using var yard = new Yard("tractor_6x4", "semi_lowbed", loads: ["pickup_ifs"]);
        var (fleet, deck) = (yard.Fleet, yard.Deck);
        var neck = deck.Definition.Chassis.Neck!;
        Assert.True(deck.HasNeckRamps);
        Assert.InRange(FarEnd().Y, deck.Definition.Chassis.BeltHeight - 0.02f, deck.Definition.Chassis.BeltHeight + 0.02f);
        Assert.True(fleet.ToggleNeckRamps(deck));
        yard.Run(8f);
        Assert.True(deck.NeckRampsFolded);
        var board = deck.Walkway(2);
        Assert.InRange(board.Center.Y - board.HalfExtents.Y, neck.Top - 0.005f, neck.Top + 0.005f);
        Assert.True(-board.Center.Z > neck.RearForward(deck.Definition.Chassis));

        yard.LowerRamps();
        yard.DriveUp(1, ahead: 1.7f); // On the floor they lay on.
        Assert.InRange(yard.PlaceOnDeck(fleet.Vehicles[1]).Y, 0.8f, 0.95f);
        Assert.False(fleet.CanMoveNeckRamps(deck));
        fleet.ToggleStraps(deck);
        Assert.False(fleet.ToggleNeckRamps(deck));

        Vector3 FarEnd()
        {
            var lying = deck.Walkway(2);
            return lying.Center + Vector3.Transform(new Vector3(0f, -lying.HalfExtents.Y, lying.HalfExtents.Z), lying.Rotation);
        }
    }

    /// <summary>A load that sticks out past the floor stops the ramps as they fold; once it has gone, they finish.</summary>
    [Fact]
    public void Ramps_LeanOnALoadThatSticksOut()
    {
        using var yard = new Yard("tractor_6x4", "semi_lowbed", loads: ["military_10x10"]);
        var (fleet, deck, truck) = (yard.Fleet, yard.Deck, yard.Fleet.Vehicles[1]);
        yard.LowerRamps();
        yard.DriveUp(1, ahead: 0.5f);
        Assert.Equal(StrapVerdict.Ready, fleet.ToggleStraps(deck));
        Assert.True(fleet.ToggleRamps(deck));
        yard.Run(8f);
        Assert.Equal(RampState.Stowed, deck.Ramps);
        for (var side = 0; side < 2; side++)
        {
            var ramp = deck.RampBox(side);
            var up = Vector3.Transform(Vector3.UnitY, ramp.Rotation);
            var angle = MathF.Asin(Vector3.Transform(Vector3.UnitZ, ramp.Rotation).Y) * (180f / MathF.PI);
            Assert.InRange(angle, 10f, 80f);

            // Every corner of the truck's body is on the inner side of the board, or out of its reach.
            var pose = Quaternion.Conjugate(deck.Body.Rotation);
            foreach (var box in truck.Colliders)
            {
                for (var i = 0; i < 8; i++)
                {
                    var corner = box.Center + (box.HalfExtents * new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
                    var at = Vector3.Transform(truck.Body.Position + Vector3.Transform(corner, truck.Body.Rotation) - deck.Body.Position, pose) - ramp.Center;
                    var along = Vector3.Dot(at, Vector3.Transform(Vector3.UnitZ, ramp.Rotation));
                    Assert.True(MathF.Abs(along) > ramp.HalfExtents.Z || Vector3.Dot(at, up) > ramp.HalfExtents.Y);
                }
            }
        }

        fleet.Place(truck, new Vector2(40f, 0f), -Vector2.UnitY);
        yard.Run(4f);
        Assert.InRange(Vector3.Transform(Vector3.UnitZ, deck.RampBox(0).Rotation).Y, 0.999f, 1f);
    }

    /// <summary>Ramps that already stood upright come down onto a load strapped through them.</summary>
    [Fact]
    public void UprightRamps_ComeDownOntoALoadThatSticksOut()
    {
        using var yard = new Yard("tractor_6x4", "semi_lowbed", loads: ["military_10x10"]);
        var (fleet, deck, truck) = (yard.Fleet, yard.Deck, yard.Fleet.Vehicles[1]);
        var c = deck.Definition.Chassis;
        var forward = c.LowerForward - 2f - truck.Definition.Chassis.BodyForward;
        truck.Teleport(deck.Body.Position + Vector3.Transform(new Vector3(0f, c.BeltHeight + 0.05f, -forward), deck.Body.Rotation), deck.Body.Rotation);
        yard.Run(2f);
        Assert.Equal(StrapVerdict.Ready, fleet.ToggleStraps(deck));
        yard.Run(4f);
        Assert.Equal(RampState.Stowed, deck.Ramps);
        var pose = Quaternion.Conjugate(deck.Body.Rotation);
        for (var side = 0; side < 2; side++)
        {
            var ramp = deck.RampBox(side);
            var angle = MathF.Asin(Vector3.Transform(Vector3.UnitZ, ramp.Rotation).Y) * (180f / MathF.PI);
            foreach (var wheel in truck.WheelColliders)
            {
                // The lowest point of each hanging wheel, seen from the ramp.
                var bottom = wheel.Center - (Vector3.UnitY * wheel.HalfExtents.Y);
                var at = Vector3.Transform(truck.Body.Position + Vector3.Transform(bottom, truck.Body.Rotation) - deck.Body.Position, pose) - ramp.Center;
                var along = Vector3.Dot(at, Vector3.Transform(Vector3.UnitZ, ramp.Rotation));
                var over = Vector3.Dot(at, Vector3.Transform(Vector3.UnitY, ramp.Rotation)) - ramp.HalfExtents.Y;
                Assert.True(MathF.Abs(along) > ramp.HalfExtents.Z || over > -0.03f, $"ramp at {angle} deg, {-over} m into a wheel");
            }
        }
    }

    /// <summary>A last wheel just before the end of the floor sticks out by its round tire only: the ramps still come well up.</summary>
    [Theory]
    [InlineData(0.15f, 5f)]
    [InlineData(0.3f, 18f)]
    [InlineData(0.6f, 38f)]
    public void Ramps_FoldAgainstARoundTire(float before, float least)
    {
        using var yard = new Yard("tractor_6x4", "semi_lowbed", loads: ["military_10x10"]);
        var (fleet, deck, truck) = (yard.Fleet, yard.Deck, yard.Fleet.Vehicles[1]);
        var c = deck.Definition.Chassis;
        yard.LowerRamps();
        var forward = c.BodyForward - (c.Length * 0.5f) + before - truck.Definition.Axles[^1].Forward;
        truck.Teleport(deck.Body.Position + Vector3.Transform(new Vector3(0f, c.BeltHeight + 0.05f, -forward), deck.Body.Rotation), deck.Body.Rotation);
        yard.Run(3f);
        Assert.Equal(StrapVerdict.Ready, fleet.ToggleStraps(deck));
        Assert.True(fleet.ToggleRamps(deck));
        yard.Run(8f);
        Assert.Equal(RampState.Stowed, deck.Ramps);
        for (var side = 0; side < 2; side++)
        {
            Assert.InRange(MathF.Asin(Vector3.Transform(Vector3.UnitZ, deck.RampBox(side).Rotation).Y) * (180f / MathF.PI), least, 85f);
        }
    }

    /// <summary>From the wheel of a vehicle standing on it, the trailer can be worked too; whoever straps it from there stays at the wheel.</summary>
    [Fact]
    public void DriverOfALoad_WorksTheTrailer()
    {
        using var yard = new Yard("tractor_6x4", "semi_lowbed", loads: ["pickup_ifs"]);
        var (fleet, deck) = (yard.Fleet, yard.Deck);
        yard.LowerRamps();
        yard.TakeWheel(1);
        Assert.Null(fleet.DeckInCharge);
        yard.DriveUp(1, short_: 3f);
        fleet.Enter();
        Assert.Same(deck, fleet.DeckInCharge);
        Assert.True(fleet.CanMoveNeckRamps(deck));
        Assert.True(fleet.CanMoveRamps(deck));
        Assert.Equal(StrapVerdict.Ready, fleet.ToggleStraps(deck));
        Assert.Same(deck, fleet.DeckInCharge);
        fleet.ToggleStraps(deck);
        Assert.False(fleet.Active.Frozen);
        Assert.Null(fleet.Active.StrappedTo);
    }

    [Theory]
    [InlineData("semi_flatbed")]
    [InlineData("semi_lowbed")]
    public void Ramps_WorkWhileDriving(string trailer)
    {
        using var yard = new Yard("tractor_6x4", trailer);
        var tow = yard.Fleet.Active;
        tow.ToggleEngine();
        tow.HandbrakeEngaged = false;
        Drive(8f);
        Assert.True(tow.ForwardSpeed > 2f);
        Assert.True(yard.Fleet.ToggleRamps(yard.Deck));
        Drive(9f);
        Assert.Equal(RampState.Deployed, yard.Deck.Ramps);
        Assert.True(yard.Fleet.ToggleRamps(yard.Deck));
        Drive(9f);
        Assert.Equal(RampState.Stowed, yard.Deck.Ramps);
        Assert.InRange(Lean(yard.Deck), 0f, 2f);

        void Drive(float seconds)
        {
            for (var t = 0f; t < seconds; t += TestWorld.Step)
            {
                tow.Controls = new VehicleControls { Drive = tow.ForwardSpeed < 3f ? 0.5f : 0f };
                yard.Fleet.Tick(TestWorld.Step);
            }
        }
    }

    /// <summary>Out of its slot, it tips only once most of it is out, lands, then hooks on the floor; no step jumps.</summary>
    [Theory]
    [InlineData("semi_flatbed")]
    [InlineData("trailer_car")]
    [InlineData("semi_lowbed")]
    public void Ramps_MoveWithoutJumping_BothWays(string trailer)
    {
        using var yard = new Yard(trailer == "trailer_car" ? "pickup_ifs" : "tractor_6x4", trailer);
        var under = yard.Deck.Definition.Trailer!.Deck!.Ramps.Stow == RampStow.Under;
        for (var way = 0; way < 2; way++)
        {
            Assert.True(yard.Fleet.ToggleRamps(yard.Deck));
            var last = yard.Deck.RampBox(0);
            for (var t = 0f; t < 9f; t += TestWorld.Step)
            {
                yard.Fleet.Tick(TestWorld.Step);
                var box = yard.Deck.RampBox(0);
                Assert.InRange(Vector3.Distance(box.Center, last.Center), 0f, 0.03f);
                Assert.InRange(yard.RampTipHeight(0), -0.03f, 5f);
                if (under && way == 0 && box.Center.Z < 0.2f * box.HalfExtents.Z)
                {
                    Assert.InRange(MathF.Abs(box.Rotation.X), 0f, 0.05f); // Still level.
                }

                last = box;
            }
        }

        Assert.Equal(RampState.Stowed, yard.Deck.Ramps);
    }

    /// <summary>A vehicle drives on from the floor up to the neck of the low-loader.</summary>
    [Fact]
    public void Neck_IsReachedByItsFixedRamps()
    {
        using var yard = new Yard("tractor_6x4", "semi_lowbed", loads: ["pickup_ifs"]);
        yard.LowerRamps();
        yard.DriveUp(1, ahead: 6f);
        var pickup = yard.Fleet.Vehicles[1];
        Assert.InRange(yard.PlaceOnDeck(pickup).Y, 1.2f, 1.6f);
    }

    [Theory]
    [InlineData("semi_flatbed")]
    [InlineData("semi_lowbed")]
    public void DrivingWithTheRampsDown_TheyBounceAndStayOnTheGround(string trailer)
    {
        using var yard = new Yard("tractor_6x4", trailer);
        yard.LowerRamps();
        var tow = yard.Fleet.Active;
        tow.ToggleEngine();
        tow.HandbrakeEngaged = false;
        for (var t = 0f; t < 12f; t += TestWorld.Step)
        {
            tow.Controls = new VehicleControls { Drive = tow.ForwardSpeed < 6f ? 0.6f : 0f };
            yard.Fleet.Tick(TestWorld.Step);
            Assert.InRange(yard.RampTipHeight(0), -0.05f, 1.5f);
        }

        Assert.True(tow.ForwardSpeed > 4f);
        Assert.InRange(Lean(yard.Deck), 0f, 2f);
        Assert.Equal(RampState.Deployed, yard.Deck.Ramps);
    }

    [Fact]
    public void Ramp_ThrownUp_ComesBackDownAndRests()
    {
        var ramp = new RampMotion { Out = 1f, Angle = -0.3f, Ground = -0.3f };
        var highest = -1f;
        for (var i = 0; i < 600; i++)
        {
            var bump = i is >= 60 and < 84 ? 0.05f * MathF.Sin(MathF.PI * (i - 60) / 24f) : 0f;
            ramp.Swing(5f, -0.3f + bump, 0f, 0f, false, TestWorld.Step);
            highest = MathF.Max(highest, ramp.Angle);
        }

        Assert.InRange(highest, -0.24f, 0.3f);
        Assert.True(ramp.Rests);
    }

    [Fact]
    public void Winch_IsThatOfTheTowingVehicle_AndPullsAWreckAboard()
    {
        using var yard = new Yard("tractor_6x4", "semi_lowbed", loads: ["pickup_hd_ifs_leaf"]);
        var (fleet, deck) = (yard.Fleet, yard.Deck);
        var wreck = fleet.Vehicles[1];
        yard.LowerRamps();
        yard.PutBehind(1, 3f);
        yard.Run(1f);
        var winch = deck.Winches[0];
        var front = Array.FindIndex(wreck.Definition.TowPoints, p => p.Side == VehicleSide.Front);
        Assert.False(winch.Attach(WinchTarget.On(fleet.Vehicles[0], 0)));
        Assert.True(winch.Attach(WinchTarget.On(wreck, front)));
        wreck.HandbrakeEngaged = false;
        for (var t = 0f; t < 60f && !wreck.IsWholeOn(deck); t += TestWorld.Step)
        {
            winch.Command = WinchCommand.ReelIn;
            fleet.Tick(TestWorld.Step);
        }

        winch.Command = WinchCommand.Hold;
        wreck.HandbrakeEngaged = true;
        yard.Run(2f);
        Assert.Equal(StrapVerdict.Ready, fleet.CanStrap(deck));
        fleet.ToggleStraps(deck);
        Assert.False(winch.Attached);
    }

    [Fact]
    public void Moving_WhatIsStrapped()
    {
        using var yard = new Yard("tractor_6x4", "semi_flatbed", loads: ["pickup_ifs"]);
        var (fleet, deck) = (yard.Fleet, yard.Deck);
        var pickup = fleet.Vehicles[1];
        yard.LowerRamps();
        yard.DriveUp(1);
        fleet.ToggleStraps(deck);
        var place = yard.PlaceOnDeck(pickup);

        fleet.Recover(pickup); // All of it, still strapped.
        Assert.Same(deck, pickup.StrappedTo);
        yard.Run(5f);
        Assert.InRange(Vector3.Distance(place, yard.PlaceOnDeck(pickup)), 0f, 0.001f);

        fleet.Place(pickup, new Vector2(40f, 0f), -Vector2.UnitY); // Alone.
        Assert.Null(pickup.StrappedTo);
        yard.Run(2f);
        Assert.InRange(pickup.Body.Position.Y, -0.05f, 0.05f);
        Assert.Equal(deck.Definition.Mass, deck.Mass, 1f);

        fleet.Reset(0);
        Assert.Equal(RampState.Stowed, deck.Ramps);
        yard.Run(1f);
    }

    [Fact]
    public void Detached_Loaded_StandsOnItsLegs()
    {
        using var yard = new Yard("tractor_6x4", "semi_flatbed", loads: ["truck_6x6"]);
        var (fleet, deck) = (yard.Fleet, yard.Deck);
        yard.LowerRamps();
        yard.DriveUp(1);
        fleet.ToggleStraps(deck);
        fleet.ToggleRamps(deck);
        yard.Run(8f);
        yard.TakeWheel(0);
        yard.Run(1f);
        Assert.True(fleet.ToggleTrailer());
        yard.Run(4f);
        Assert.Null(fleet.Vehicles[0].Trailer);
        Assert.InRange(Lean(deck), 0f, 3f);
        fleet.Leave();
        yard.Run(8f);
        Assert.True(deck.AtRest);
        Assert.True(fleet.Vehicles[1].AtRest);
    }

    [Fact]
    public void Riding_AndTowingALoad_AllocateNothing()
    {
        using var yard = new Yard("tractor_6x4", "semi_flatbed", loads: ["pickup_ifs"]);
        yard.LowerRamps();
        yard.DriveUp(1);
        yard.TakeWheel(1);
        yard.Fleet.Active.Controls = new VehicleControls { Drive = 0.2f };
        yard.Run(0.2f);
        var before = GC.GetAllocatedBytesForCurrentThread();
        yard.Run(1f);
        _ = yard.Fleet.CanStrap(yard.Deck);
        _ = yard.Fleet.CanMoveRamps(yard.Deck);
        _ = yard.Fleet.FindDeck(Vector3.Zero, 3f);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);

        yard.Fleet.Active.Controls = VehicleControls.None;
        yard.Fleet.Leave();
        yard.Run(3f);
        Assert.Equal(StrapVerdict.Ready, yard.Fleet.ToggleStraps(yard.Deck));
        yard.TakeWheel(0);
        yard.Fleet.Active.ToggleEngine();
        yard.Fleet.Active.HandbrakeEngaged = false;
        yard.Fleet.Active.Controls = new VehicleControls { Drive = 0.6f };
        yard.Run(1f);
        before = GC.GetAllocatedBytesForCurrentThread();
        yard.Run(1f);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Theory]
    [InlineData("\"length\": 5.4", "\"length\": 3.0")] // Too steep.
    [InlineData("\"offset\": 0.86", "\"offset\": 1.1")] // Wider than the floor.
    [InlineData("\"forward\": 9.0", "\"forward\": 5.0")] // Winch in the middle of the floor.
    [InlineData("\"body\": \"Deck\"", "\"body\": \"Tray\"")]
    public void Parse_WrongDeck_Throws(string right, string wrong)
    {
        var json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Trailers", "semi_flatbed.json"));
        Assert.Contains(right, json, StringComparison.Ordinal);
        Assert.Throws<InvalidDataException>(() => VehicleDefinitionLoader.Parse(System.Text.Encoding.UTF8.GetBytes(json.Replace(right, wrong, StringComparison.Ordinal))));
    }

    private static float Lean(Vehicle vehicle) =>
        MathF.Acos(Math.Clamp(Vector3.Transform(Vector3.UnitY, vehicle.Body.Rotation).Y, -1f, 1f)) * (180f / MathF.PI);

    /// <summary>A vehicle at the origin facing -Z, its trailer attached behind it; what is to be loaded waits aside.</summary>
    private sealed class Yard : IDisposable
    {
        private readonly TestWorld _world;

        public Yard(string tow, string trailer, float slope = 0f, string[]? loads = null, string[]? trailers = null, float behind = 0f)
        {
            _world = new TestWorld(slope);
            VehicleDefinition[] vehicles = [TestWorld.Load(tow), .. (loads ?? []).Select(id => id.StartsWith("bike_", StringComparison.Ordinal) || id.StartsWith("moto_", StringComparison.Ordinal) ? TestWorld.LoadCycle(id) : TestWorld.Load(id))];
            VehicleDefinition[] towed = [TestWorld.LoadTrailer(trailer), .. (trailers ?? []).Select(TestWorld.LoadTrailer)];
            Fleet = new VehicleFleet(_world.World, vehicles, Row(vehicles.Length, 60f), (_, z) => _world.GroundHeight(z), towed, Row(towed.Length, 100f));
            Fleet.Enter();
            var definition = towed[0].Trailer!;
            var hitch = Array.Find(vehicles[0].Hitches, h => h.Kind.Accepts(definition.Coupling))!;
            Put(Fleet.Active, 0f);
            Put(Deck, (definition.CouplerForward - hitch.Forward + 0.2f) * MathF.Cos(_world.Slope));
            Run(3f);
            Assert.True(Fleet.ToggleTrailer());
            Run(3f);
            Assert.Same(Deck, Fleet.Active.Trailer);
            if (behind != 0f)
            {
                // Another level, from a little behind the trailer on.
                var from = Rear + 0.8f;
                Vector3[] corners = [new(-20f, behind, from), new(20f, behind, from), new(-20f, behind, from + 60f), new(20f, behind, from + 60f)];
                _world.World.AddStaticMesh(corners, [0, 2, 1, 1, 2, 3]);
            }

            void Put(Vehicle vehicle, float z) =>
                vehicle.Teleport(new Vector3(0f, _world.GroundHeight(z) + 0.05f, z), Quaternion.CreateFromAxisAngle(Vector3.UnitX, _world.Slope));

            static ParkingLayout Row(int count, float x) => ParkingLayout.Create([.. Enumerable.Repeat(new Vector2(3f, 14f), count)], new Vector2(x, 0f), 0.5f);
        }

        public VehicleFleet Fleet { get; }

        public Vehicle Deck => Fleet.Trailers[0];

        /// <summary>Z of the rear end of the floor.</summary>
        private float Rear => Deck.Body.Position.Z + (((Deck.Definition.Chassis.Length * 0.5f) - Deck.Definition.Chassis.BodyForward) * MathF.Cos(_world.Slope));

        public void Run(float seconds)
        {
            for (var i = 0; i < (int)MathF.Round(seconds / TestWorld.Step); i++)
            {
                Fleet.Tick(TestWorld.Step);
            }
        }

        public void LowerRamps()
        {
            Assert.True(Fleet.ToggleRamps(Deck));
            Run(9f);
            Assert.Equal(RampState.Deployed, Deck.Ramps);
        }

        /// <summary>Of the end of a ramp's lower face, over the ground.</summary>
        public float RampTipHeight(int side)
        {
            var box = Deck.RampBox(side);
            var tip = Deck.Body.Position + Vector3.Transform(box.Center + Vector3.Transform(new Vector3(0f, -box.HalfExtents.Y, box.HalfExtents.Z), box.Rotation), Deck.Body.Rotation);
            return (tip.Y - _world.GroundHeight(tip.Z)) * MathF.Cos(_world.Slope);
        }

        public Vector3 PlaceOnDeck(Vehicle vehicle) =>
            Vector3.Transform(vehicle.Body.Position - Deck.Body.Position, Quaternion.Conjugate(Deck.Body.Rotation));

        /// <summary>On the wheels of all, stands and legs left out, N.</summary>
        public float Weight()
        {
            var sum = 0f;
            foreach (var vehicle in Fleet.All)
            {
                if (vehicle.RidesOn != null)
                {
                    continue;
                }

                foreach (ref readonly var wheel in vehicle.Wheels)
                {
                    sum += vehicle == Deck || vehicle == Fleet.Vehicles[0] ? wheel.Load : 0f;
                }
            }

            return sum;
        }

        public void TakeWheel(int vehicle)
        {
            Fleet.Leave();
            Fleet.Select(vehicle);
            Fleet.Enter();
        }

        public void PutBehind(int vehicle, float gap)
        {
            var c = Fleet.Vehicles[vehicle].Definition.Chassis;
            var front = Rear + Deck.Definition.Trailer!.Deck!.Ramps.Length + gap;
            Fleet.Place(Fleet.Vehicles[vehicle], new Vector2(0f, front + c.BodyForward + (c.Length * 0.5f)), -Vector2.UnitY);
        }

        public void HitchBehind(Vehicle vehicle, Vehicle small)
        {
            var hitch = Array.Find(vehicle.Definition.Hitches, h => h.Kind.Accepts(small.Definition.Trailer!.Coupling))!;
            TakeWheel(1);
            PutBehind(1, 4f);
            var at = vehicle.Body.Position + new Vector3(0f, 0f, small.Definition.Trailer!.CouplerForward - hitch.Forward + 0.1f);
            Fleet.Place(small, new Vector2(at.X, at.Z), -Vector2.UnitY);
            Run(2f);
            Assert.True(Fleet.ToggleTrailer());
            Run(3f);
            Assert.Same(small, vehicle.Trailer);
        }

        /// <summary>Drives a vehicle up the ramps, to the middle of the floor behind the neck or <paramref name="ahead"/> of it, then gets out.</summary>
        /// <param name="short_">m short of that.</param>
        public void DriveUp(int index, float ahead = 0f, float short_ = 0f, Action? watch = null)
        {
            var vehicle = Fleet.Vehicles[index];
            if (vehicle.Trailer == null)
            {
                PutBehind(index, 4f);
            }

            TakeWheel(index);
            vehicle.ToggleEngine();
            vehicle.HandbrakeEngaged = false;
            if (!vehicle.LowRange)
            {
                // An axle hangs in the air as the vehicle tips over the end of the ramps: all it has against spinning.
                vehicle.ToggleLowRange();
                vehicle.ToggleFourWheelDrive();
                vehicle.ToggleDiffLock();
            }

            var c = Deck.Definition.Chassis;
            var target = Deck.Body.Position.Z - c.LowerForward - ahead + short_ + vehicle.Definition.Chassis.BodyForward;
            if (vehicle.Trailer != null)
            {
                target -= 2f;
            }

            var t = 0f;
            for (; t < 60f && vehicle.Body.Position.Z > target; t += TestWorld.Step)
            {
                var left = vehicle.Body.Position.Z - target;
                var wanted = MathF.Min(1.5f, 0.3f + left);
                vehicle.Controls = new VehicleControls { Drive = Math.Clamp((wanted - vehicle.ForwardSpeed) * 1.5f, -0.5f, 1f), Steer = Math.Clamp(-vehicle.Body.Position.X, -0.3f, 0.3f) };
                Fleet.Tick(TestWorld.Step);
                watch?.Invoke();
                Assert.InRange(Lean(vehicle), 0f, 30f);
            }

            Assert.True(t < 60f, $"stuck {vehicle.Body.Position.Z - target} m short");
            vehicle.Controls = new VehicleControls { Drive = -0.5f };
            for (t = 0f; t < 2f && vehicle.ForwardSpeed > 0.1f; t += TestWorld.Step)
            {
                Fleet.Tick(TestWorld.Step);
            }

            vehicle.Controls = VehicleControls.None;
            Fleet.Leave();
            Run(3f);
            Assert.InRange(vehicle.Body.LinearVelocity.Length(), 0f, 0.03f);
        }

        public void BackDown(int index, bool straight = true)
        {
            var vehicle = Fleet.Vehicles[index];
            TakeWheel(index);
            vehicle.ToggleEngine();
            vehicle.HandbrakeEngaged = false;
            var c = vehicle.Definition.Chassis;
            var target = Rear + Deck.Definition.Trailer!.Deck!.Ramps.Length + (c.Length * 0.5f) + 2f;
            var t = 0f;
            for (; t < 60f && vehicle.Body.Position.Z < target; t += TestWorld.Step)
            {
                vehicle.Controls = new VehicleControls { Drive = Math.Clamp((-1.2f - vehicle.ForwardSpeed) * 1.5f, -1f, 0.5f) };
                Fleet.Tick(TestWorld.Step);
                if (!straight && t > 4f)
                {
                    break; // It backs a trailer: a driver would steer.
                }
            }

            Assert.True(t < 60f);
            vehicle.Controls = VehicleControls.None;
            Fleet.Leave();
            Run(4f);
        }

        /// <summary>The trailer behind its tractor: off, a turn each way, and to a stop.</summary>
        public void DriveAround()
        {
            TakeWheel(0);
            var tow = Fleet.Active;
            tow.ToggleEngine();
            tow.HandbrakeEngaged = false;
            Drive(1f, 0f, 12f);
            Assert.True(tow.ForwardSpeed > 4f, $"{tow.ForwardSpeed} m/s");
            Drive(0.4f, 0.5f, 5f);
            Drive(0.4f, -0.5f, 5f);
            for (var t = 0f; t < 10f && tow.ForwardSpeed > 0.5f; t += TestWorld.Step)
            {
                Tick(-1f, 0f);
            }

            tow.Controls = VehicleControls.None;
            tow.HandbrakeEngaged = true;
            Run(3f);
            Assert.InRange(tow.Body.LinearVelocity.Length(), 0f, 0.05f);
            Assert.Equal(0f, tow.Damage);
            tow.ToggleEngine();

            void Drive(float drive, float steer, float seconds)
            {
                for (var t = 0f; t < seconds; t += TestWorld.Step)
                {
                    Tick(drive, steer);
                }
            }

            void Tick(float drive, float steer)
            {
                tow.Controls = new VehicleControls { Drive = drive, Steer = steer };
                Fleet.Tick(TestWorld.Step);
                Assert.InRange(MathF.Max(Lean(tow), Lean(Deck)), 0f, 12f);
            }
        }

        public void Dispose() => _world.Dispose();
    }
}
