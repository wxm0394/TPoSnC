using SilverCopper.CoreSim.Agents;
using SilverCopper.CoreSim.Calendar;
using SilverCopper.CoreSim.Logistics;
using SilverCopper.CoreSim.Navigation;
using SilverCopper.CoreSim.Recipes;
using SilverCopper.CoreSim.Simulation;
using Xunit;

namespace SilverCopper.CoreSim.Tests.Acceptance;

public class MonsoonLockTests
{
    private static (WorldState World, DayTickEngine Engine, Ship Ship) BuildWorld(int startYear)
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
            "ningbo_zhapu");
        world.Ships[ship.ShipId] = ship;

        var engine = new DayTickEngine(world, upkeep, ports);
        return (world, engine, ship);
    }

    [Fact]
    public void Sail_ToNagasaki_InClosedMonth_FailsAndStaysInPort()
    {
        // 农历十月 (month 10) — ningbo->nagasaki is closed (only 4-6).
        var (world, engine, ship) = BuildWorld(1645);
        // Advance to lunar month 10.
        while (world.Clock.CurrentDate.Month != 10)
        {
            engine.AdvanceOneDay();
        }

        world.Commands.Enqueue(new SailCommand(ship.ShipId, "ningbo_to_nagasaki"));
        engine.AdvanceOneDay();

        Assert.False(ship.IsSailing);
        Assert.Equal("ningbo_zhapu", ship.CurrentPortId);
    }

    [Fact]
    public void Sail_ToNagasaki_InOpenMonth_DepartsAndCompletesVoyage()
    {
        // 农历五月 (month 5) — ningbo->nagasaki is open (4-6).
        var (world, engine, ship) = BuildWorld(1645);
        // Issue a shinpai so the ship may enter Nagasaki.
        world.Policy.IssueShinpai(ship.OwnerHouseId.ToString(), 12, world.Clock.Tick);

        // Advance to lunar month 5.
        while (world.Clock.CurrentDate.Month != 5)
        {
            engine.AdvanceOneDay();
        }

        world.Commands.Enqueue(new SailCommand(ship.ShipId, "ningbo_to_nagasaki"));
        engine.AdvanceOneDay();

        Assert.True(ship.IsSailing);

        // Advance past the travel days (20) even into a closed month (7).
        for (int i = 0; i < 25; i++)
        {
            engine.AdvanceOneDay();
        }

        // The ship completes its current edge regardless of the month.
        Assert.False(ship.IsSailing);
        Assert.Equal("nagasaki", ship.CurrentPortId);
    }

    [Fact]
    public void ReverseEdge_IsNotAutomaticallyOpen()
    {
        var monsoon = MonsoonGraph.Load();
        // nagasaki->ningbo is open in 9-11, not in 5.
        Assert.False(monsoon.TryGet("ningbo_zhapu", "nagasaki", out var fwd) && fwd.IsOpenInMonth(10));
        Assert.True(monsoon.TryGet("nagasaki", "ningbo_zhapu", out var rev) && rev.IsOpenInMonth(10));
    }
}
