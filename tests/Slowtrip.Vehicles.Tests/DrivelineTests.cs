using System.Numerics;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Simulation;
using Xunit;

namespace Slowtrip.Vehicles.Tests;

/// <summary>Driveline solver on its own, then each driver option's effect on a driven vehicle.</summary>
public class DrivelineTests
{
    private const float Dt = 1f / 120f;
    private const float DriveTorque = 4000f;
    private const float RootInertia = 60f; // Engine inertia reflected through a low gear.

    private static WheelSpin Ground => new() { Inertia = 2.2f, Radius = 0.4f, Stiffness = 20000f, Limit = 20000f };

    private static WheelSpin Air => new() { Inertia = 2.2f, Radius = 1f };

    // Solver.

    [Fact]
    public void OpenAxle_OneWheelInTheAir_StopsPushing()
    {
        Span<WheelSpin> wheels = [Ground, Ground, Air, Ground];
        Span<float> omega = stackalloc float[4];
        Span<float> torque = stackalloc float[4];
        Driveline.Solve(wheels, [false, true], lockAxles: false, lockCentre: false, DriveTorque, RootInertia, 0f, Dt, omega, torque);

        Assert.Equal(torque[2], torque[3]);
        Assert.True(torque[3] < 0.1f * DriveTorque, $"Grounded wheel takes {torque[3]:F0} N·m.");
        Assert.Equal(0f, torque[0]);
    }

    [Fact]
    public void LockedAxle_OneWheelInTheAir_GivesTheGroundedWheelTheTorque()
    {
        Span<WheelSpin> wheels = [Ground, Ground, Air, Ground];
        Span<float> omega = stackalloc float[4];
        Span<float> torque = stackalloc float[4];
        Driveline.Solve(wheels, [false, true], lockAxles: true, lockCentre: true, DriveTorque, RootInertia, 0f, Dt, omega, torque);

        Assert.Equal(omega[2], omega[3]);
        Assert.True(torque[3] > 10f * torque[2], $"Grounded {torque[3]:F0}, hanging {torque[2]:F0} N·m.");
    }

    [Fact]
    public void LockedAxle_TorquePastTheGrip_HoldsTheSlipForceAtTheLimit()
    {
        Span<WheelSpin> wheels = [Ground, Ground, Ground, Ground];
        Span<float> omega = stackalloc float[4];
        Span<float> torque = stackalloc float[4];
        Driveline.Solve(wheels, [false, true], lockAxles: true, lockCentre: false, 100000f, 0f, 0f, Dt, omega, torque);

        Assert.True(wheels[2].Saturated && wheels[3].Saturated);
        Assert.Equal(wheels[2].Limit, wheels[2].Force(omega[2]));
    }

    [Fact]
    public void LockedCentre_EqualGrip_SharesEvenly()
    {
        Span<WheelSpin> wheels = [Ground, Ground, Ground, Ground];
        Span<float> omega = stackalloc float[4];
        Span<float> torque = stackalloc float[4];
        Driveline.Solve(wheels, [true, true], lockAxles: false, lockCentre: true, DriveTorque, RootInertia, 0f, Dt, omega, torque);

        Assert.Equal(torque[0] + torque[1], torque[2] + torque[3], tolerance: 1f);
    }

    [Fact]
    public void LockedCentre_AxleWithAWheelInTheAir_PassesItsShareToTheOtherAxle()
    {
        Span<WheelSpin> wheels = [Air, Ground, Ground, Ground];
        Span<float> omega = stackalloc float[4];
        Span<float> torque = stackalloc float[4];
        Driveline.Solve(wheels, [true, true], lockAxles: false, lockCentre: true, DriveTorque, RootInertia, 0f, Dt, omega, torque);

        var front = torque[0] + torque[1];
        var rear = torque[2] + torque[3];
        Assert.True(rear > 5f * front, $"Front {front:F0}, rear {rear:F0} N·m.");
        Assert.Equal(omega[0] + omega[1], omega[2] + omega[3], tolerance: 1e-3f);
    }

    // Vehicle: four-wheel drive and lockers, the rear-right wheel over a bottomless hole. Some
    // vehicles stay on three wheels; the others rock onto their diagonal and lift the front-left wheel
    // too (cross-axle). On the solid-axle HDs the drive torque twists it back down, light: an open
    // front diff then gets twice that wheel's grip, enough to crawl out, so only pickup_ifs stays a
    // true cross-axle under power.

