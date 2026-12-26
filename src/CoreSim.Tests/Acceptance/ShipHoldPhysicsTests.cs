using SilverCopper.CoreSim.Agents;
using SilverCopper.CoreSim.Calendar;
using SilverCopper.CoreSim.Currency;
using SilverCopper.CoreSim.Logistics;
using SilverCopper.CoreSim.Navigation;
using SilverCopper.CoreSim.Recipes;
using SilverCopper.CoreSim.Simulation;
using Xunit;

namespace SilverCopper.CoreSim.Tests.Acceptance;

/// <summary>
/// Iteration 2B tests: ship hold physics (GridSlots + MaxCargoMassMg).
/// Verifies that transfers exceeding space or weight limits are rejected by CoreSim
/// and the original location's lots/stacks are left untouched (zero loss).
/// </summary>
public class ShipHoldPhysicsTests
{
    private static readonly CurrencyId QingWenyin = new("qing_wenyin");
    private static readonly GoodId CopperIngot = new("copper_ingot");

    private static (WorldState World, DayTickEngine Engine, Ship Ship, TradingHouse House) BuildWorld(int gridSlots = 3, long maxCargoMassMg = 1000000)
    {
        var cal = LunarCalendar.Load();
        var clock = new LunarClock(cal, 1645);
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
            "ningbo_zhapu",
            gridSlots,
            maxCargoMassMg);
        world.Ships[ship.ShipId] = ship;

        // Upkeep reserve: a silver lot in the house warehouse so the daily berth
        // fee is paid from the warehouse rather than depleting cargo transferred
        // into the ship's hold during these physics tests.
        MakeSilverLot(world, 1000000);

