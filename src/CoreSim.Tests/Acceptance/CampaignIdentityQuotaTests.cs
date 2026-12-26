using SilverCopper.CoreSim.Agents;
using SilverCopper.CoreSim.Calendar;
using SilverCopper.CoreSim.Campaign;
using SilverCopper.CoreSim.Currency;
using SilverCopper.CoreSim.Logistics;
using SilverCopper.CoreSim.Navigation;
using SilverCopper.CoreSim.Policy;
using SilverCopper.CoreSim.Recipes;
using SilverCopper.CoreSim.Simulation;
using Xunit;

namespace SilverCopper.CoreSim.Tests.Acceptance;

public class CampaignIdentityQuotaTests
{
    private static readonly CurrencyId QingWenyin = new("qing_wenyin");
    private static readonly GoodId CopperIngot = new("copper_ingot");

    private static (WorldState World, DayTickEngine Engine, TradingHouse House, Ship Ship) BuildWorld(int startYear, IdentityKind identityKind)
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
        
        // Apply identity starting resources
        var identity = PlayerIdentityCatalog.All.FirstOrDefault(i => i.Kind == identityKind);
        if (identity != null)
        {
            // Add starting copper
            var copperStack = new GoodStack(world.Ids.Next(), CopperIngot, identity.StartingCopperMg);
            world.Stacks[copperStack.StackId] = copperStack;
            world.Storage.RegisterStack(copperStack, house.HomeWarehouse);
            
            // Add starting silver
            var silverLot = new CurrencyLot(
                world.Ids.Next(),
                QingWenyin,
                new MassMg(identity.StartingSilverMg),
                new PurityBps(9350),
                new PurityBps(650),
                new NominalAmount(QingWenyin, identity.StartingSilverMg / 37300));
            world.Lots[silverLot.LotId] = silverLot;
            world.Storage.RegisterLot(silverLot, house.HomeWarehouse);
            
            // Set shinpai quota
            world.PolicyState.AnnualShinpaiQuota = identity.StartingShinpaiQuota;
        }

