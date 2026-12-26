using System.Numerics;
using Slowtrip.Sim.Cargo;
using Slowtrip.Sim.Courses;
using Slowtrip.Sim.Interactables;
using Slowtrip.Sim.Terrain;
using Xunit;

namespace Slowtrip.Sim.Tests;

public class CargoTests
{
    private readonly CargoHold _hold = new(1200, 800); // A pickup's, about.
    private readonly CargoSite _depot = new(CargoSiteDefinition.Depot);
    private readonly CargoSite _camp = new(CargoSiteDefinition.Camp);
    private readonly CargoExchange _exchange = new();

    [Fact]
    public void VehicleAndTrailer_AreSeparateContainers()
    {
        var trailer = new CargoHold(5000, 3000);
        var site = _depot;
        _exchange.Open(_hold, trailer, site);
        Assert.True(_exchange.HasChoice);
        Assert.Equal(0, _exchange.Selected);
        _exchange.SetOnBoard(CargoKind.Tent, 1);

        _exchange.Select(1);
        Assert.Same(trailer, _exchange.Hold);
        _exchange.SetOnBoard(CargoKind.Tent, 3);
        Assert.Equal((1, 3), (_hold.Contents[CargoKind.Tent], trailer.Contents[CargoKind.Tent]));

        _exchange.DropAll(); // Of the one selected only.
        Assert.Equal((1, 0), (_hold.Contents[CargoKind.Tent], trailer.Contents[CargoKind.Tent]));

        _exchange.SetOnBoard(CargoKind.Tent, 2);
        _exchange.Cancel(); // Both.
        Assert.Equal((0, 0), (_hold.Contents[CargoKind.Tent], trailer.Contents[CargoKind.Tent]));
    }

    [Fact]
    public void TheExchange_OpensOnTheContainer_WithADelivery()
    {
        var trailer = new CargoHold(5000, 3000);
        trailer.Contents[CargoKind.FoodCrate] = 2;
        _exchange.Open(_hold, trailer, _camp);
        Assert.Equal(1, _exchange.Selected);

        _exchange.Open(_hold, null, _camp); // A trailer without storage.
        Assert.False(_exchange.HasChoice);
        _exchange.Select(1);
        Assert.Same(_hold, _exchange.Hold);
    }

    [Fact]
    public void Catalog_DescribesEveryKind()
    {
        Assert.Equal(Enum.GetValues<CargoKind>().Length, CargoCatalog.Count);
        foreach (var kind in Enum.GetValues<CargoKind>())
        {
            Assert.True(CargoCatalog.Of(kind) is { Volume: > 0, Weight: > 0 });
        }
    }

    [Fact]
    public void Stock_AddsUpVolumeAndWeight()
    {
        var stock = new CargoStock { [CargoKind.FoodCrate] = 3, [CargoKind.WaterCan] = 2 };
        Assert.Equal((5, 230, 117), (stock.Units, stock.Volume, stock.Weight));
        stock[CargoKind.FoodCrate] = 1;
        Assert.Equal((3, 110, 67), (stock.Units, stock.Volume, stock.Weight));
        Assert.Throws<ArgumentOutOfRangeException>(() => stock[CargoKind.Tent] = -1);
        stock.Clear();
        Assert.Equal((0, 0, 0), (stock.Units, stock.Volume, stock.Weight));
    }

    /// <summary>Dense goods stop at the weight, light ones at the volume.</summary>
    [Fact]
    public void Loading_StopsAtTheFirstLimitReached()
    {
        _exchange.Open(_hold, _depot);
        _exchange.SetOnBoard(CargoKind.SpareParts, 1000);
        Assert.Equal(17, _hold.Contents[CargoKind.SpareParts]); // 765 of 800 kg, 680 of 1200 L.
        _exchange.SetOnBoard(CargoKind.SpareParts, 0);
        _exchange.SetOnBoard(CargoKind.Bedding, 1000);
        Assert.Equal(24, _hold.Contents[CargoKind.Bedding]); // 1200 L, 96 kg.
        Assert.Equal(0, _exchange.Most(CargoKind.WaterCan));
        Assert.Equal(24, _exchange.Most(CargoKind.Bedding));
        Assert.Equal(0, _exchange.Most(CargoKind.SupplyPallet)); // Never fits.
        Assert.True(_hold.VolumeFull);
        Assert.False(_hold.WeightFull);
        Assert.Equal(1f, _hold.Level);
    }