        var engine = new DayTickEngine(world, upkeep, ports);
        return (world, engine, ship, house);
    }

    private static CurrencyLot MakeSilverLot(WorldState world, long weightMg)
    {
        var lot = new CurrencyLot(
            world.Ids.Next(),
            QingWenyin,
            new MassMg(weightMg),
            new PurityBps(9350),
            new PurityBps(0),
            new NominalAmount(QingWenyin, weightMg));
        world.Lots[lot.LotId] = lot;
        world.Storage.RegisterLot(lot, new StorageLocation(StorageKind.Warehouse, "wh_test"));
        return lot;
    }

    private static GoodStack MakeIngotStack(WorldState world, long qtyMg)
    {
        var stack = new GoodStack(world.Ids.Next(), CopperIngot, qtyMg, 10000);
        world.Stacks[stack.StackId] = stack;
        world.Storage.RegisterStack(stack, new StorageLocation(StorageKind.Warehouse, "wh_test"));
        return stack;
    }

    private static void EnqueueTransfer(WorldState world, long lotId, string targetLocationId)
    {
        world.Commands.Enqueue(new TransferLotCommand(lotId, targetLocationId));
    }

    [Fact]
    public void TransferLot_WhenShipFull_IsRejected_AndLotStaysInWarehouse()
    {
        var (world, engine, ship, _) = BuildWorld(gridSlots: 1, maxCargoMassMg: 1000000);

        // Fill the ship's single slot.
        var first = MakeSilverLot(world, 100000);
        world.Storage.TransferLot(first.LotId, ship.Hold);
        Assert.Equal(1, ship.GetOccupiedSlots(world.Storage));

        // Second lot should be rejected (no space).
        var second = MakeSilverLot(world, 100000);
        EnqueueTransfer(world, second.LotId, ship.Hold.Id);
        engine.AdvanceOneDay();

        // The second lot must still be in the warehouse.
        Assert.Equal(new StorageLocation(StorageKind.Warehouse, "wh_test"), world.Storage.GetLotLocation(second.LotId));
        Assert.Equal(1, ship.GetOccupiedSlots(world.Storage));
    }

    [Fact]
    public void TransferLot_WhenOverweight_IsRejected_AndLotStaysInWarehouse()
    {
        var (world, engine, ship, _) = BuildWorld(gridSlots: 10, maxCargoMassMg: 1000000);

        // Fill the ship to near capacity.
        var first = MakeSilverLot(world, 900000);
        world.Storage.TransferLot(first.LotId, ship.Hold);
        Assert.Equal(900000, ship.GetCurrentCargoMassMg(world.Storage, world.Lots, world.Stacks));

        // Second lot would exceed max mass.
        var second = MakeSilverLot(world, 200000);
        EnqueueTransfer(world, second.LotId, ship.Hold.Id);
        engine.AdvanceOneDay();

        Assert.Equal(new StorageLocation(StorageKind.Warehouse, "wh_test"), world.Storage.GetLotLocation(second.LotId));
        Assert.Equal(900000, ship.GetCurrentCargoMassMg(world.Storage, world.Lots, world.Stacks));
    }

    [Fact]
    public void TransferLot_WhenWithinLimits_Succeeds()
    {
        var (world, engine, ship, _) = BuildWorld(gridSlots: 5, maxCargoMassMg: 1000000);

        var lot = MakeSilverLot(world, 200000);
        EnqueueTransfer(world, lot.LotId, ship.Hold.Id);
        engine.AdvanceOneDay();

        Assert.Equal(ship.Hold, world.Storage.GetLotLocation(lot.LotId));
        Assert.Equal(1, ship.GetOccupiedSlots(world.Storage));
        Assert.Equal(200000, ship.GetCurrentCargoMassMg(world.Storage, world.Lots, world.Stacks));
    }

    [Fact]
    public void CanAcceptStack_WhenShipFull_ReturnsFalse()
    {
        var (world, engine, ship, _) = BuildWorld(gridSlots: 1, maxCargoMassMg: 1000000);

        var first = MakeIngotStack(world, 100000);
        world.Storage.TransferStack(first.StackId, ship.Hold);

        var second = MakeIngotStack(world, 100000);
        Assert.False(ship.CanAcceptStack(world.Storage, world.Lots, world.Stacks, second));
    }

    [Fact]
    public void CanAcceptStack_WhenOverweight_ReturnsFalse()
    {
        var (world, engine, ship, _) = BuildWorld(gridSlots: 10, maxCargoMassMg: 1000000);

        var first = MakeIngotStack(world, 900000);
        world.Storage.TransferStack(first.StackId, ship.Hold);

        var second = MakeIngotStack(world, 200000);
        Assert.False(ship.CanAcceptStack(world.Storage, world.Lots, world.Stacks, second));
    }

    [Fact]
    public void CanAcceptStack_WhenWithinLimits_ReturnsTrue()
    {
        var (world, engine, ship, _) = BuildWorld(gridSlots: 5, maxCargoMassMg: 1000000);

        var stack = MakeIngotStack(world, 200000);
        Assert.True(ship.CanAcceptStack(world.Storage, world.Lots, world.Stacks, stack));
    }

    [Fact]
    public void GetOccupiedSlots_CountsLotsAndStacks()
    {
        var (world, engine, ship, _) = BuildWorld(gridSlots: 10, maxCargoMassMg: 1000000);

        var lot = MakeSilverLot(world, 100000);
        var stack = MakeIngotStack(world, 100000);
        world.Storage.TransferLot(lot.LotId, ship.Hold);
        world.Storage.TransferStack(stack.StackId, ship.Hold);

        Assert.Equal(2, ship.GetOccupiedSlots(world.Storage));
    }

    [Fact]
    public void GetCurrentCargoMassMg_SumsLotsAndStacks()
    {
        var (world, engine, ship, _) = BuildWorld(gridSlots: 10, maxCargoMassMg: 1000000);

        var lot = MakeSilverLot(world, 300000);
        var stack = MakeIngotStack(world, 200000);
        world.Storage.TransferLot(lot.LotId, ship.Hold);
        world.Storage.TransferStack(stack.StackId, ship.Hold);

        Assert.Equal(500000, ship.GetCurrentCargoMassMg(world.Storage, world.Lots, world.Stacks));
    }

    [Fact]
    public void RejectedTransfer_DoesNotLoseAnyLotOrStack()
    {
        var (world, engine, ship, _) = BuildWorld(gridSlots: 1, maxCargoMassMg: 1000000);

        var first = MakeSilverLot(world, 100000);
        world.Storage.TransferLot(first.LotId, ship.Hold);

        var second = MakeSilverLot(world, 100000);
        var stack = MakeIngotStack(world, 100000);

        // Attempt to transfer both to the full ship.
        EnqueueTransfer(world, second.LotId, ship.Hold.Id);
        engine.AdvanceOneDay();

        // Both the second lot and the stack must still exist in the warehouse.
        Assert.True(world.Lots.ContainsKey(second.LotId));
        Assert.True(world.Stacks.ContainsKey(stack.StackId));
        Assert.Equal(new StorageLocation(StorageKind.Warehouse, "wh_test"), world.Storage.GetLotLocation(second.LotId));
        Assert.Equal(new StorageLocation(StorageKind.Warehouse, "wh_test"), world.Storage.GetStackLocation(stack.StackId));
    }
}