    public static TheoryData<string> StaysOnThreeWheels => ["pickup_hd_ifs_leaf"];

    public static TheoryData<string> RocksOntoItsDiagonal => ["pickup_ifs"];

    [Theory]
    [MemberData(nameof(StaysOnThreeWheels))]
    public void OneWheelHanging_OpenDiffsStayStuck_LockerOrFourWheelDriveDrivesOut(string id)
    {
        var definition = TestWorld.Load(id);
        GroundHole[] holes = [TestWorld.HoleUnder(definition, 1, 1)];

        var stuck = Climb(definition, holes, 0f, fourWheelDrive: false, locked: false, hanging: [3]);
        var locker = Climb(definition, holes, 0f, fourWheelDrive: false, locked: true, hanging: [3]);
        var fourWd = Climb(definition, holes, 0f, fourWheelDrive: true, locked: false, hanging: [3]);

        Assert.True(stuck < 0.3f, $"Open diffs moved {stuck:F2} m.");
        Assert.True(locker > 1.5f, $"Rear locker moved {locker:F2} m.");
        Assert.True(fourWd > 1.5f, $"4WD moved {fourWd:F2} m.");
    }

    [Theory]
    [MemberData(nameof(RocksOntoItsDiagonal))]
    public void CrossAxle_OpenDiffsStayStuckEvenIn4WD_LockersDriveOut(string id)
    {
        var definition = TestWorld.Load(id);
        GroundHole[] holes = [TestWorld.HoleUnder(definition, 1, 1)];

        var rear = Climb(definition, holes, 0f, fourWheelDrive: false, locked: false, hanging: [0, 3]);
        var fourWd = Climb(definition, holes, 0f, fourWheelDrive: true, locked: false, hanging: [0, 3]);
        var locked = Climb(definition, holes, 0f, fourWheelDrive: true, locked: true, hanging: [0, 3]);

        Assert.True(rear < 0.3f, $"2WD moved {rear:F2} m.");
        Assert.True(fourWd < 0.3f, $"4WD, open diffs, moved {fourWd:F2} m.");
        Assert.True(locked > 1.5f, $"4WD and lockers moved {locked:F2} m.");
    }

    [Theory]
    [MemberData(nameof(VehicleDynamicsTests.OffRoaders), MemberType = typeof(VehicleDynamicsTests))]
    public void SteepSlope_RearDriveSpins_FourWheelDriveClimbs(string id)
    {
        var definition = TestWorld.Load(id);

        var rear = Climb(definition, [], SteepSlope, fourWheelDrive: false, locked: false, seconds: 6f);
        var fourWd = Climb(definition, [], SteepSlope, fourWheelDrive: true, locked: false, seconds: 6f);

        // The trucks' rear axles carry more than half their weight: there, all-wheel drive only climbs better.
        Assert.True(definition.Axles.Length > 2 ? rear < 0.9f * fourWd : rear < 1f, $"2WD climbed {rear:F2} m, 4WD {fourWd:F2} m.");
        Assert.True(fourWd > 4f, $"4WD climbed {fourWd:F2} m.");
    }

    private const float SteepSlope = 30f;

    // Vehicle: low range.

    [Theory]
    [MemberData(nameof(VehicleDynamicsTests.OffRoaders), MemberType = typeof(VehicleDynamicsTests))]
    public void LowRange_WeakEngineOnASlope_ClimbsWhereHighRangeStalls(string id)
    {
        var loaded = TestWorld.Load(id);
        var weak = loaded with { Powertrain = loaded.Powertrain with { MaxTorque = loaded.Powertrain.MaxTorque * (loaded.Axles.Length > 2 ? WeakTruckEngine : WeakEngine) } };

        var high = Climb(weak, [], 20f, fourWheelDrive: true, locked: false, seconds: 6f);
        var low = Climb(weak, [], 20f, fourWheelDrive: true, locked: false, lowRange: true, seconds: 6f);

        Assert.True(high < (loaded.Axles.Length > 2 ? 0.5f * low : 1f), $"High range climbed {high:F2} m, low {low:F2} m.");
        Assert.True(low > 2f, $"Low range climbed {low:F2} m.");
    }

    private const float WeakEngine = 0.2f;
    private const float WeakTruckEngine = 0.42f; // Less torque for their weight to begin with.