    /// <summary>A stock with a number runs out; one without never does, nor grows.</summary>
    [Fact]
    public void Stocks_AreLimitedOrNot()
    {
        var site = new CargoSite(new CargoSiteDefinition([(CargoKind.Tent, 3), (CargoKind.Bedding, CargoSiteDefinition.Unlimited)], []));
        _exchange.Open(_hold, site);
        _exchange.SetOnBoard(CargoKind.Tent, 10);
        Assert.Equal((3, 0), (_hold.Contents[CargoKind.Tent], site.Stock[CargoKind.Tent]));
        _exchange.SetOnBoard(CargoKind.Tent, 1);
        Assert.Equal((1, 2), (_hold.Contents[CargoKind.Tent], site.Stock[CargoKind.Tent]));
        _exchange.SetOnBoard(CargoKind.Bedding, 10);
        _exchange.SetOnBoard(CargoKind.Bedding, 4);
        Assert.Equal((4, 0), (_hold.Contents[CargoKind.Bedding], site.Stock[CargoKind.Bedding]));
        Assert.True(site.IsUnlimited(CargoKind.Bedding));
        Assert.False(site.IsUnlimited(CargoKind.Tent));
    }

    [Fact]
    public void Cancel_PutsEverythingBack()
    {
        _hold.Contents[CargoKind.FoodCrate] = 4;
        _exchange.Open(_hold, _camp);
        Assert.True(_exchange.HasDelivery);
        _exchange.SetOnBoard(CargoKind.FoodCrate, 1);
        _exchange.SetOnBoard(CargoKind.RockSamples, 2);
        Assert.Equal((1, 3), (_hold.Contents[CargoKind.FoodCrate], _camp.Stock[CargoKind.FoodCrate]));
        _exchange.Cancel();
        Assert.False(_exchange.IsOpen);
        Assert.Equal((4, 0), (_hold.Contents[CargoKind.FoodCrate], _hold.Contents[CargoKind.RockSamples]));
        Assert.Equal(0, _camp.Stock.Units);
    }

    /// <summary>At the camp, one click drops what it takes and leaves the rest. The exchange remembers what was where.</summary>
    [Fact]
    public void DropAll_LeavesWhatTheSiteRefuses()
    {
        _hold.Contents[CargoKind.SpareParts] = 2;
        _exchange.Open(_hold, _camp);
        Assert.False(_exchange.HasDelivery);
        _hold.Contents[CargoKind.Tent] = 3;
        _exchange.Open(_hold, _camp);
        _exchange.DropAll();
        Assert.Equal((2, 0, 3), (_hold.Contents[CargoKind.SpareParts], _hold.Contents[CargoKind.Tent], _camp.Stock[CargoKind.Tent]));
        Assert.True(_exchange.WasOnBoard(CargoKind.Tent) && _exchange.WasAtSite(CargoKind.Tent));
        Assert.False(_exchange.WasAtSite(CargoKind.SpareParts));

        // Deliveries: less what is taken back, and without the site's own goods.
        var tent = CargoCatalog.Of(CargoKind.Tent);
        Assert.Equal((3 * tent.Volume, 3 * tent.Weight), _camp.Delivered);
        _exchange.SetOnBoard(CargoKind.Tent, 1);
        _exchange.SetOnBoard(CargoKind.RockSamples, 1);
        _exchange.SetOnBoard(CargoKind.RockSamples, 0);
        Assert.Equal((2 * tent.Volume, 2 * tent.Weight), _camp.Delivered);
        _camp.Reset();
        Assert.Equal((0, 0), _camp.Delivered);
    }

