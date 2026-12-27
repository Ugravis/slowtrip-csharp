using System.Numerics;
using Slowtrip.Sim.Anchors;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Display;
using Slowtrip.Vehicles.Parking;
using Slowtrip.Vehicles.Simulation;
using Slowtrip.Vehicles.Winching;
using Xunit;

namespace Slowtrip.Vehicles.Tests;

public class WinchTests
{
    public static readonly string[] Winched = ["pickup_ifs", "pickup_hd_ifs_leaf", "pickup_hd_coil_leaf", "truck_6x6", "military_10x10",
        "crawler_carrier", "crawler_carrier_bogie", "crawler_fast_bogie"];

    public static TheoryData<string> WinchedIds => [.. Winched];

    /// <summary>Vehicles side by side, 12 m apart, facing +Z; the first one driven, handbrake off.</summary>
    /// <summary>One on each side, clear of the fuel filler.</summary>
    [Theory]
    [InlineData("tractor_4x2")]
    [InlineData("tractor_6x4")]
    [InlineData("tractor_low")]
    [InlineData("rigid_6x4")]
    public void RoadTrucks_HaveATowPointOnEachSide(string id)
    {
        var d = TestWorld.Load(id);
        foreach (var side in (VehicleSide[])[VehicleSide.Front, VehicleSide.Rear, VehicleSide.Left, VehicleSide.Right])
        {
            var point = Assert.Single(d.TowPoints, p => p.Side == side);
            Assert.True(Vector3.Distance(point.Position, d.Fuel.Filler.Position) > point.HalfSize + (FuelFillerDefinition.Size * 0.5f));
        }
    }