    [Theory]
    [MemberData(nameof(VehicleDynamicsTests.OffRoaders), MemberType = typeof(VehicleDynamicsTests))]
    public void LowRange_FullThrottle_TopsOutSlowInItsTopGear(string id)
    {
        var definition = TestWorld.Load(id);
        using var world = new TestWorld();
        var vehicle = StartOff(world, definition);
        vehicle.ToggleLowRange();
        vehicle.Controls = new VehicleControls { Drive = 1f };
        world.Run(vehicle, 10f);

        var maxGear = definition.Driveline.LowRangeMaxGear;
        var ratio = definition.Powertrain.Gears[maxGear - 1] * definition.Powertrain.FinalDrive * definition.Driveline.LowRangeRatio;
        var limit = definition.Powertrain.MaxRpm * 2f * MathF.PI / 60f / ratio * definition.Axles[^1].Wheel.Radius;
        Assert.True(vehicle.LowRange);
        Assert.Equal(maxGear, vehicle.Gear);
        Assert.InRange(vehicle.ForwardSpeed, 0.6f * limit, 1.05f * limit);
    }

    [Theory]
    [MemberData(nameof(VehicleDynamicsTests.OffRoaders), MemberType = typeof(VehicleDynamicsTests))]
    public void LowRange_AskedAtSpeedUnderThrottle_EasesDownOnceAndEngagesWithoutJolt(string id)
    {
        using var world = new TestWorld();
        var vehicle = StartOff(world, TestWorld.Load(id));
        vehicle.Controls = new VehicleControls { Drive = 1f };
        world.Run(vehicle, 10f);
        var before = vehicle.ForwardSpeed;
        world.Run(vehicle, TestWorld.Step);
        var previousDecel = (before - vehicle.ForwardSpeed) / TestWorld.Step; // Negative: still accelerating.
        vehicle.ToggleLowRange();
        var engage = vehicle.LowRangeEngageSpeed;
        Assert.True(vehicle.ForwardSpeed > 1.5f * engage, $"{vehicle.ForwardSpeed:F1} m/s, engages at {engage:F1}: not a slow-down case.");

        // Throttle held all along. While pending: the speed barely rises (under 1 km/h) while the
        // throttle ramps off, softly rather than at once, then only goes down, gently, without jerk.
        var asked = vehicle.ForwardSpeed;
        var previous = asked;
        var falling = false;
        var maxDecel = 0f;
        var maxJerk = 0f;
        var jerkAt = 0f;
        var seconds = 0f;
        while (vehicle.LowRangePending)
        {
            Assert.True(seconds < 30f, $"Still pending at {vehicle.ForwardSpeed:F1} m/s.");
            world.Run(vehicle, TestWorld.Step);
            seconds += TestWorld.Step;
            var decel = (previous - vehicle.ForwardSpeed) / TestWorld.Step;
            Assert.True(vehicle.ForwardSpeed < asked + 0.3f, $"Rose to {vehicle.ForwardSpeed:F2} m/s from {asked:F2}.");
            falling |= vehicle.ForwardSpeed < previous - 1e-3f;
            Assert.False(falling && vehicle.ForwardSpeed > previous + 1e-3f, $"Sped up again at {seconds:F2} s.");
            maxDecel = MathF.Max(maxDecel, decel);
            var jerk = MathF.Abs(decel - previousDecel) / TestWorld.Step;
            if (jerk > maxJerk)
            {
                maxJerk = jerk;
                jerkAt = seconds;
            }

            previous = vehicle.ForwardSpeed;
            previousDecel = decel;
        }

        var engaged = vehicle.ForwardSpeed;
        Assert.InRange(engaged, 0.95f * engage, engage);
        Assert.True(maxDecel < 3f, $"Peak deceleration {maxDecel:F2} m/s².");
        Assert.True(maxJerk < 25f, $"Peak jerk {maxJerk:F1} m/s³ at {jerkAt:F2} s of {seconds:F2}.");

        // Engaged in its top gear: no dip, no relaunch, while the ease fades out.
        var min = engaged;
        var max = engaged;
        for (var t = 0f; t < 3f; t += TestWorld.Step)
        {
            world.Run(vehicle, TestWorld.Step);
            min = MathF.Min(min, vehicle.ForwardSpeed);
            max = MathF.Max(max, vehicle.ForwardSpeed);
        }

        Assert.True(vehicle.LowRange);
        Assert.True(min > 0.87f * engaged && max < 1.12f * engaged, $"Engaged at {engaged:F2}, then {min:F2} to {max:F2} m/s.");
    }

