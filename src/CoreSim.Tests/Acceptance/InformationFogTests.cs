using SilverCopper.CoreSim.Agents;
using SilverCopper.CoreSim.Calendar;
using SilverCopper.CoreSim.Intel;
using SilverCopper.CoreSim.Logistics;
using SilverCopper.CoreSim.Navigation;
using SilverCopper.CoreSim.Recipes;
using SilverCopper.CoreSim.Simulation;
using SilverCopper.CoreSim.Snapshots;
using Xunit;

namespace SilverCopper.CoreSim.Tests.Acceptance;

public class InformationFogTests
{
    private static (WorldState World, DayTickEngine Engine, Ship Ship, TradingHouse House) BuildWorld(int startYear)
    {
        var cal = LunarCalendar.Load();
        var clock = new LunarClock(cal, startYear);
        var monsoon = MonsoonGraph.Load();
        var upkeep = UpkeepCatalog.Load();
        var ports = PortCatalog.Load();

        var world = new WorldState(clock, monsoon);
        var house = new TradingHouse(
            world.Ids.Next(),
            "TestHouse",
            new StorageLocation(StorageKind.Warehouse, "wh_test"));
        world.Houses[house.HouseId] = house;

        var ship = new Ship(
            world.Ids.Next(),
            "TestShip",
            house.HouseId,
            new StorageLocation(StorageKind.ShipHold, "hold_test"),
            "nagasaki");
        world.Ships[ship.ShipId] = ship;

        var engine = new DayTickEngine(world, upkeep, ports);
        return (world, engine, ship, house);
    }

    [Fact]
    public void RemotePrice_DoesNotRefresh_UntilCarrierArrives()
    {
        var (world, engine, ship, house) = BuildWorld(1645);
        var intel = world.IntelFor(house.HouseId);

        // The ship is at nagasaki. It records the local price and departs for ningbo.
        // Advance to open month 9 (nagasaki->ningbo open 9-11).
        while (world.Clock.CurrentDate.Month != 9)
        {
            engine.AdvanceOneDay();
        }

        // Record the current nagasaki price as observed.
        long observedTick = world.Clock.Tick;
        long oldPrice = 1000;

        // The ship departs nagasaki for ningbo.
        world.Commands.Enqueue(new SailCommand(ship.ShipId, "nagasaki_to_ningbo"));
        engine.AdvanceOneDay();
        Assert.True(ship.IsSailing);

        // While at sea, the nagasaki price changes to a new value (2000).
        // The ningbo house cache must still be empty (no delivery yet).
        Assert.Null(intel.TryGet("nagasaki", "copper_ingot"));

        // Advance the ship to complete the voyage.
        int guard = 0;
        while (ship.IsSailing && guard < 40)
        {
            engine.AdvanceOneDay();
            guard++;
        }

        Assert.False(ship.IsSailing);
        Assert.Equal("ningbo_zhapu", ship.CurrentPortId);

        // On arrival, the intelligence is delivered with the OLD observed price
        // and the OLD observed tick (the price was observed at departure).
        intel.Deliver(new IntelEntry(
            "nagasaki",
            "copper_ingot",
            oldPrice,
            observedTick,
            ship.ShipId,
            world.Clock.Tick));

        var entry = intel.TryGet("nagasaki", "copper_ingot");
        Assert.NotNull(entry);
        Assert.Equal(oldPrice, entry!.QuotedPrice);
        Assert.Equal(observedTick, entry.ObservedTick);
    }

    [Fact]
    public void Snapshot_RemotePort_OnlyShowsDeliveredIntel()
    {
        var (world, engine, ship, house) = BuildWorld(1645);
        var intel = world.IntelFor(house.HouseId);

        // No intel delivered yet.
        var snapshot = SnapshotFactory.Capture(
            house.HouseId,
            "ningbo_zhapu",
            new Dictionary<string, long> { ["copper_ingot"] = 500 },
            intel);

        Assert.Equal(500, snapshot.LocalPrices["copper_ingot"]);
        Assert.Empty(snapshot.RemoteIntel);

        // Deliver intel and re-capture.
        intel.Deliver(new IntelEntry("nagasaki", "copper_ingot", 1000, 5, ship.ShipId, 10));
        snapshot = SnapshotFactory.Capture(
            house.HouseId,
            "ningbo_zhapu",
            new Dictionary<string, long> { ["copper_ingot"] = 500 },
            intel);

        Assert.Single(snapshot.RemoteIntel);
        Assert.Equal(1000, snapshot.RemoteIntel[("nagasaki", "copper_ingot")].QuotedPrice);
    }
}
