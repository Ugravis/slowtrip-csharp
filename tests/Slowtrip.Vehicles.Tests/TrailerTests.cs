using System.Numerics;
using Slowtrip.Sim.Cargo;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Parking;
using Slowtrip.Vehicles.Simulation;
using Slowtrip.Vehicles.Towing;
using Slowtrip.Vehicles.Winching;
using Xunit;

namespace Slowtrip.Vehicles.Tests;

public class TrailerTests
{
    public static readonly string[] AllTrailers = ["trailer_compact", "trailer_utility", "trailer_central_axle", "trailer_gooseneck_camper", "semi_curtain", "semi_mega", "semi_tanker"];

    /// <summary>Every trailer behind a vehicle made for it, and every hitch used.</summary>
    public static TheoryData<string, string> Pairs => new()
    {
        { "suv_compact", "trailer_compact" },
        { "pickup_ifs", "trailer_compact" },
        { "pickup_ifs", "trailer_utility" },
        { "pickup_hd_ifs_leaf", "trailer_utility" },
        { "pickup_hd_ifs_leaf", "trailer_gooseneck_camper" },
        { "truck_6x6", "trailer_utility" },
        { "military_10x10", "trailer_utility" },
        { "tractor_4x2", "semi_curtain" },
        { "tractor_4x2", "semi_tanker" },
        { "tractor_6x4", "semi_tanker" },
        { "tractor_low", "semi_curtain" },
        { "tractor_low", "semi_mega" },
        { "rigid_6x4", "trailer_central_axle" },
        { "truck_6x6", "trailer_central_axle" },
    };

    [Theory]
    [InlineData(HitchKind.Ball, "Ball")]
    [InlineData(HitchKind.Hook, "Hook LowDrawbar")]
    [InlineData(HitchKind.Combined, "Ball Hook LowDrawbar")]
    [InlineData(HitchKind.UnderslungHook, "LowDrawbar")]
    [InlineData(HitchKind.Gooseneck, "Gooseneck")]
    [InlineData(HitchKind.LowFifthWheel, "LowKingpin")]
    [InlineData(HitchKind.HighFifthWheel, "HighKingpin")]
    [InlineData(HitchKind.StandardFifthWheel, "StandardKingpin")]
    [InlineData(HitchKind.LowStandardFifthWheel, "LowKingpin StandardKingpin")]
    [InlineData(HitchKind.StandardHighFifthWheel, "StandardKingpin HighKingpin")]
    public void Hitch_AcceptsItsCouplingsOnly(HitchKind hitch, string accepted) =>
        Assert.Equal(accepted, string.Join(' ', Enum.GetValues<CouplingKind>().Where(c => hitch.Accepts(c))));

    [Fact]
    public void Trailers_CoverEveryCouplingOnce() =>
        Assert.Equal(Enum.GetValues<CouplingKind>(), AllTrailers.Select(t => TestWorld.LoadTrailer(t).Trailer!.Coupling).Order());