    [Fact]
    public void LowRange_AskedSlowEnough_EngagesAtOnce()
    {
        using var world = new TestWorld();
        var vehicle = StartOff(world, TestWorld.Load("pickup_ifs"));
        vehicle.Controls = new VehicleControls { Drive = 0.3f };
        world.Run(vehicle, 1.5f);
        Assert.InRange(vehicle.ForwardSpeed, 0.5f, vehicle.LowRangeEngageSpeed);
        vehicle.ToggleLowRange();
        world.Run(vehicle, TestWorld.Step);

        Assert.True(vehicle.LowRange);
    }

    [Fact]
    public void LowRange_Released_GoesBackToHighRangeAtOnce()
    {
        using var world = new TestWorld();
        var vehicle = StartOff(world, TestWorld.Load("pickup_ifs"));
        vehicle.ToggleLowRange();
        vehicle.Controls = new VehicleControls { Drive = 1f };
        world.Run(vehicle, 6f);
        vehicle.ToggleLowRange();
        world.Run(vehicle, Dt);

        Assert.False(vehicle.LowRange || vehicle.LowRangePending);
    }

    // Common.

    [Fact]
    public void Options_NotFitted_CannotBeEngaged()
    {
        using var world = new TestWorld();
        var vehicle = world.Spawn(TestWorld.Load("pickup_ifs") with { Driveline = new DrivelineDefinition() });
        vehicle.ToggleFourWheelDrive();
        vehicle.ToggleDiffLock();
        vehicle.ToggleLowRange();

        Assert.False(vehicle.FourWheelDrive || vehicle.DiffLocked || vehicle.LowRangeRequested);
    }

    [Theory]
    [MemberData(nameof(VehicleDynamicsTests.OffRoaders), MemberType = typeof(VehicleDynamicsTests))]
    public void AllOptions_FullThrottle_DrivesAndStaysUprightWithoutAllocating(string id)
    {
        using var world = new TestWorld();
        var vehicle = StartOff(world, TestWorld.Load(id));
        vehicle.ToggleFourWheelDrive();
        vehicle.ToggleDiffLock();
        vehicle.ToggleLowRange();
        vehicle.Controls = new VehicleControls { Drive = 1f, Steer = 0.3f };
        world.Run(vehicle, 1f);

        var before = GC.GetAllocatedBytesForCurrentThread();
        world.Run(vehicle, 4f);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.True(vehicle.LowRange && vehicle.FourWheelDrive && vehicle.DiffLocked);
        Assert.True(vehicle.ForwardSpeed > 1f, $"{vehicle.ForwardSpeed:F2} m/s.");
        Assert.True(Vector3.Transform(Vector3.UnitY, vehicle.Body.Rotation).Y > 0.95f);
    }

    /// <summary>
    /// Settles (checking that exactly the <paramref name="hanging"/> wheels are off the ground, when
    /// given), sets the options, then full throttle for <paramref name="seconds"/>; returns the distance gained forward.
    /// </summary>
    private static float Climb(
        VehicleDefinition definition, ReadOnlySpan<GroundHole> holes, float slope, bool fourWheelDrive, bool locked, bool lowRange = false, int[]? hanging = null, float seconds = 3.5f)
    {
        using var world = new TestWorld(slope, holes);
        var vehicle = world.Spawn(definition);
        world.Run(vehicle, 1.5f);
        if (hanging != null)
        {
            for (var i = 0; i < vehicle.Wheels.Length; i++)
            {
                Assert.Equal(!hanging.Contains(i), vehicle.Wheels[i].InContact);
            }
        }

        var start = TestWorld.Progress(vehicle);
        if (fourWheelDrive)
        {
            vehicle.ToggleFourWheelDrive();
        }

        if (locked)
        {
            vehicle.ToggleDiffLock();
        }

        if (lowRange)
        {
            vehicle.ToggleLowRange();
        }

        vehicle.ToggleEngine();
        vehicle.ToggleHandbrake();
        vehicle.Controls = new VehicleControls { Drive = 1f };
        world.Run(vehicle, seconds);
        return TestWorld.Progress(vehicle) - start;
    }

    /// <summary>Spawned on flat ground, settled, engine running, handbrake off.</summary>
    private static Vehicle StartOff(TestWorld world, VehicleDefinition definition)
    {
        var vehicle = world.Spawn(definition);
        world.Run(vehicle, 1f);
        vehicle.ToggleEngine();
        vehicle.ToggleHandbrake();
        return vehicle;
    }
}
