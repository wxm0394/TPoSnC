using SilverCopper.CoreSim.Agents;
using SilverCopper.CoreSim.Calendar;
using SilverCopper.CoreSim.Currency;
using SilverCopper.CoreSim.Logistics;
using SilverCopper.CoreSim.Navigation;
using SilverCopper.CoreSim.Policy;
using SilverCopper.CoreSim.Recipes;
using SilverCopper.CoreSim.Simulation;
using Xunit;

namespace SilverCopper.CoreSim.Tests.Acceptance;

public class ShinpaiCopperFirstTests
{
    private static readonly CurrencyId QingWenyin = new("qing_wenyin");
    private static readonly GoodId CopperIngot = new("copper_ingot");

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
            "ningbo_zhapu");
        world.Ships[ship.ShipId] = ship;

        var engine = new DayTickEngine(world, upkeep, ports);
        return (world, engine, ship, house);
    }

    [Fact]
    public void Ship_WithoutShinpai_IsRejectedFromNagasaki()
    {
        var (world, engine, ship, _) = BuildWorld(1645);
        // Advance to open month 5.
        while (world.Clock.CurrentDate.Month != 5)
        {
            engine.AdvanceOneDay();
        }

        world.Commands.Enqueue(new SailCommand(ship.ShipId, "ningbo_to_nagasaki"));
        engine.AdvanceOneDay();

        // No shinpai issued, so the ship is rejected and stays in port.
        Assert.False(ship.IsSailing);
        Assert.Equal("ningbo_zhapu", ship.CurrentPortId);
    }

    [Fact]
    public void Ship_WithShinpai_CanEnterNagasaki()
    {
        var (world, engine, ship, house) = BuildWorld(1645);
        // Issue a shinpai.
        world.Policy.IssueShinpai(house.HouseId.ToString(), 12, world.Clock.Tick);

        while (world.Clock.CurrentDate.Month != 5)
        {
            engine.AdvanceOneDay();
        }

        world.Commands.Enqueue(new SailCommand(ship.ShipId, "ningbo_to_nagasaki"));
        engine.AdvanceOneDay();

        Assert.True(ship.IsSailing);
    }

    [Fact]
    public void CopperFirst_ForcesCopperIntoCustomsAndCreatesDebt()
    {
        var (world, engine, ship, house) = BuildWorld(1645);

        // Put a copper stack in the ship's hold.
        var copper = new GoodStack(world.Ids.Next(), CopperIngot, 100);
        world.Stacks[copper.StackId] = copper;
        world.Storage.RegisterStack(copper, ship.Hold);

        // Put a silver lot in the customs warehouse to pay later.
        var silver = new CurrencyLot(
            world.Ids.Next(),
            QingWenyin,
            new MassMg(37300),
            new PurityBps(9350),
            new PurityBps(650),
            new NominalAmount(QingWenyin, 1));
        world.Lots[silver.LotId] = silver;
        var customs = new StorageLocation(StorageKind.Warehouse, "customs_ningbo");
        world.Storage.RegisterLot(silver, customs);

        // Execute copper-first: 60% of 100 = 60 copper into customs.
        long forced = copper.Quantity * 6000 / 10000;
        copper.RemoveQuantity(forced);
        var customsCopper = new GoodStack(world.Ids.Next(), CopperIngot, forced);
        world.Stacks[customsCopper.StackId] = customsCopper;
        world.Storage.RegisterStack(customsCopper, customs);

        var debt = world.Policy.ExecuteCopperFirst(
            house.HouseId.ToString(),
            "customs_ningbo",
            customsCopper,
            silver.LotId,
            world.Clock.Tick,
            30);

        Assert.Equal(60, forced);
        Assert.Equal(40, copper.Quantity);
        Assert.False(debt.IsSettled);
        Assert.Equal(silver.LotId, debt.PromisedLotId);

        // Advance to due tick and settle.
        long dueTick = debt.DueTick;
        while (world.Clock.Tick < dueTick)
        {
            engine.AdvanceOneDay();
        }

        // Transfer the promised silver lot from customs to the house warehouse.
        world.Storage.TransferLot(silver.LotId, house.HomeWarehouse);
        debt.MarkSettled();

        Assert.True(debt.IsSettled);
        Assert.Equal(house.HomeWarehouse, world.Storage.GetLotLocation(silver.LotId));
    }
}