    [Fact]
    public void Site_ResetsToItsOwnGoods()
    {
        _camp.Stock[CargoKind.Tent] = 5;
        _camp.Reset();
        Assert.Equal(0, _camp.Stock[CargoKind.Tent]);
        Assert.True(_camp.Available(CargoKind.RockSamples) > 0);
        Assert.True(_camp.Accepts(CargoKind.RockSamples));
        Assert.False(_camp.Wants(CargoKind.RockSamples));
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(0.3f)]
    [InlineData(0.75f)]
    [InlineData(1f)]
    public void FillTo_ReachesTheLevel_InVolumeAndWeight(float level)
    {
        _hold.FillTo(level);
        Assert.InRange(_hold.VolumeShare, level - 0.07f, level + 1e-3f);
        Assert.InRange(_hold.WeightShare, level - 0.07f, level + 1e-3f);
    }

    [Fact]
    public void Exchange_AllocatesNothing()
    {
        Exchange(); // Warm.
        var before = GC.GetAllocatedBytesForCurrentThread();
        Exchange();
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);

        void Exchange()
        {
            _exchange.Open(_hold, _depot);
            _exchange.SetOnBoard(CargoKind.FoodCrate, 1000);
            _exchange.DropAll();
            _exchange.Cancel();
        }
    }

    [Theory]
    [InlineData(InteractableKind.SupplyDepot)]
    [InlineData(InteractableKind.BaseCamp)]
    public void SiteBoxes_StandClearOfTheBay(InteractableKind kind)
    {
        foreach (var box in InteractableShape.Boxes(kind))
        {
            var bottom = box.Center.Y - box.HalfExtents.Y;
            var held = MathF.Abs(bottom) < 1e-4f;
            foreach (var other in InteractableShape.Boxes(kind))
            {
                held |= MathF.Abs(other.Center.Y + other.HalfExtents.Y - bottom) < 1e-4f;
            }

            Assert.True(held, $"Box at {box.Center} floats.");
            Assert.True(box.Center.Z - box.HalfExtents.Z > -CargoBay.Near + 0.5f);
        }
    }

    /// <summary>A 2 m wide vehicle parked anywhere along the middle of the bay is reached.</summary>
    [Fact]
    public void Reach_CoversTheBay() =>
        Assert.True(new Vector2(CargoBay.HalfLength - 2f, CargoBay.Middle - 1f).Length() < CargoBay.Reach);

    /// <summary>Where the game puts it, on the Lab map: one bend, and nothing else around.</summary>
    [Fact]
    public void Route_OnTheLab_CrossesNoStation()
    {
        var spawn = new SpawnZone(TerrainSettings.Lab.SpawnCenter, new Vector2(29f, 18f));
        var course = LabCourse.Build(spawn, TerrainSettings.LabGroundHeight);
        var start = spawn.Center + SupplyRoute.LabOffset;
        var route = new SupplyRoute(new Vector3(start.X, 0f, start.Y), -Vector2.UnitX);
        Assert.Single(route.Road.Segments, s => s.Radius > 0f);
        foreach (var point in route.Road.Points)
        {
            AssertClear(point, SupplyRoute.RoadHalfWidth + 2f);
        }

        foreach (var site in (Interactable[])[route.Depot, route.Camp])
        {
            AssertClear(new Vector2(site.Position.X, site.Position.Z), 14f);
        }

        // Clear of the fuel station's tank too, 70 m to the right of the spawn.
        Assert.True(route.Depot.Position.X + CargoBay.HalfLength < spawn.Center.X - 70f - FuelStation.TankCenter.Z - FuelStation.TankRadius);

        void AssertClear(Vector2 center, float radius)
        {
            for (var a = 0; a < 16; a++)
            {
                var (sin, cos) = MathF.SinCos(MathF.Tau * a / 16f);
                Assert.Equal(-1, course.Locate(center + (new Vector2(cos, sin) * radius)));
            }
        }
    }

    [Fact]
    public void Tank_TakesItsLiquidOnly_AndOtherHoldsRefuseIt()
    {
        var tank = new CargoHold(38000, 24000, CargoKind.Fuel);
        Assert.Equal(0, tank.Room(CargoKind.WaterCan));
        Assert.Equal(285, tank.Room(CargoKind.Fuel)); // 24 t before 38 000 L.
        Assert.Equal(0, _hold.Room(CargoKind.Fuel));
        tank.FillTo(1f);
        Assert.Equal((285, 285), (tank.Contents.Units, tank.Contents[CargoKind.Fuel]));
        Assert.True(tank.WeightFull);
        Assert.False(tank.VolumeFull);
    }
}