    private static VehicleFleet CreateFleet(TestWorld world, params string[] ids)
    {
        var definitions = Array.ConvertAll(ids, TestWorld.Load);
        var parking = ParkingLayout.Create(Array.ConvertAll(definitions, d => new Vector2(d.Chassis.Width, d.Chassis.Length)), Vector2.Zero, 0.5f);
        var fleet = new VehicleFleet(world.World, definitions, parking, (_, z) => world.GroundHeight(z));
        for (var i = 0; i < ids.Length; i++)
        {
            fleet.Place(fleet.Vehicles[i], new Vector2(i * 12f, 0f), Vector2.UnitY);
        }

        fleet.Enter();
        fleet.Active.HandbrakeEngaged = false;
        return fleet;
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

    private static WinchTarget Bollard(float x, float y, float z) => WinchTarget.Fixed(new AnchorPoint(AnchorKind.Bollard, new Vector3(x, y, z), 0.16f));

    [Fact]
    public void Definitions_WinchesAndTowPoints_AsFitted()
    {
        foreach (var id in (string[])[.. Winched, "race_gt3", "suv_compact"])
        {
            var d = TestWorld.Load(id);
            VehicleSide[] expected = id switch
            {
                "race_gt3" or "suv_compact" => [],
                "truck_6x6" or "crawler_fast_bogie" => [VehicleSide.Front, VehicleSide.Rear],
                _ => [VehicleSide.Front],
            };
            Assert.Equal(expected, d.Winches.Select(w => w.Side));
            Assert.Equal(Enum.GetValues<VehicleSide>(), d.TowPoints.Select(p => p.Side).Order());
            // The loader checks that they stand whole on the bodywork.
            Assert.All(d.TowPoints, p => Assert.Equal(d.Winches.Length == 0 ? TowPointKind.Light : TowPointKind.Basic, p.Kind));
        }
    }

    [Fact]
    public void Definitions_TowPointOffTheBody_IsRefused()
    {
        var json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Vehicles", "pickup_ifs.json"));
        const string Point = "\"side\": \"Rear\", \"height\": 0.78";
        Assert.Contains(Point, json);
        Assert.Throws<InvalidDataException>(() => VehicleDefinitionLoader.Parse(System.Text.Encoding.UTF8.GetBytes(json.Replace(Point, "\"side\": \"Rear\", \"height\": 0.6"))));
    }

    [Fact]
    public void Attach_LiesLoose_AndPullsNothing()
    {
        using var world = new TestWorld();
        var fleet = CreateFleet(world, "pickup_hd_coil_leaf");
        Run(fleet, 1f);
        var start = fleet.Active.Body.Position;
        var winch = fleet.Active.Winches[0];

        Assert.True(winch.Attach(Bollard(0f, 0.7f, 20f)));
        Run(fleet, 2f);

        Assert.True(winch.Slack > 0.3f);
        Assert.Equal(0f, winch.Tension);
        Assert.True(Vector3.Distance(start, fleet.Active.Body.Position) < 0.05f);
    }

    [Fact]
    public void Attach_OutOfReachOrOnItself_IsRefused()
    {
        using var world = new TestWorld();
        var fleet = CreateFleet(world, "pickup_ifs");
        var winch = fleet.Active.Winches[0];
        Assert.False(winch.Attach(Bollard(0f, 0.7f, 60f)));
        Assert.False(winch.Attach(WinchTarget.On(fleet.Active, 1)));
        Assert.False(winch.Attached);
    }

    [Theory]
    [MemberData(nameof(WinchedIds))]
    public void ReelIn_OnAFixedAnchor_PullsTheVehicleSmoothly(string id)
    {
        using var world = new TestWorld();
        var fleet = CreateFleet(world, id);
        fleet.Active.ToggleEngine(); // Its standstill brake must let go.
        Run(fleet, 2f);
        var winch = fleet.Active.Winches[0];
        Assert.True(winch.Attach(Bollard(0f, 0.7f, 22f)));
        var start = fleet.Active.Body.Position.Z;
        winch.Command = WinchCommand.ReelIn;
        var highest = 0f;
        var fastest = 0f;
        Run(fleet, 10f, () =>
        {
            highest = MathF.Max(highest, winch.Tension);
            fastest = MathF.Max(fastest, MathF.Abs(fleet.Active.ForwardSpeed));
        });

        Assert.True(fleet.Active.Body.Position.Z > start + 3f, $"Moved {fleet.Active.Body.Position.Z - start} m.");
        Assert.InRange(highest, 1f, winch.Definition.Pull * 1.05f);
        Assert.True(fastest < 2f, $"Lurched to {fastest} m/s.");
    }

    [Theory]
    [MemberData(nameof(WinchedIds))]
    public void ReelIn_HaulsTheVehicleUpA45DegreeSlope(string id)
    {
        using var world = new TestWorld(slopeDegrees: 45f);
        var fleet = CreateFleet(world, id);
        var vehicle = fleet.Active;
        vehicle.Teleport(new Vector3(0f, world.GroundHeight(0f) + 0.05f, 0f), Quaternion.CreateFromAxisAngle(Vector3.UnitX, world.Slope)); // Facing uphill.
        var winch = vehicle.Winches[0];
        Assert.True(winch.Attach(Bollard(0f, world.GroundHeight(-14f) + 0.7f, -14f)));
        winch.Command = WinchCommand.ReelIn;
        Run(fleet, 22f);
        Assert.True(TestWorld.Progress(vehicle) > 1f, $"Progress {TestWorld.Progress(vehicle)} m, tension {winch.Tension / 1000f} kN.");

        winch.Command = WinchCommand.Hold;
        Run(fleet, 1f);
        var held = TestWorld.Progress(vehicle);
        Run(fleet, 3f);
        Assert.InRange(TestWorld.Progress(vehicle), held - 0.1f, held + 0.1f); // The cable alone holds it.
    }

    [Fact]
    public void ReelIn_OnAHeldTruck_StallsAtFullPull()
    {
        using var world = new TestWorld();
        var fleet = CreateFleet(world, "pickup_ifs", "military_10x10");
        var pickup = fleet.Active;
        pickup.HandbrakeEngaged = true;
        var winch = pickup.Winches[0];
        pickup.Teleport(new Vector3(12f, 0.05f, -20f), VehicleFleet.ParkedRotation); // Behind the truck, facing its tail.
        Run(fleet, 1f);
        Assert.True(winch.Attach(WinchTarget.On(fleet.Vehicles[1], 1)));
        winch.Command = WinchCommand.ReelIn;
        var truck = fleet.Vehicles[1].Body.Position;
        var highest = 0f;
        Run(fleet, 8f, () => highest = MathF.Max(highest, winch.Tension));
        Assert.True(Vector3.Distance(truck, fleet.Vehicles[1].Body.Position) < 0.1f);
        Assert.True(highest <= winch.Definition.Pull * 1.05f, $"{highest} N");
    }

    [Fact]
    public void Cable_HeldThenAllOut_StopsAVehicleDrivingAway()
    {
        using var world = new TestWorld();
        var fleet = CreateFleet(world, "pickup_hd_coil_leaf");
        var vehicle = fleet.Active;
        var winch = vehicle.Winches[0];
        Run(fleet, 1f);
        var anchor = Bollard(0f, 0.7f, 15f);
        Assert.True(winch.Attach(anchor));
        vehicle.ToggleEngine();
        vehicle.Controls = new VehicleControls { Drive = -1f }; // Backing away from it.
        Run(fleet, 6f);
        Assert.True(winch.Length < 14f, $"The drum let {winch.Length} m out by itself."); // Its brake is stronger than the tires.
        Assert.True(winch.Tension > 1000f);
        winch.Command = WinchCommand.PayOut;
        var farthest = 0f;
        Run(fleet, 25f, () => farthest = MathF.Max(farthest, Vector3.Distance(winch.Position(), anchor.Position())));
        Assert.True(winch.Attached);
        Assert.Equal(winch.Definition.CableLength, winch.Length, precision: 3);
        Assert.True(farthest < winch.Definition.CableLength + 1f, $"{farthest} m away on {winch.Definition.CableLength} m of cable.");
        Assert.True(MathF.Abs(vehicle.ForwardSpeed) < 0.5f);
    }

    [Theory]
    [InlineData(1f)]
    [InlineData(-1f)]
    public void Towed_ByTheFront_SteersAlongTheCable_WithinItsLock(float side)
    {
        using var world = new TestWorld();
        var fleet = CreateFleet(world, "truck_6x6", "suv_compact");
        var towed = fleet.Vehicles[1];
        // Facing +Z, the right is -X. The truck, ahead and to one side, pulls with its rear winch.
        fleet.Place(towed, new Vector2(side * 10f, -16f), Vector2.UnitY);
        towed.HandbrakeEngaged = false;
        var winch = fleet.Active.Winches[1];
        fleet.Active.HandbrakeEngaged = true;
        Run(fleet, 1f);
        Assert.True(winch.Attach(WinchTarget.On(towed, 0)));
        winch.Command = WinchCommand.ReelIn;
        var offset = MathF.Abs(towed.Body.Position.X);
        var widest = 0f;
        var towards = 0f;
        Run(fleet, 14f, () =>
        {
            var steer = (towed.Wheels[0].Steer + towed.Wheels[1].Steer) * 0.5f;
            widest = MathF.Max(widest, MathF.Abs(steer));
            towards = MathF.Abs(steer) > MathF.Abs(towards) ? steer : towards;
        });

        Assert.Equal(side, MathF.Sign(towards)); // +X of the truck: it is on its right.
        Assert.True(widest <= (towed.Definition.Axles[0].MaxSteer * MathF.PI / 180f) + 0.05f);
        Assert.True(MathF.Abs(towed.Body.Position.X) < offset - 3f, $"Still {towed.Body.Position.X} m aside.");
    }

    [Theory]
    [InlineData(1f)]
    [InlineData(-1f)]
    public void Towed_ByTheRear_BacksUpAlongTheCable(float side)
    {
        using var world = new TestWorld();
        var fleet = CreateFleet(world, "truck_6x6", "suv_compact");
        var towed = fleet.Vehicles[1];
        fleet.Place(towed, new Vector2(side * 9f, -18f), -Vector2.UnitY); // Its tail to the truck.
        towed.HandbrakeEngaged = false;
        fleet.Active.HandbrakeEngaged = true;
        var winch = fleet.Active.Winches[1];
        Run(fleet, 1f);
        Assert.True(winch.Attach(WinchTarget.On(towed, 1)));
        winch.Command = WinchCommand.ReelIn;
        Run(fleet, 14f);

        // The tail points along the cable, give or take.
        var tail = Vector3.Transform(Vector3.UnitZ, towed.Body.Rotation);
        var cable = Vector3.Normalize(winch.Position() - winch.Target.Position());
        Assert.True(Vector3.Dot(tail, cable) > 0.95f, $"cos {Vector3.Dot(tail, cable)}");
        Assert.True(towed.Body.Position.Z > -14f);
    }

    [Fact]
    public void Assist_SteersStraight_WhenPulledByTheSide()
    {
        var assist = TowAssist.Compute(VehicleSide.Right, Vector3.UnitX, 0f, 10f, 0f, 8f, 2f, new TowAssist(true, 0.3f, 0f), TestWorld.Step);
        Assert.Equal(0f, assist.Steer);
    }

    [Fact]
    public void Assist_Brakes_OnlyWhenCatchingUp_AsHardAsTheGapAsks()
    {
        static float Brake(float slack, float gap, float closing, float speed = 7f)
        {
            var assist = default(TowAssist);
            for (var t = 0f; t < 3f; t += TestWorld.Step)
            {
                assist = TowAssist.Compute(VehicleSide.Front, -Vector3.UnitZ, slack, gap, closing, 8f, speed, assist, TestWorld.Step);
            }

            return assist.Brake;
        }

        Assert.Equal(0f, Brake(0f, 5f, 3f)); // Taut.
        Assert.Equal(0f, Brake(2f, 5f, -1f)); // Left behind.
        Assert.Equal(0f, Brake(2f, 5f, 3f, speed: 0f)); // At rest: the other one backs up.
        Assert.InRange(Brake(3f, 20f, 1f), 0.05f, 0.1f); // Room to spare.
        Assert.True(Brake(2f, 4f, 3f) > 2f * Brake(2f, 10f, 3f));
        Assert.Equal(3.5f / 8f, Brake(2f, 1.2f, 3f), precision: 2); // No harder, whatever is coming.
        Assert.Equal(Brake(2f, 1.2f, 3f), Brake(2f, 0.5f, 6f), precision: 2);
    }

    /// <summary>At up to 7 m/s, the driver of the tractor brakes to a stop. Returns the least way left between the hooks, m, and how hard the towed vehicle hit, m/s.</summary>
    private static (float Least, float Impact) BrakeWhileTowing(string tractorId, string towedId, float gap, float pedal)
    {
        using var world = new TestWorld();
        var fleet = CreateFleet(world, tractorId, towedId);
        var tractor = fleet.Active;
        var towed = fleet.Vehicles[1];
        var winch = towed.Winches[0];
        var hook = Array.FindIndex(tractor.Definition.TowPoints, p => p.Side == VehicleSide.Rear);
        fleet.Place(tractor, new Vector2(0f, -100f), Vector2.UnitY);
        fleet.Place(towed, new Vector2(0f, -100f - gap - tractor.Definition.TowPoints[hook].Hook.Z + winch.Definition.Position.Z), Vector2.UnitY);
        tractor.HandbrakeEngaged = false;
        towed.HandbrakeEngaged = false;
        tractor.ToggleEngine();
        Run(fleet, 0.5f);
        Assert.True(winch.Attach(WinchTarget.On(tractor, hook)));
        tractor.Controls = new VehicleControls { Drive = 0.7f };
        for (var i = 0; i < 1800 && tractor.ForwardSpeed < 7f; i++)
        {
            fleet.Tick(TestWorld.Step);
        }

        var (least, impact, closing) = (float.MaxValue, 0f, 0f);
        Run(fleet, 12f, () =>
        {
            var lost = closing - (towed.ForwardSpeed - tractor.ForwardSpeed);
            impact = lost > 0.3f ? MathF.Max(impact, closing) : impact; // In one step: more than any brake does.
            closing = towed.ForwardSpeed - tractor.ForwardSpeed;
            tractor.Controls = new VehicleControls { Drive = tractor.ForwardSpeed > 0.5f ? -pedal : 0f };
            least = MathF.Min(least, winch.Path.Length);
        });
        Assert.True(MathF.Abs(towed.ForwardSpeed) < 0.1f, $"{towed.ForwardSpeed}");
        return (least, impact);
    }

    /// <summary>Smooth braking, or enough cable: no contact.</summary>
    [Theory]
    [InlineData("suv_compact", "pickup_hd_coil_leaf", 5f, 0.1f)]
    [InlineData("truck_6x6", "pickup_ifs", 5f, 0.2f)]
    [InlineData("suv_compact", "pickup_hd_coil_leaf", 8f, 1f)]
    [InlineData("military_10x10", "truck_6x6", 8f, 1f)]
    [InlineData("truck_6x6", "military_10x10", 5f, 1f)]
    public void Towed_WhenTheTractorBrakesWithCare_StopsShortOfIt(string tractor, string towed, float gap, float pedal)
    {
        var (least, impact) = BrakeWhileTowing(tractor, towed, gap, pedal);
        Assert.Equal(0f, impact);
        Assert.True(least > 0.8f, $"{least} m left");
    }

    /// <summary>The assistance is no emergency braking: the driver has to think of the one behind.</summary>
    [Theory]
    [InlineData("suv_compact", "pickup_hd_coil_leaf")]
    [InlineData("truck_6x6", "pickup_ifs")]
    [InlineData("military_10x10", "truck_6x6")]
    public void Towed_OnAShortCable_HitsATractorThatSlamsOnItsBrakes(string tractor, string towed) =>
        Assert.True(BrakeWhileTowing(tractor, towed, 3f, 1f).Impact > 2f);

    /// <summary>From the wheel of the tractor, the winch of the towed vehicle brings that one in, not the tractor back.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReelIn_TheWinchOfTheTowed_BringsInTheOneThatIsFree(bool towedBraked)
    {
        using var world = new TestWorld();
        var fleet = CreateFleet(world, "pickup_hd_coil_leaf", "pickup_ifs");
        var tractor = fleet.Active;
        var towed = fleet.Vehicles[1];
        fleet.Place(towed, new Vector2(0f, -16f), Vector2.UnitY);
        tractor.HandbrakeEngaged = false;
        towed.HandbrakeEngaged = towedBraked;
        tractor.ToggleEngine();
        Run(fleet, 1f);
        var winch = towed.Winches[0];
        Assert.True(winch.Attach(WinchTarget.On(tractor, Array.FindIndex(tractor.Definition.TowPoints, p => p.Side == VehicleSide.Rear))));
        var (tractorZ, towedZ) = (tractor.Body.Position.Z, towed.Body.Position.Z);
        winch.Command = WinchCommand.ReelIn;
        Run(fleet, 8f);
        var (tractorMoved, towedMoved) = (tractorZ - tractor.Body.Position.Z, towed.Body.Position.Z - towedZ);
        var (moved, held) = towedBraked ? (tractorMoved, towedMoved) : (towedMoved, tractorMoved);
        Assert.True(moved > 1.5f, $"{moved} m");
        Assert.InRange(held, -0.3f, 0.3f);
    }

    /// <summary>Tracks on either end of a cable: they pull, and roll freely behind.</summary>
    [Theory]
    [InlineData("crawler_carrier", "truck_6x6")]
    [InlineData("crawler_carrier_bogie", "crawler_fast_bogie")]
    [InlineData("truck_6x6", "tracked_transport")]
    [InlineData("military_10x10", "bulldozer")]
    [InlineData("military_10x10", "excavator_medium")]
    public void Towed_ByCable_TracksPullAndFollow(string tractorId, string towedId)
    {
        using var world = new TestWorld();
        var fleet = CreateFleet(world, tractorId, towedId);
        var (tractor, towed) = (fleet.Active, fleet.Vehicles[1]);
        fleet.Place(towed, new Vector2(0f, 18f), -Vector2.UnitY); // Nose to nose: the tractor backs up.
        towed.HandbrakeEngaged = false;
        tractor.ToggleEngine();
        Run(fleet, 1f);
        var winch = tractor.Winches[0];
        Assert.True(winch.Attach(WinchTarget.On(towed, Array.FindIndex(towed.Definition.TowPoints, p => p.Side == VehicleSide.Front))));
        var from = towed.Body.Position.Z;
        tractor.Controls = new VehicleControls { Drive = -0.6f };
        Run(fleet, 14f);
        Assert.True(winch.Attached);
        Assert.True(from - towed.Body.Position.Z > 5f, $"{from - towed.Body.Position.Z} m");
        Assert.True(Vector3.Transform(Vector3.UnitZ, towed.Body.Rotation).Z > 0.9f);
        Assert.Equal(0f, towed.TotalDamageTaken);
    }

    /// <summary>Straight block across the way, sloping sides of 45°, from x = -halfWidth to halfWidth.</summary>
    private static void AddBank(TestWorld world, float z0, float z1, float height, float halfWidth)
    {
        Vector2[] profile = [new(z0 - height, 0f), new(z0, height), new(z1, height), new(z1 + height, 0f)];
        var vertices = new List<Vector3>();
        var indices = new List<int>();
        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            var n = vertices.Count;
            vertices.AddRange([a, b, c, d]);
            indices.AddRange([n, n + 1, n + 2, n, n + 2, n + 3]);
        }

        for (var i = 0; i + 1 < profile.Length; i++)
        {
            var (p, q) = (profile[i], profile[i + 1]);
            Quad(new(-halfWidth, p.Y, p.X), new(-halfWidth, q.Y, q.X), new(halfWidth, q.Y, q.X), new(halfWidth, p.Y, p.X));
        }

        foreach (var side in (float[])[-1f, 1f])
        {
            var c = Array.ConvertAll(profile, p => new Vector3(side * halfWidth, p.Y, p.X));
            if (side < 0f)
            {
                Quad(c[0], c[3], c[2], c[1]);
            }
            else
            {
                Quad(c[0], c[1], c[2], c[3]);
            }
        }

        world.World.AddStaticMesh(vertices.ToArray(), indices.ToArray());
        world.World.OptimizeBroadPhase();
    }