    [Fact]
    public void Parse_HitchOnTheTowPoint_Throws()
    {
        var json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Vehicles", "suv_compact.json")).Replace("\"height\": 0.66", "\"height\": 0.45", StringComparison.Ordinal);
        Assert.Throws<InvalidDataException>(() => VehicleDefinitionLoader.Parse(System.Text.Encoding.UTF8.GetBytes(json)));
    }

    [Fact]
    public void Parse_VehicleWithoutEngine_Throws()
    {
        var json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Vehicles", "suv_compact.json")).Replace("\"engine\":", "\"notEngine\":", StringComparison.Ordinal);
        Assert.Throws<InvalidDataException>(() => VehicleDefinitionLoader.Parse(System.Text.Encoding.UTF8.GetBytes(json)));
    }

    [Theory]
    [InlineData("trailer_compact")]
    [InlineData("trailer_utility")]
    [InlineData("semi_curtain")]
    [InlineData("semi_mega")]
    [InlineData("semi_tanker")]
    [InlineData("trailer_central_axle")]
    [InlineData("trailer_gooseneck_camper")]
    public void Alone_StandsLevelOnItsLegsThenSleeps(string id)
    {
        using var world = new TestWorld();
        var trailer = world.Spawn(TestWorld.LoadTrailer(id));
        world.Run(trailer, 6f);
        Assert.True(trailer.AtRest);
        AssertLevel(trailer, 1.5f);
        Assert.InRange(trailer.Body.Position.Y, -0.06f, 0.06f);

        trailer.Cargo.FillTo(1f);
        world.Run(trailer, 6f);
        Assert.True(trailer.AtRest);
        AssertLevel(trailer, 2.5f);
    }

    [Theory]
    [MemberData(nameof(Pairs))]
    public void Attach_FromAStepAway_JoinsAndTransfersWeight(string vehicle, string trailer)
    {
        using var world = new TestWorld();
        var fleet = Create(world, vehicle, trailer, gap: 0.4f, side: 0.3f);
        Run(world, fleet, 3f);
        var before = Load(fleet.Active);
        Assert.Same(fleet.Trailers[0], fleet.TrailerInReach);
        Assert.True(fleet.ToggleTrailer());
        Run(world, fleet, 4f);

        Assert.Same(fleet.Trailers[0], fleet.Active.Trailer);
        Assert.Null(fleet.TrailerInReach);
        Assert.InRange(JointGap(fleet.Active), 0f, 0.01f);
        var expected = fleet.Trailers[0].CouplerLoad;
        var tolerance = (0.1f * expected) + (0.01f * before) + (0.03f * 9.81f * fleet.Trailers[0].Mass); // Friction in the leaves holds a little.
        Assert.InRange(Load(fleet.Active) - before, expected - tolerance, expected + tolerance);
        AssertLevel(fleet.Active, 4f);
        AssertLevel(fleet.Trailers[0], 4f);
        Assert.Equal(0f, fleet.Active.Damage);
    }

    [Theory]
    [MemberData(nameof(Pairs))]
    public void Towing_DrivesTurnsAndStops_StaysJoinedAndUpright(string vehicle, string trailer)
    {
        using var world = new TestWorld();
        var fleet = Attached(world, vehicle, trailer);
        if (fleet.Trailers[0].Definition.LoadsGoods)
        {
            fleet.Trailers[0].Cargo.FillTo(0.4f);
        }

        var tow = fleet.Active;
        tow.ToggleEngine();
        tow.HandbrakeEngaged = false;
        var worst = 0f;
        var lean = 0f;
        Drive(1f, 0f, 10f);
        Assert.True(tow.ForwardSpeed > 4f, $"{tow.ForwardSpeed} m/s");
        Drive(0.5f, 0.6f, 6f);
        Drive(0.5f, -0.6f, 6f);
        Drive(-1f, 0f, 8f, stop: true);
        tow.Controls = VehicleControls.None;
        tow.HandbrakeEngaged = true;
        Run(world, fleet, 4f);
        Assert.InRange(worst, 0f, 0.03f);
        Assert.InRange(lean, 0f, 12f);
        Assert.True(tow.Body.LinearVelocity.Length() < 0.05f);
        Assert.Equal(0f, tow.Damage);

        void Drive(float drive, float steer, float seconds, bool stop = false)
        {
            for (var t = 0f; t < seconds && (!stop || tow.ForwardSpeed > 0.5f); t += TestWorld.Step)
            {
                tow.Controls = new VehicleControls { Drive = drive, Steer = steer };
                fleet.Tick(TestWorld.Step);
                worst = MathF.Max(worst, JointGap(tow));
                lean = MathF.Max(lean, MathF.Max(Lean(tow), Lean(fleet.Trailers[0])));
            }
        }
    }

    [Theory]
    [InlineData("suv_compact", "trailer_compact")]
    [InlineData("tractor_4x2", "semi_curtain")]
    [InlineData("tractor_6x4", "semi_tanker")]
    [InlineData("tractor_low", "semi_mega")]
    [InlineData("rigid_6x4", "trailer_central_axle")]
    [InlineData("pickup_hd_ifs_leaf", "trailer_gooseneck_camper")]
    public void Reversing_AtFullLock_JackknifesWithoutBlowingUp(string vehicle, string trailer)
    {
        using var world = new TestWorld();
        var fleet = Attached(world, vehicle, trailer);
        var tow = fleet.Active;
        tow.ToggleEngine();
        tow.HandbrakeEngaged = false;
        for (var t = 0f; t < 15f; t += TestWorld.Step)
        {
            tow.Controls = new VehicleControls { Drive = -0.5f, Steer = 1f };
            fleet.Tick(TestWorld.Step);
            Assert.InRange(JointGap(tow), 0f, 0.1f);
            Assert.InRange(MathF.Max(Lean(tow), Lean(fleet.Trailers[0])), 0f, 20f);
            Assert.True(tow.Body.LinearVelocity.Length() < 15f);
        }
    }

    /// <summary>Loaded to its limits, at the angles of a tight turn: the bodies, 0.75 m apart in line, never meet.</summary>
    [Fact]
    public void RoadTrain_Loaded_TurnsAtFullLock_WithoutItsBodiesMeeting()
    {
        using var world = new TestWorld();
        var fleet = Attached(world, "rigid_6x4", "trailer_central_axle");
        var tow = fleet.Active;
        var trailer = fleet.Trailers[0];
        tow.Cargo.FillTo(1f);
        trailer.Cargo.FillTo(1f);
        var c = trailer.Definition.Chassis;
        var front = c.BodyForward + (c.Length * 0.5f);
        var rear = tow.Definition.Chassis.BodyForward - (tow.Definition.Chassis.Length * 0.5f);
        tow.ToggleEngine();
        tow.HandbrakeEngaged = false;
        var fold = 0f;
        for (var t = 0f; t < 25f; t += TestWorld.Step)
        {
            tow.Controls = new VehicleControls { Drive = tow.ForwardSpeed < 3f ? 0.7f : 0f, Steer = 1f };
            fleet.Tick(TestWorld.Step);
            var turn = Quaternion.Conjugate(tow.Body.Rotation) * trailer.Body.Rotation;
            var ahead = Vector3.Transform(-Vector3.UnitZ, turn);
            fold = MathF.Max(fold, MathF.Atan2(MathF.Abs(ahead.X), -ahead.Z) * (180f / MathF.PI));
            for (var side = -1f; side <= 1f; side += 2f)
            {
                // The truck's rear corners, seen from the trailer: behind the plane of its front, or beside it.
                var corner = tow.Body.Position + Vector3.Transform(new Vector3(side * 1.25f, 1.5f, -rear), tow.Body.Rotation);
                var local = Vector3.Transform(corner - trailer.Body.Position, Quaternion.Conjugate(trailer.Body.Rotation));
                Assert.True(-local.Z > front + 0.1f || MathF.Abs(local.X) > 1.3f, $"{-local.Z - front} m at {fold} degrees");
            }

            Assert.InRange(MathF.Max(Lean(tow), Lean(trailer)), 0f, 10f);
        }

        Assert.InRange(fold, 30f, 65f); // Short of the coupling's own limit.
        Assert.Equal(0f, tow.Damage);
    }

    /// <summary>Full of goods, both of them, and steered as hard as the driver can: they lean, and come back.</summary>
    [Theory]
    [InlineData("tractor_4x2", "semi_curtain", 25f)]
    [InlineData("tractor_4x2", "semi_curtain", 70f)]
    [InlineData("tractor_low", "semi_curtain", 70f)]
    [InlineData("tractor_low", "semi_mega", 25f)]
    [InlineData("tractor_low", "semi_mega", 70f)]
    [InlineData("tractor_6x4", "semi_tanker", 70f)]
    [InlineData("rigid_6x4", "trailer_central_axle", 25f)]
    [InlineData("rigid_6x4", "trailer_central_axle", 70f)]
    [InlineData("pickup_hd_ifs_leaf", "trailer_utility", 25f)]
    [InlineData("pickup_hd_ifs_leaf", "trailer_utility", 60f)]
    [InlineData("pickup_hd_ifs_leaf", "trailer_gooseneck_camper", 25f)]
    [InlineData("pickup_hd_ifs_leaf", "trailer_gooseneck_camper", 60f)]
    public void Loaded_AtFullLock_StaysUpright(string vehicle, string trailer, float kmh)
    {
        using var world = new TestWorld();
        var fleet = Attached(world, vehicle, trailer);
        var tow = fleet.Active;
        var towed = fleet.Trailers[0];
        tow.Cargo.FillTo(1f);
        towed.Cargo.FillTo(1f);
        Run(world, fleet, 1f);
        tow.ToggleEngine();
        tow.HandbrakeEngaged = false;
        var speed = kmh / 3.6f;
        for (var t = 0f; t < 60f && tow.ForwardSpeed < speed; t += TestWorld.Step)
        {
            tow.Controls = new VehicleControls { Drive = 1f };
            fleet.Tick(TestWorld.Step);
        }

        Assert.True(tow.ForwardSpeed >= speed, $"{tow.ForwardSpeed * 3.6f} km/h");
        for (var t = 0f; t < 10f; t += TestWorld.Step)
        {
            tow.Controls = new VehicleControls { Drive = tow.ForwardSpeed < speed ? 0.7f : 0f, Steer = t < 5f ? 1f : -1f };
            fleet.Tick(TestWorld.Step);
            Assert.InRange(MathF.Max(Lean(tow), Lean(towed)), 0f, 12f);
        }
    }

    /// <summary>In line, as long as the longest road train allowed in Europe.</summary>
    [Fact]
    public void RoadTrain_IsAsLongAsTheLawAllows()
    {
        var truck = TestWorld.Load("rigid_6x4");
        var towed = TestWorld.LoadTrailer("trailer_central_axle");
        var front = truck.Chassis.BodyForward + (truck.Chassis.Length * 0.5f);
        var coupler = front - truck.Hitches[0].Forward;
        var behind = towed.Trailer!.CouplerForward - towed.Chassis.BodyForward + (towed.Chassis.Length * 0.5f);
        Assert.InRange(coupler + behind, 18.6f, 18.75f);
    }

    /// <summary>Drawbars adjust to the height of the hitch.</summary>
    [Theory]
    [InlineData("suv_compact", "trailer_compact")]
    [InlineData("pickup_ifs", "trailer_compact")]
    [InlineData("pickup_hd_coil_leaf", "trailer_compact")]
    [InlineData("pickup_hd_coil_leaf", "trailer_utility")]
    [InlineData("pickup_hd_ifs_leaf", "trailer_utility")]
    [InlineData("military_10x10", "trailer_utility")]
    [InlineData("rigid_6x4", "trailer_central_axle")]
    public void Drawbar_MeetsTheHitch_TheTrailerRidesLevel(string vehicle, string trailer)
    {
        using var world = new TestWorld();
        var fleet = Attached(world, vehicle, trailer);
        Run(world, fleet, 3f);
        AssertLevel(fleet.Trailers[0], 1f);
    }

    /// <summary>Its nose lifted as far as its tail allows: it comes back down on its legs, loaded or not.</summary>
    [Theory]
    [InlineData("trailer_compact", 0f)]
    [InlineData("trailer_compact", 1f)]
    [InlineData("trailer_utility", 0f)]
    [InlineData("trailer_utility", 1f)]
    [InlineData("trailer_central_axle", 0f)]
    [InlineData("trailer_central_axle", 1f)]
    public void Alone_NoseLifted_ComesBackDown(string id, float load)
    {
        using var world = new TestWorld();
        var trailer = world.Spawn(TestWorld.LoadTrailer(id));
        trailer.Cargo.FillTo(load);
        world.Run(trailer, 1f);
        trailer.Teleport(new Vector3(0f, 0.05f, 0f), Quaternion.CreateFromAxisAngle(Vector3.UnitX, 18f * MathF.PI / 180f));
        world.Run(trailer, 8f);
        AssertLevel(trailer, 3f);
    }

    [Theory]
    [InlineData("tractor_4x2", "semi_curtain")]
    [InlineData("tractor_4x2", "semi_tanker")]
    [InlineData("tractor_6x4", "semi_tanker")]
    [InlineData("tractor_low", "semi_curtain")]
    [InlineData("tractor_low", "semi_mega")]
    public void ReversingUnderASemi_ReachesItWithoutTouching(string vehicle, string trailer)
    {
        using var world = new TestWorld();
        var fleet = Create(world, vehicle, trailer, gap: 5f, side: 0f);
        Run(world, fleet, 3f);
        var stood = fleet.Trailers[0].Body.Position;
        var tow = fleet.Active;
        Assert.True(tow.HitchHeight(tow.Definition.Hitches[0]) < tow.Definition.Hitches[0].Height);
        tow.ToggleEngine();
        tow.HandbrakeEngaged = false;
        for (var t = 0f; t < 20f && fleet.TrailerNearby == null; t += TestWorld.Step)
        {
            tow.Controls = new VehicleControls { Drive = tow.ForwardSpeed > -1f ? -0.4f : 0f };
            fleet.Tick(TestWorld.Step);
        }

        Assert.NotNull(fleet.TrailerNearby);
        Assert.InRange(Vector3.Distance(stood, fleet.Trailers[0].Body.Position), 0f, 0.05f);
        Assert.Equal(0f, tow.Damage);
    }

    [Fact]
    public void Attached_AtRest_SleepsTogether_AndWakesTogether()
    {
        using var world = new TestWorld();
        var fleet = Attached(world, "tractor_4x2", "semi_curtain");
        fleet.Leave();
        Run(world, fleet, 8f);
        Assert.True(fleet.Active.AtRest);
        Assert.True(fleet.Trailers[0].AtRest);

        fleet.Enter();
        fleet.Active.ToggleHandbrake();
        fleet.Active.ToggleEngine();
        Run(world, fleet, 0.1f);
        Assert.True(fleet.Trailers[0].Body.IsActive);
        Assert.False(fleet.Trailers[0].HandbrakeEngaged);
    }

    [Fact]
    public void Detach_OnlyAtAStop_StandsOnItsLegs()
    {
        using var world = new TestWorld();
        var fleet = Attached(world, "tractor_4x2", "semi_curtain");
        var tow = fleet.Active;
        fleet.Trailers[0].Cargo.FillTo(0.5f);
        tow.ToggleEngine();
        tow.HandbrakeEngaged = false;
        tow.Controls = new VehicleControls { Drive = 1f };
        Run(world, fleet, 3f);
        Assert.False(fleet.CanDetachTrailer);
        Assert.False(fleet.ToggleTrailer());
        tow.Controls = new VehicleControls { Drive = -1f };
        while (tow.ForwardSpeed > 0.2f)
        {
            fleet.Tick(TestWorld.Step);
        }

        tow.Controls = VehicleControls.None;
        tow.HandbrakeEngaged = true;
        Run(world, fleet, 1f);
        Assert.True(fleet.ToggleTrailer());
        Run(world, fleet, 0.2f);
        Assert.InRange(fleet.Trailers[0].LegFoot(0), 0.1f, 0.4f); // Going down.
        Assert.NotNull(tow.Trailer);
        Assert.False(fleet.CanDetachTrailer);
        Run(world, fleet, 1.8f);
        Assert.Null(tow.Trailer);
        AssertLevel(fleet.Trailers[0], 3f);
        tow.HandbrakeEngaged = false;
        tow.Controls = new VehicleControls { Drive = 0.6f };
        var stays = fleet.Trailers[0].Body.Position;
        Run(world, fleet, 4f);
        Assert.True(Vector3.Distance(tow.Body.Position, stays) > 10f);
        Assert.InRange(Vector3.Distance(fleet.Trailers[0].Body.Position, stays), 0f, 0.15f);
        AssertLevel(fleet.Trailers[0], 3f);
    }

    [Theory]
    [MemberData(nameof(Pairs))]
    public void Recover_BringsTheTrailerAlong_StillAttached(string vehicle, string trailer)
    {
        using var world = new TestWorld(8f);
        var fleet = Attached(world, vehicle, trailer);
        fleet.Recover(fleet.Active);
        Assert.InRange(JointGap(fleet.Active), 0f, 0.001f);
        Assert.True(fleet.Trailers[0].Body.Position.Y > world.GroundHeight(fleet.Trailers[0].Body.Position.Z) + 1f);
        Run(world, fleet, 5f);
        Assert.NotNull(fleet.Active.Trailer);
        Assert.InRange(JointGap(fleet.Active), 0f, 0.02f);
        AssertLevel(fleet.Trailers[0], 12f);
        Assert.Equal(0f, fleet.Active.Damage);
    }

    [Fact]
    public void Lights_FollowTheTowingVehicle_OutOfTheBudget()
    {
        using var world = new TestWorld();
        var fleet = Attached(world, "suv_compact", "trailer_compact");
        fleet.SetHeadlights(fleet.Active, true);
        Assert.True(fleet.Trailers[0].HeadlightsOn);
        Assert.Equal(1, fleet.LitCount);
        fleet.ToggleTrailer();
        Run(world, fleet, 1.5f);
        Assert.False(fleet.Trailers[0].HeadlightsOn);
    }

    [Fact]
    public void DrivingOffWhileTheLegsGoDown_KeepsTheTrailer()
    {
        using var world = new TestWorld();
        var fleet = Attached(world, "tractor_4x2", "semi_curtain");
        Assert.True(fleet.ToggleTrailer());
        Run(world, fleet, 0.1f);
        fleet.Active.Body.SetVelocity(new Vector3(0f, 0f, -2f), Vector3.Zero);
        fleet.Trailers[0].Body.SetVelocity(new Vector3(0f, 0f, -2f), Vector3.Zero);
        fleet.Active.HandbrakeEngaged = false;
        Run(world, fleet, 1f);
        Assert.NotNull(fleet.Active.Trailer);
        Assert.Equal(fleet.Trailers[0].Definition.Trailer!.Legs.RaisedHeight, fleet.Trailers[0].LegFoot(0), 1e-3f);
    }

    [Fact]
    public void TirePressure_OfTheTrailer_FollowsTheTowingVehicle()
    {
        using var world = new TestWorld();
        var fleet = Create(world, "pickup_ifs", "trailer_utility", gap: 0.3f, side: 0f);
        fleet.Active.TirePressureTarget = 1.2f;
        Run(world, fleet, 4f);
        Assert.NotEqual(1.2f, fleet.Trailers[0].TirePressureTarget);
        Assert.True(fleet.ToggleTrailer());
        Run(world, fleet, 3f);
        Assert.Equal(1.2f, fleet.Trailers[0].TirePressureTarget);
        fleet.Active.TirePressureTarget = 2f;
        Run(world, fleet, 40f);
        Assert.Equal(2f, fleet.Trailers[0].TirePressure, 1e-3f);
    }

    /// <summary>The trailer has no handbrake of its own: releasing it releases what tows it, and the pair comes along the cable.</summary>
    [Theory]
    [InlineData("pickup_ifs", "trailer_utility")]
    [InlineData("tractor_4x2", "semi_curtain")]
    [InlineData("rigid_6x4", "trailer_central_axle")]
    public void WinchingAnAttachedTrailer_FollowsTheHandbrakeOfItsPair(string vehicle, string trailer)
    {
        using var world = new TestWorld();
        var (fleet, tow, towed, winch) = HookedByTheTail(world, vehicle, trailer);
        Assert.True(towed.HandbrakeEngaged);

        towed.ToggleHandbrake();
        Run(world, fleet, 0.5f);
        Assert.False(tow.HandbrakeEngaged);
        Assert.False(towed.HandbrakeEngaged);
        var from = towed.Body.Position.Z;
        winch.Command = WinchCommand.ReelIn;
        Run(world, fleet, 8f);
        Assert.True(towed.Body.Position.Z > from + 2f, $"{towed.Body.Position.Z - from} m");
        Assert.InRange(JointGap(tow), 0f, 0.05f);

        winch.Detach();
        Run(world, fleet, 3f);
        Assert.True(tow.HandbrakeEngaged);
        Assert.True(towed.HandbrakeEngaged);
        Assert.True(towed.Body.LinearVelocity.Length() < 0.05f);
    }

    [Theory]
    [InlineData("pickup_ifs", "trailer_compact", 1f)]
    [InlineData("pickup_ifs", "trailer_utility", 1f)]
    [InlineData("tractor_4x2", "semi_curtain", 1f)]
    [InlineData("tractor_6x4", "semi_tanker", -1f)]
    [InlineData("tractor_low", "semi_mega", -1f)]
    [InlineData("rigid_6x4", "trailer_central_axle", 1f)]
    public void PulledByTheTrailersTail_ThroughATurn_FollowsWithoutFolding(string vehicle, string trailer, float side)
    {
        using var world = new TestWorld();
        var (fleet, tow, towed, winch) = HookedByTheTail(world, vehicle, trailer);
        towed.ToggleHandbrake();
        var truck = fleet.Active;
        truck.ToggleEngine();
        truck.HandbrakeEngaged = false;
        Run(world, fleet, 1f);
        var most = 0f;
        var fold = 0f;
        var off = 0f;
        for (var time = 0f; time < 24f; time += TestWorld.Step)
        {
            truck.Controls = new VehicleControls { Drive = truck.ForwardSpeed < 3f ? 0.6f : 0f, Steer = time is > 5f and < 13f ? 0.6f * side : 0f };
            fleet.Tick(TestWorld.Step);
            var back = Vector3.Transform(Vector3.UnitZ, towed.Body.Rotation);
            fold = Degrees(back, Vector3.Transform(Vector3.UnitZ, tow.Body.Rotation));
            off = Degrees(back, winch.Path.ToDirection);
            most = MathF.Max(most, fold);
            Assert.InRange(JointGap(tow), 0f, 0.1f);
        }

        Assert.InRange(most, 5f, 45f);
        Assert.InRange(fold, 0f, 10f); // Straight again behind the truck.
        Assert.InRange(off, 0f, 5f);
        Assert.True(MathF.Abs(towed.Body.Position.X) > 20f);

        static float Degrees(Vector3 a, Vector3 b) =>
            MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(a with { Y = 0f }), Vector3.Normalize(b with { Y = 0f })), -1f, 1f)) * (180f / MathF.PI);
    }

    [Fact]
    public void Tanker_IsDefinedEmpty_AndCarriesItsFuelAsALoad()
    {
        using var world = new TestWorld();
        var tanker = world.Spawn(TestWorld.LoadTrailer("semi_tanker"));
        Assert.Equal(CargoKind.Fuel, tanker.Cargo.Only);
        Assert.False(tanker.Definition.LoadsGoods);
        Assert.InRange(tanker.Definition.Mass, 7000f, 9000f);
        Assert.InRange(tanker.Mass, 25500f, 26500f);
        Assert.Equal(tanker.Definition.Mass + tanker.Cargo.Contents.Weight, tanker.Mass, 1f);
        Assert.InRange(OvalTank.Level(tanker.Cargo.VolumeShare), 0.54f, 0.56f); // As the fuel station's.
        Assert.Equal(0, tanker.Cargo.Room(CargoKind.WaterCan));

        tanker.Cargo.Contents.Clear();
        world.Run(tanker, 1f);
        Assert.Equal(tanker.Definition.Mass, tanker.Mass, 1f);
        tanker.ResetState(Vector3.Zero, Quaternion.Identity);
        Assert.InRange(tanker.Mass, 25500f, 26500f);
    }

    [Theory]
    [InlineData(0f, 0f, 0f)]
    [InlineData(0.5f, 0.5f, 0.2878f)] // Half a disc: its centroid 4 / 3π of a radius under the axis.
    [InlineData(1f, 1f, 0.5f)]
    public void OvalTank_LevelAndCentreFollowTheVolume(float share, float level, float center)
    {
        Assert.Equal(level, OvalTank.Level(share), 2e-3f);
        Assert.Equal(center, OvalTank.CenterOfMass(share), 2e-3f);
    }

    [Theory]
    [InlineData("trailer_compact")]
    [InlineData("trailer_utility")]
    [InlineData("semi_curtain")]
    public void Frame_Collides_AlongItsRailsAndDrawbar(string id)
    {
        using var world = new TestWorld();
        var trailer = world.Spawn(TestWorld.LoadTrailer(id));
        var d = trailer.Definition;
        Assert.True(Covered(new Vector3(0.44f, (d.FrameTop + d.FrameBottom) * 0.5f, 0f)));
        if (d.Trailer!.Coupling.HasDrawbar())
        {
            // Half way along each beam, and nothing between them.
            var middle = Vector3.Lerp(new Vector3(0.445f, d.FrameTop - 0.05f, -d.Trailer.FrameFront(d.Chassis)), d.Trailer.Coupler, 0.4f);
            Assert.True(Covered(middle));
            Assert.True(Covered(middle with { X = -middle.X }));
            Assert.False(Covered(middle with { X = 0f }));
        }

        bool Covered(Vector3 point)
        {
            foreach (var box in trailer.Colliders)
            {
                var q = Vector3.Abs(Vector3.Transform(point - box.Center, Quaternion.Conjugate(box.Rotation))) - box.HalfExtents;
                if (q.X <= 0f && q.Y <= 0f && q.Z <= 0f)
                {
                    return true;
                }
            }

            return false;
        }
    }

    [Fact]
    public void Reset_DetachesAndEmpties()
    {
        using var world = new TestWorld();
        var fleet = Attached(world, "pickup_ifs", "trailer_utility");
        fleet.Trailers[0].Cargo.Contents[CargoKind.WaterCan] = 5;
        fleet.Reset(0);
        Assert.Null(fleet.Active.Trailer);
        Assert.Null(fleet.Trailers[0].TowedBy);
        Assert.Equal(0, fleet.Trailers[0].Cargo.Contents.Weight);
        Run(world, fleet, 1f);
    }

    [Fact]
    public void IncompatibleTrailer_IsNotOffered()
    {
        using var world = new TestWorld();
        var fleet = Create(world, "suv_compact", "trailer_utility", gap: 0.3f, side: 0f);
        Run(world, fleet, 1f);
        Assert.Null(fleet.TrailerInReach);
        Assert.False(fleet.ToggleTrailer());
        Assert.Same(fleet.Trailers[0], fleet.TrailerIncompatible);
    }

    [Theory]
    [InlineData("tractor_6x4", "semi_mega", 3.2f)] // Its tail meets the nose of the low trailer.
    [InlineData("pickup_ifs", "semi_curtain", 0.5f)]
    [InlineData("pickup_hd_coil_leaf", "trailer_gooseneck_camper", 0.5f)]
    [InlineData("tractor_4x2", "trailer_compact", 0.5f)]
    [InlineData("rigid_6x4", "trailer_utility", 0.5f)] // Its drawbar is too high to go under the truck.
    public void IncompatibleTrailer_IsReportedOnceBodiesAreClose(string vehicle, string trailer, float gap)
    {
        using var world = new TestWorld();
        var fleet = Create(world, vehicle, trailer, gap, side: 0f);
        Assert.Same(fleet.Trailers[0], fleet.TrailerIncompatible);
        Assert.Null(fleet.TrailerInReach);

        var far = Create(world, vehicle, trailer, gap + 3f, side: 0f);
        Assert.Null(far.TrailerIncompatible);
    }

    [Fact]
    public void CompatibleTrailer_IsNotReportedAsIncompatible()
    {
        using var world = new TestWorld();
        var fleet = Create(world, "tractor_low", "semi_mega", gap: 0.5f, side: 0f);
        Assert.Null(fleet.TrailerIncompatible);
    }

    [Fact]
    public void Towing_AllocatesNothing()
    {
        using var world = new TestWorld();
        var fleet = Attached(world, "tractor_6x4", "semi_tanker");
        fleet.Active.ToggleEngine();
        fleet.Active.HandbrakeEngaged = false;
        fleet.Active.Controls = new VehicleControls { Drive = 1f, Steer = 0.2f };
        Run(world, fleet, 1f);
        var before = GC.GetAllocatedBytesForCurrentThread();
        Run(world, fleet, 1f);
        _ = fleet.TrailerInReach;
        _ = fleet.CanDetachTrailer;
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    /// <summary>The vehicle at the origin facing -Z, the trailer behind it with its coupler <paramref name="gap"/> m short of the hitch.</summary>
    internal static VehicleFleet Create(TestWorld world, string vehicle, string trailer, float gap, float side)
    {
        VehicleDefinition[] vehicles = [TestWorld.Load(vehicle)];
        VehicleDefinition[] trailers = [TestWorld.LoadTrailer(trailer)];
        var fleet = new VehicleFleet(world.World, vehicles, Row(0f), (_, z) => world.GroundHeight(z), trailers, Row(40f));
        fleet.Enter();
        var towed = trailers[0].Trailer!;
        var hitch = Array.Find(vehicles[0].Hitches, h => h.Kind.Accepts(towed.Coupling));
        var back = -(hitch?.Forward ?? vehicles[0].Hitches[0].Forward) + gap + towed.CouplerForward;
        PutOnSlope(fleet.Active, 0f, 0f);
        PutOnSlope(fleet.Trailers[0], side, back * MathF.Cos(world.Slope));
        return fleet;

        void PutOnSlope(Vehicle put, float x, float z) =>
            put.Teleport(new Vector3(x, world.GroundHeight(z) + 0.05f, z), Quaternion.CreateFromAxisAngle(Vector3.UnitX, world.Slope));

        static ParkingLayout Row(float z) => ParkingLayout.Create([new Vector2(3f, 12f)], new Vector2(0f, z), 0.5f);
    }

    /// <summary>A 6x6 truck, driven, its rear winch hooked to the tail of a trailer that another vehicle tows.</summary>
    private static (VehicleFleet Fleet, Vehicle Tow, Vehicle Towed, Winch Winch) HookedByTheTail(TestWorld world, string vehicle, string trailer)
    {
        VehicleDefinition[] vehicles = [TestWorld.Load(vehicle), TestWorld.Load("truck_6x6")];
        VehicleDefinition[] trailers = [TestWorld.LoadTrailer(trailer)];
        var fleet = new VehicleFleet(world.World, vehicles, ParkingLayout.Create([new Vector2(3f, 12f), new Vector2(3f, 12f)], Vector2.Zero, 6f), (_, z) => world.GroundHeight(z), trailers, ParkingLayout.Create([new Vector2(3f, 12f)], new Vector2(60f, 60f), 0.5f));
        fleet.Enter();
        var tow = fleet.Vehicles[0];
        var towed = fleet.Trailers[0];
        var definition = trailers[0].Trailer!;
        var hitch = Array.Find(vehicles[0].Hitches, h => h.Kind.Accepts(definition.Coupling))!;
        tow.Teleport(new Vector3(0f, 0.05f, 0f), Quaternion.Identity);
        towed.Teleport(new Vector3(0f, 0.05f, definition.CouplerForward - hitch.Forward + 0.1f), Quaternion.Identity);
        Run(world, fleet, 3f);
        Assert.True(fleet.ToggleTrailer());
        Run(world, fleet, 3f);
        fleet.Leave();
        fleet.Select(1);
        fleet.Enter();
        var truck = fleet.Active;
        var tail = towed.Body.Position.Z - trailers[0].TowPoints[0].Forward;
        fleet.Place(truck, new Vector2(0f, tail + 14f), Vector2.UnitY);
        truck.HandbrakeEngaged = true;
        Run(world, fleet, 1f);
        var winch = truck.Winches[1];
        Assert.True(winch.Attach(WinchTarget.On(towed, 0)));
        return (fleet, tow, towed, winch);
    }

    internal static VehicleFleet Attached(TestWorld world, string vehicle, string trailer)
    {
        var fleet = Create(world, vehicle, trailer, gap: 0.3f, side: 0f);
        Run(world, fleet, 4f);
        Assert.True(fleet.ToggleTrailer());
        Run(world, fleet, 2f);
        Assert.NotNull(fleet.Active.Trailer);
        return fleet;
    }

    internal static void Run(TestWorld world, VehicleFleet fleet, float seconds)
    {
        _ = world;
        for (var i = 0; i < (int)MathF.Round(seconds / TestWorld.Step); i++)
        {
            fleet.Tick(TestWorld.Step);
        }
    }

    private static float Load(Vehicle vehicle)
    {
        var load = 0f;
        foreach (ref readonly var wheel in vehicle.Wheels)
        {
            load += wheel.Load;
        }

        return load;
    }

    internal static float JointGap(Vehicle tow)
    {
        var trailer = tow.Trailer!;
        var definition = trailer.Definition.Trailer!;
        return Vector3.Distance(
            tow.Body.Position + Vector3.Transform(tow.HitchInUse!.PositionFor(definition.Coupling), tow.Body.Rotation),
            trailer.Body.Position + Vector3.Transform(trailer.Coupler, trailer.Body.Rotation));
    }

    /// <summary>Degrees between its up axis and the vertical.</summary>
    internal static float Lean(Vehicle vehicle) =>
        MathF.Acos(Math.Clamp(Vector3.Transform(Vector3.UnitY, vehicle.Body.Rotation).Y, -1f, 1f)) * (180f / MathF.PI);

    private static void AssertLevel(Vehicle vehicle, float degrees) => Assert.InRange(Lean(vehicle), 0f, degrees);
}