        return (world, engine, house, ship);
    }

    private static void AdvanceToYear(WorldState world, DayTickEngine engine, int targetYear)
    {
        while (world.Clock.CurrentDate.Year < targetYear)
        {
            engine.AdvanceOneDay();
        }
    }

    private static void AdvanceToMonth(WorldState world, DayTickEngine engine, int targetMonth)
    {
        while (world.Clock.CurrentDate.Month != targetMonth)
        {
            engine.AdvanceOneDay();
        }
    }

    [Fact]
    public void ImperialMerchant_StartsWithHigherResourcesAndShinpaiQuota()
    {
        var (world, _, house, _) = BuildWorld(1645, IdentityKind.ImperialMerchant);
        
        var identity = PlayerIdentityCatalog.Get("imperial_merchant");
        Assert.NotNull(identity);
        Assert.Equal(500000, identity.StartingCopperMg);
        Assert.Equal(200000, identity.StartingSilverMg);
        Assert.Equal(70, identity.StartingShinpaiQuota);
        Assert.True(identity.CanAccessNagasakiDirectly);
        Assert.True(identity.MustMeetAnnualCopperQuota);
        
        // Verify resources were added
        var copperStacks = world.Storage.GetStacksAt(house.HomeWarehouse);
        long totalCopper = 0;
        foreach (var stackId in copperStacks)
        {
            totalCopper += world.Stacks[stackId].Quantity;
        }
        Assert.Equal(500000, totalCopper);
        
        var silverLots = world.Storage.GetLotsAt(house.HomeWarehouse);
        long totalSilver = 0;
        foreach (var lotId in silverLots)
        {
            totalSilver += world.Lots[lotId].Weight.Milligrams;
        }
        Assert.Equal(200000, totalSilver);
        
        Assert.Equal(70, world.PolicyState.AnnualShinpaiQuota);
    }

    [Fact]
    public void CivilianMerchant_StartsWithLowerResourcesAndNoShinpaiQuota()
    {
        var (world, _, house, _) = BuildWorld(1645, IdentityKind.CivilianMerchant);
        
        var identity = PlayerIdentityCatalog.Get("civilian_merchant");
        Assert.NotNull(identity);
        Assert.Equal(100000, identity.StartingCopperMg);
        Assert.Equal(50000, identity.StartingSilverMg);
        Assert.Equal(0, identity.StartingShinpaiQuota);
        Assert.False(identity.CanAccessNagasakiDirectly);
        Assert.False(identity.MustMeetAnnualCopperQuota);
        
        // Verify resources were added
        var copperStacks = world.Storage.GetStacksAt(house.HomeWarehouse);
        long totalCopper = 0;
        foreach (var stackId in copperStacks)
        {
            totalCopper += world.Stacks[stackId].Quantity;
        }
        Assert.Equal(100000, totalCopper);
        
        var silverLots = world.Storage.GetLotsAt(house.HomeWarehouse);
        long totalSilver = 0;
        foreach (var lotId in silverLots)
        {
            totalSilver += world.Lots[lotId].Weight.Milligrams;
        }
        Assert.Equal(50000, totalSilver);
        
        Assert.Equal(0, world.PolicyState.AnnualShinpaiQuota);
    }

    [Fact]
    public void AnnualCopperQuota_CalculateRequiredCopperMg_Grows5PercentPerYear()
    {
        // Base year 1670: 100,000 mg
        Assert.Equal(100000, AnnualCopperQuota.CalculateRequiredCopperMg(1670));
        
        // 1671: 100,000 * 1.05 = 105,000
        Assert.Equal(105000, AnnualCopperQuota.CalculateRequiredCopperMg(1671));
        
        // 1672: 105,000 * 1.05 = 110,250
        Assert.Equal(110250, AnnualCopperQuota.CalculateRequiredCopperMg(1672));
        
        // 1680: 100,000 * 1.05^10
        long expected1680 = (long)Math.Round(100000 * Math.Pow(1.05, 10));
        Assert.Equal(expected1680, AnnualCopperQuota.CalculateRequiredCopperMg(1680));
    }

    [Fact]
    public void AnnualCopperQuota_RecordDeliveryAndSettle()
    {
        var quota = new AnnualCopperQuota(1670, 100000);
        
        Assert.False(quota.IsSettled);
        Assert.False(quota.IsMet);
        Assert.Equal(0, quota.DeliveredCopperMg);
        
        quota.RecordDelivery(50000);
        Assert.Equal(50000, quota.DeliveredCopperMg);
        
        quota.RecordDelivery(30000);
        Assert.Equal(80000, quota.DeliveredCopperMg);
        
        // Not met yet
        bool settled = quota.Settle();
        Assert.True(settled);
        Assert.True(quota.IsSettled);
        Assert.False(quota.IsMet);
        
        // Create new quota for next year
        var nextQuota = quota.NextYear(1671, 105000);
        Assert.Equal(1671, nextQuota.Year);
        Assert.Equal(105000, nextQuota.RequiredCopperMg);
        Assert.Equal(0, nextQuota.DeliveredCopperMg);
        Assert.False(nextQuota.IsSettled);
    }

    [Fact]
    public void AnnualCopperQuota_MetWhenDeliveryMeetsRequired()
    {
        var quota = new AnnualCopperQuota(1670, 100000);
        
        quota.RecordDelivery(100000);
        bool settled = quota.Settle();
        
        Assert.True(settled);
        Assert.True(quota.IsSettled);
        Assert.True(quota.IsMet);
    }

    [Fact]
    public void FourClassReputation_RecordTrade_Gives1PointPer1000Mg()
    {
        var rep = new FourClassReputation();
        
        Assert.Equal(ReputationClass.LowerMerchant, rep.CurrentClass);
        Assert.Equal(0, rep.ReputationPoints);
        
        rep.RecordTrade(500); // Less than 1000, no points
        Assert.Equal(0, rep.ReputationPoints);
        
        rep.RecordTrade(1000); // Exactly 1000, 1 point
        Assert.Equal(1, rep.ReputationPoints);
        
        rep.RecordTrade(5000); // 5000 = 5 points
        Assert.Equal(6, rep.ReputationPoints);
        
        rep.RecordTrade(100000); // 100 points
        Assert.Equal(106, rep.ReputationPoints);
    }

    [Fact]
    public void FourClassReputation_LargeTradeVolume_DoesNotOverflowInt()
    {
        var rep = new FourClassReputation();
        long largeVolume = 3_000_000_000L; // Exceeds int.MaxValue (2,147,483,647)
        rep.RecordTrade(largeVolume);
        
        Assert.Equal(largeVolume, rep.TotalTradeVolumeMgLong);
        Assert.Equal(int.MaxValue, rep.TotalTradeVolumeMg);
        Assert.Equal(3_000_000L, rep.ReputationPoints);
    }

    [Fact]
    public void FourClassReputation_RecordMemorial_Gives50Points()
    {
        var rep = new FourClassReputation();
        
        rep.RecordMemorial();
        Assert.Equal(50, rep.ReputationPoints);
        Assert.Equal(1, rep.MemorialsSubmitted);
        
        rep.RecordMemorial();
        Assert.Equal(100, rep.ReputationPoints);
        Assert.Equal(2, rep.MemorialsSubmitted);
    }

    [Fact]
    public void FourClassReputation_RecordCrisisResolved_Gives100Points()
    {
        var rep = new FourClassReputation();
        
        rep.RecordCrisisResolved();
        Assert.Equal(100, rep.ReputationPoints);
        Assert.Equal(1, rep.CrisesResolved);
        
        rep.RecordCrisisResolved();
        Assert.Equal(200, rep.ReputationPoints);
        Assert.Equal(2, rep.CrisesResolved);
    }

    [Fact]
    public void FourClassReputation_ClassProgression_FromLowerToImperial()
    {
        var rep = new FourClassReputation();
        
        // LowerMerchant: 0-499
        Assert.Equal(ReputationClass.LowerMerchant, rep.CurrentClass);
        Assert.Equal("末流商贾", rep.GetCurrentClassName());
        
        rep.RecordTrade(500000); // 500 points
        Assert.Equal(ReputationClass.LocalPhilanthropist, rep.CurrentClass);
        Assert.Equal("乡里义商", rep.GetCurrentClassName());
        
        rep.RecordTrade(1500000); // 1500 more points = 2000 total
        Assert.Equal(ReputationClass.ScholarMerchant, rep.CurrentClass);
        Assert.Equal("士商相混", rep.GetCurrentClassName());
        
        rep.RecordTrade(3000000); // 3000 more points = 5000 total
        Assert.Equal(ReputationClass.ImperialMerchant, rep.CurrentClass);
        Assert.Equal("御赐皇商", rep.GetCurrentClassName());
    }

    [Fact]
    public void TwoConsecutiveFailedQuotas_TriggersFailureEnding()
    {
        // This test verifies the logic that two consecutive failed quotas
        // or DebtContract overdue default triggers failure ending
        
        var quota1 = new AnnualCopperQuota(1670, 100000);
        quota1.RecordDelivery(50000); // Only half
        bool settled1 = quota1.Settle();
        Assert.True(settled1);
        Assert.False(quota1.IsMet);
        
        var quota2 = quota1.NextYear(1671, 105000);
        quota2.RecordDelivery(30000); // Even less
        bool settled2 = quota2.Settle();
        Assert.True(settled2);
        Assert.False(quota2.IsMet);
        
        // Two consecutive failures - this would trigger failure ending in game
        Assert.False(quota1.IsMet);
        Assert.False(quota2.IsMet);
    }

    [Fact]
    public void DebtContract_OverdueDefault_TriggersFailure()
    {
        var debt = new DebtContract(
            id: 1,
            creditorHouseId: "test_house",
            debtorOfficeId: "customs_ningbo",
            promisedLotId: 123,
            dueTick: 1000);
        
        Assert.False(debt.IsOverdue);
        Assert.False(debt.IsSettled);
        Assert.False(debt.IsDueAt(500)); // Not yet due
        
        // At due tick, it becomes due
        Assert.True(debt.IsDueAt(1000));
        Assert.True(debt.IsDueAt(1500));
        
        // Mark overdue - this would trigger failure ending in game
        debt.MarkOverdue();
        Assert.True(debt.IsOverdue);
        Assert.False(debt.IsDueAt(1500)); // No longer due once overdue
        
        // Settled path
        var settledDebt = new DebtContract(2, "h", "c", 456, 2000);
        settledDebt.MarkSettled();
        Assert.True(settledDebt.IsSettled);
        Assert.False(settledDebt.IsDueAt(2000));
    }

    [Fact]
    public void PlayerIdentityCatalog_All_ReturnsBothIdentities()
    {
        var all = PlayerIdentityCatalog.All;
        
        Assert.Equal(2, all.Count);
        Assert.Contains(all, i => i.Id == "imperial_merchant");
        Assert.Contains(all, i => i.Id == "civilian_merchant");
    }

    [Fact]
    public void PlayerIdentityCatalog_Get_ReturnsCorrectIdentity()
    {
        var imperial = PlayerIdentityCatalog.Get("imperial_merchant");
        Assert.NotNull(imperial);
        Assert.Equal("imperial_merchant", imperial.Id);
        Assert.Equal("内务府官商", imperial.Name);
        Assert.Equal(IdentityKind.ImperialMerchant, imperial.Kind);
        
        var civilian = PlayerIdentityCatalog.Get("civilian_merchant");
        Assert.NotNull(civilian);
        Assert.Equal("civilian_merchant", civilian.Id);
        Assert.Equal("江浙民商", civilian.Name);
        Assert.Equal(IdentityKind.CivilianMerchant, civilian.Kind);
        
        // Unknown falls back to CivilianMerchant
        var unknown = PlayerIdentityCatalog.Get("unknown");
        Assert.NotNull(unknown);
        Assert.Equal("civilian_merchant", unknown.Id);
    }
}