    [Fact]
    public void Path_InTheClear_IsStraight()
    {
        using var world = new TestWorld();
        var path = new CablePath();
        path.Update(world.World, new Vector3(0f, 1f, 0f), new Vector3(0f, 1f, 20f), 0.3f);
        Assert.Equal(0, path.BendCount);
        Assert.Equal(20f, path.Length, precision: 3);
    }

    [Fact]
    public void Path_OverABank_FollowsItsTop_AndStraightensOnceClear()
    {
        using var world = new TestWorld();
        AddBank(world, 8f, 12f, 3f, 6f);
        var path = new CablePath();
        var start = new Vector3(0f, 1f, 0f);
        var end = new Vector3(0f, 1f, 20f);
        path.Update(world.World, start, end, 0.3f);
        var expected = (2f * MathF.Sqrt(64f + 4f)) + 4f; // Up to each corner of the top, and along it.
        Assert.InRange(path.Length, expected - 0.05f, expected + 0.15f);
        Assert.InRange(path.BendCount, 2, 4);
        for (var i = 1; i <= path.BendCount; i++)
        {
            Assert.InRange(path.Point(i).Y, 2.95f, 3.1f);
        }

        // Moved aside, the bends slide along the corners to keep the path short.
        for (var i = 0; i < 240; i++)
        {
            path.Update(world.World, start + new Vector3(4f, 0f, 0f), end + new Vector3(4f, 0f, 0f), 0.3f);
        }

        Assert.All(Enumerable.Range(1, path.BendCount), i => Assert.InRange(path.Point(i).X, 3.7f, 4.3f));

        path.Update(world.World, start with { Y = 6f }, end with { Y = 6f }, 0.3f);
        Assert.Equal(0, path.BendCount);
    }

    [Fact]
    public void Path_BlockedByAPost_GoesAroundIt()
    {
        using var world = new TestWorld();
        AddBank(world, 10f, 10.3f, 8f, 0.3f); // Far shorter around than over.
        var path = new CablePath();
        path.Update(world.World, new Vector3(0.1f, 1f, 0f), new Vector3(0.1f, 1f, 24f), 0.3f);
        Assert.InRange(path.BendCount, 1, 4);
        Assert.InRange(path.Length, 24f, 24.5f);
        Assert.All(Enumerable.Range(1, path.BendCount), i => Assert.InRange(path.Point(i).Y, 0.5f, 1.5f));
    }

    [Fact]
    public void ReelIn_OverABank_PullsTheVehicleToItsTop()
    {
        using var world = new TestWorld();
        AddBank(world, 14f, 34f, 3f, 5f);
        var fleet = CreateFleet(world, "pickup_hd_coil_leaf");
        Run(fleet, 1f);
        var winch = fleet.Active.Winches[0];
        Assert.True(winch.Attach(Bollard(0f, 3.7f, 28f)));
        winch.Command = WinchCommand.ReelIn;
        var highest = 0f;
        var bent = false;
        Run(fleet, 90f, () =>
        {
            highest = MathF.Max(highest, winch.Tension);
            bent |= winch.Path.BendCount > 0;
        });
        Assert.True(bent);
        Assert.True(fleet.Active.Body.Position.Y > 2.5f, $"At {fleet.Active.Body.Position}, {winch.Tension / 1000f} kN, length {winch.Length}.");
        Assert.True(highest < winch.Definition.Pull * 1.1f, $"{highest} N");
    }

    [Fact]
    public void ReelIn_OnTheFlat_ShowsItsLoad_AndLaboursUnderTheHandbrake()
    {
        static (float Speed, float Load, float Least) Pull(bool handbrake)
        {
            using var world = new TestWorld();
            var fleet = CreateFleet(world, "pickup_hd_coil_leaf");
            Run(fleet, 1f);
            fleet.Active.HandbrakeEngaged = handbrake;
            var winch = fleet.Active.Winches[0];
            Assert.True(winch.Attach(Bollard(0f, 0.9f, 28f)));
            winch.Command = WinchCommand.ReelIn;
            Run(fleet, 6f);
            var start = fleet.Active.Body.Position.Z;
            var (load, least, steps) = (0f, float.MaxValue, 0);
            Run(fleet, 6f, () =>
            {
                load += winch.Load;
                least = MathF.Min(least, winch.Load);
                steps++;
            });
            return ((fleet.Active.Body.Position.Z - start) / 6f, load / steps, least);
        }

        var free = Pull(handbrake: false);
        var braked = Pull(handbrake: true);
        Assert.True(free.Least > 100f, $"{free}");
        Assert.True(braked.Load > 20f * free.Load, $"{braked} against {free}");
        Assert.InRange(braked.Speed, 0.1f, free.Speed * 0.6f);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Effort_BackingFlatOutAgainstAFixedPoint_IsFull(bool allWheels)
    {
        using var world = new TestWorld();
        var fleet = CreateFleet(world, "pickup_hd_coil_leaf");
        var pickup = fleet.Active;
        pickup.ToggleEngine();
        if (allWheels)
        {
            pickup.ToggleFourWheelDrive();
        }

        Run(fleet, 1f);
        var winch = pickup.Winches[0];
        Assert.True(winch.Attach(Bollard(0f, 0.7f, 10f)));
        pickup.Controls = new VehicleControls { Drive = -1f };
        Run(fleet, 6f);

        // The tires give up well before the winch does: it still shows as straining.
        Assert.True(winch.Load < winch.Definition.Pull * 0.8f, $"{winch.Load} N");
        Assert.True(winch.Effort > 0.95f, $"{winch.Effort}");
        pickup.Controls = default;
        Run(fleet, 3f);
        Assert.True(winch.Effort < 0.5f, $"{winch.Effort}");
    }

    [Fact]
    public void ReelIn_AMuchHeavierTruck_LaboursAndCrawls()
    {
        static (float Effort, float Speed) Reel(string towed)
        {
            using var world = new TestWorld();
            var fleet = CreateFleet(world, "pickup_hd_coil_leaf", towed);
            var other = fleet.Vehicles[1];
            fleet.Place(other, new Vector2(0f, 16f), Vector2.UnitY);
            fleet.Active.HandbrakeEngaged = true;
            other.HandbrakeEngaged = false;
            Run(fleet, 1f);
            var winch = fleet.Active.Winches[0];
            Assert.True(winch.Attach(WinchTarget.On(other, 1)));
            winch.Command = WinchCommand.ReelIn;
            Run(fleet, 7f);
            var start = other.Body.Position.Z;
            Run(fleet, 3f);
            return (winch.Effort, (start - other.Body.Position.Z) / 3f);
        }

        var heavy = Reel("military_10x10");
        var light = Reel("suv_compact");
        Assert.True(heavy.Effort > 0.5f, $"{heavy}");
        Assert.InRange(heavy.Speed, 0.02f, light.Speed * 0.5f);
        Assert.True(light.Effort < 0.15f, $"{light}");
    }

    [Fact]
    public void Towed_BehindAJerkyDriver_IsNotJolted()
    {
        using var world = new TestWorld();
        var fleet = CreateFleet(world, "truck_6x6", "suv_compact");
        var puller = fleet.Active;
        var towed = fleet.Vehicles[1];
        fleet.Place(towed, new Vector2(0f, -14f), Vector2.UnitY);
        towed.HandbrakeEngaged = false;
        puller.ToggleEngine();
        Run(fleet, 1f);
        Assert.True(puller.Winches[1].Attach(WinchTarget.On(towed, 0)));
        var time = 0f;
        var previous = 0f;
        var smoothed = 0f;
        var hardest = 0f;
        Run(fleet, 16f, () =>
        {
            time += TestWorld.Step;
            var phase = time % 4f;
            puller.Controls = new VehicleControls { Drive = phase < 2.6f ? 0.6f : phase < 3.2f ? -0.5f : 0f }; // Accelerates, brakes, coasts.
            var speed = towed.ForwardSpeed;
            smoothed += (((speed - previous) / TestWorld.Step) - smoothed) * 0.1f;
            previous = speed;
            hardest = MathF.Max(hardest, MathF.Abs(smoothed));
        });
        Assert.True(towed.Body.Position.Z > 0f);
        Assert.True(hardest < 6f, $"{hardest} m/s2");
    }

    [Fact]
    public void Towed_VehicleRests_OnceUnhooked()
    {
        using var world = new TestWorld();
        var fleet = CreateFleet(world, "truck_6x6", "suv_compact");
        var towed = fleet.Vehicles[1];
        fleet.Place(towed, new Vector2(4f, -16f), Vector2.UnitY);
        towed.HandbrakeEngaged = false;
        var winch = fleet.Active.Winches[1];
        Assert.True(winch.Attach(WinchTarget.On(towed, 0)));
        winch.Command = WinchCommand.ReelIn;
        Run(fleet, 5f);
        Assert.False(towed.AtRest);
        winch.Detach();
        Run(fleet, 15f);
        Assert.True(towed.AtRest);
        Assert.False(towed.Assist.Active);
    }

    [Fact]
    public void MovingAVehicleByHand_UnhooksItsCablesAndThoseOnIt()
    {
        using var world = new TestWorld();
        var fleet = CreateFleet(world, "truck_6x6", "pickup_ifs");
        var truck = fleet.Vehicles[0];
        var pickup = fleet.Vehicles[1];
        Assert.True(truck.Winches[0].Attach(WinchTarget.On(pickup, 2)));
        Assert.True(truck.Winches[1].Attach(Bollard(0f, 0.7f, -20f)));
        fleet.Recover(pickup);
        Assert.False(truck.Winches[0].Attached);
        Assert.True(truck.Winches[1].Attached);
        fleet.Reset(0);
        Assert.False(truck.Winches[1].Attached);
    }

    [Fact]
    public void Tick_TowingAndSelecting_AllocatesNothing()
    {
        using var world = new TestWorld();
        var fleet = CreateFleet(world, "truck_6x6", "suv_compact");
        var towed = fleet.Vehicles[1];
        fleet.Place(towed, new Vector2(4f, -25f), Vector2.UnitY);
        towed.HandbrakeEngaged = false;
        var winch = fleet.Active.Winches[1];
        Assert.True(winch.Attach(WinchTarget.On(towed, 0)));
        winch.Command = WinchCommand.ReelIn;
        var anchors = Enumerable.Range(0, 300).Select(i => new AnchorPoint((AnchorKind)(i % 4), new Vector3((i % 20) - 10f, 0.5f, -5f - (i / 20)), 0.3f)).ToArray();
        var selector = new AnchorSelector();
        var cable = new Vector3[CableShape.MaxPoints];
        Run(fleet, 2f);
        selector.Update(fleet.Active.Winches[0], fleet.Vehicles, anchors);
        Allocations.AssertNone(() =>
        {
            for (var i = 0; i < 60; i++)
            {
                fleet.Tick(TestWorld.Step);
                selector.Update(winch, fleet.Vehicles, anchors);
                CableShape.Sample(winch.Path, winch.Position(), winch.Target.Position(0.5f), 1f, 0.01f, world.World, cable);
            }
        });
    }

    [Fact]
    public void CableShape_Loose_StopsOnTheGround_Taut_IsStraight()
    {
        using var world = new TestWorld();
        var points = new Vector3[CableShape.MaxPoints];
        var path = new CablePath();
        var a = new Vector3(0f, 1f, 0f);
        var b = new Vector3(0f, 1f, 20f);
        path.Update(world.World, a, b, 0.3f);
        var count = CableShape.Sample(path, a, b, 3f, 0.01f, world.World, points);
        Assert.Equal(a, points[0]);
        Assert.Equal(b, points[count - 1]);
        Assert.Equal(0.01f, points[count / 2].Y, precision: 3);
        Assert.Equal(2, CableShape.Sample(path, a, b, 0f, 0.01f, world.World, points));
        Assert.Equal(b, points[1]);
    }

    /// <summary>Reeled in up to its ring, the game used to crash on a cable of one point.</summary>
    [Fact]
    public void CableShape_ReeledInToItsEnd_IsNotDrawn()
    {
        using var world = new TestWorld();
        var points = new Vector3[CableShape.MaxPoints];
        var path = new CablePath();
        var a = new Vector3(0f, 1f, 0f);
        path.Update(world.World, a, a + new Vector3(0f, 0f, 0.4f), 0.3f);
        foreach (var apart in new[] { 0f, 0.002f, 0.009f, 0.02f, 0.1f })
        {
            foreach (var slack in new[] { 0f, 0.5f, 3f })
            {
                var count = CableShape.Sample(path, a, a + new Vector3(0f, 0f, apart), slack, 0.01f, world.World, points);
                Assert.True(apart < 0.01f ? count == 0 : count >= 2, $"{apart} m apart, {slack} m slack: {count} points");
            }
        }
    }

    /// <summary>Hanging over the gap between two banks, it neither goes through them nor jumps while its end moves.</summary>
    [Fact]
    public void CableShape_Loose_StaysOutOfObstacles_AndMovesSmoothly()
    {
        using var world = new TestWorld();
        AddBank(world, 4f, 14f, 2f, 5f);
        AddBank(world, 20f, 30f, 3f, 5f);
        var path = new CablePath();
        var points = new Vector3[CableShape.MaxPoints];
        var (previous, before) = (new Vector3[CableShape.MaxPoints], 0);
        var (deepest, jump, worst) = (0f, 0f, 0f);
        for (var step = 0; step < 600; step++)
        {
            var a = new Vector3(0f, 2.8f, 7f + (step * 0.01f));
            var b = new Vector3(0.5f, 3.8f, 26f);
            path.Update(world.World, a, b, 0.3f);
            var count = CableShape.Sample(path, a, b, 2.5f, 0.02f, world.World, points);
            for (var i = 0; i + 1 < count; i++)
            {
                for (var t = 0f; t < 1f; t += 0.25f)
                {
                    var p = Vector3.Lerp(points[i], points[i + 1], t);
                    var above = 5f * world.World.CastDistanceStatic(p + new Vector3(0f, 5f, 0f), new Vector3(0f, -5f, 0f));
                    deepest = MathF.Max(deepest, 5f - above);
                    if (before > 0 && Off(p, previous.AsSpan(0, before)) is var off && off > jump)
                    {
                        (jump, worst) = (off, a.Z);
                    }
                }
            }

            points.CopyTo(previous, 0);
            before = count;
        }

        Assert.True(deepest < 0.03f, $"{deepest} m inside");
        Assert.True(jump < 0.04f, $"{jump} m in a step, end at {worst}");

        static float Off(Vector3 p, ReadOnlySpan<Vector3> line)
        {
            var least = float.MaxValue;
            for (var i = 0; i + 1 < line.Length; i++)
            {
                var span = line[i + 1] - line[i];
                var t = Math.Clamp(Vector3.Dot(p - line[i], span) / MathF.Max(span.LengthSquared(), 1e-9f), 0f, 1f);
                least = MathF.Min(least, Vector3.Distance(p, line[i] + (span * t)));
            }

            return least;
        }
    }

    /// <summary>The towed vehicle's own winch is hooked to the one that drives off: it steers and brakes after it all the same.</summary>
    [Theory]
    [InlineData("pickup_hd_coil_leaf", 0, 1f)] // By its front.
    [InlineData("truck_6x6", 1, -1f)] // By its tail, backing up.
    public void Towed_ByItsOwnWinch_FollowsTheTractor_ThenBrakesOnceUnhooked(string id, int winchIndex, float heading)
    {
        using var world = new TestWorld();
        var fleet = CreateFleet(world, "military_10x10", id);
        var tractor = fleet.Active;
        var towed = fleet.Vehicles[1];
        fleet.Place(towed, new Vector2(0f, -16f), new Vector2(0f, heading));
        var points = tractor.Definition.TowPoints;
        var winch = towed.Winches[winchIndex];
        var straightest = 1f;
        Assert.True(winch.Attach(WinchTarget.On(tractor, Array.FindIndex(points, p => p.Side == VehicleSide.Rear))));
        towed.HandbrakeEngaged = false;
        tractor.ToggleEngine();
        Run(fleet, 1f);
        var time = 0f;
        var braked = 0f;
        Run(fleet, 14f, () =>
        {
            time += TestWorld.Step;
            tractor.Controls = new VehicleControls { Drive = time < 9f ? 0.5f : time < 10.5f ? -0.3f : 0f, Steer = time is > 3f and < 9f ? 0.5f : 0f };
            braked = MathF.Max(braked, towed.Assist.Brake);
            if (time is > 3f and < 9f)
            {
                var cable = Vector3.Normalize(winch.Path.FromDirection with { Y = 0f });
                straightest = MathF.Min(straightest, Vector3.Dot(winch.Outward(), cable));
            }
        });
        Assert.True(towed.Assist.Active);
        Assert.True(braked > 0.01f, $"{braked}");
        Assert.True(towed.Body.Position.Z > -10f, $"{towed.Body.Position}");

        Assert.True(straightest > 0.7f, $"Turned away from the cable: {straightest}");
        Assert.False(towed.HandbrakeEngaged);
        winch.Detach();
        Run(fleet, 3f);
        Assert.True(towed.HandbrakeEngaged);
        Assert.False(tractor.HandbrakeEngaged);
        Assert.True(MathF.Abs(towed.ForwardSpeed) < 0.05f, $"{towed.ForwardSpeed}");
    }
}
