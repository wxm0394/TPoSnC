using SilverCopper.CoreSim.Agents;
using SilverCopper.CoreSim.Calendar;
using SilverCopper.CoreSim.Campaign;
using SilverCopper.CoreSim.Currency;
using SilverCopper.CoreSim.Logistics;
using SilverCopper.CoreSim.Navigation;
using SilverCopper.CoreSim.Recipes;
using SilverCopper.CoreSim.Simulation;
using Xunit;

namespace SilverCopper.CoreSim.Tests.Acceptance;

public class EndgameReportTests
{
    private static readonly CurrencyId QingWenyin = new("qing_wenyin");
    private static readonly GoodId CopperIngot = new("copper_ingot");

    private static (WorldState World, DayTickEngine Engine, TradingHouse House) BuildWorld(int startYear)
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

        var engine = new DayTickEngine(world, upkeep, ports);
        return (world, engine, house);
    }

    private static void AdvanceToYear(WorldState world, DayTickEngine engine, int targetYear)
    {
        while (world.Clock.CurrentDate.Year < targetYear)
        {
            engine.AdvanceOneDay();
        }
    }

    [Fact]
    public void Generate_ReportsIdentityAndYearRange()
    {
        var (world, _, _) = BuildWorld(1670);
        
        var report = EndgameReport.Generate(
            world, 1670, 1700, "内务府官商", IdentityKind.ImperialMerchant);
        
        Assert.Equal(1670, report.StartYear);
        Assert.Equal(1700, report.EndYear);
        Assert.Equal("内务府官商", report.PlayerIdentityName);
        Assert.Equal(IdentityKind.ImperialMerchant, report.IdentityKind);
    }

    [Fact]
    public void Generate_Act1FamilyLedger_ReportsFinalMetalTotals()
    {
        var (world, _, house) = BuildWorld(1670);
        
        // Add copper and silver to the world
        var copperStack = new GoodStack(world.Ids.Next(), CopperIngot, 250000);
        world.Stacks[copperStack.StackId] = copperStack;
        world.Storage.RegisterStack(copperStack, house.HomeWarehouse);
        
        var silverLot = new CurrencyLot(
            world.Ids.Next(),
            QingWenyin,
            new MassMg(150000),
            new PurityBps(10000),
            new PurityBps(0),
            new NominalAmount(QingWenyin, 1));
        world.Lots[silverLot.LotId] = silverLot;
        world.Storage.RegisterLot(silverLot, house.HomeWarehouse);
        
        var report = EndgameReport.Generate(
            world, 1670, 1700, "内务府官商", IdentityKind.ImperialMerchant);
        
        // FinalCopperMg should include the 250000 copper stack
        Assert.True(report.FinalCopperMg >= 250000);
        // FinalSilverMg should include the 150000 silver lot
        Assert.True(report.FinalSilverMg >= 150000);
    }

    [Fact]
    public void Generate_Act2CurrencyCrisis_ReportsMeltAndMintLosses()
    {
        var (world, _, _) = BuildWorld(1670);
        
        // Record some melt/mint losses in the audit ledger
        world.MetalAudit.RecordMeltFireLoss(5000);
        world.MetalAudit.RecordMintLoss(3000);
        
        var report = EndgameReport.Generate(
            world, 1670, 1700, "江浙民商", IdentityKind.CivilianMerchant);
        
        // TotalMeltLossMg reads melt fire loss, TotalMintLossMg reads mint loss
        Assert.Equal(5000, report.TotalMeltLossMg);
        Assert.Equal(3000, report.TotalMintLossMg);
    }

    [Fact]
    public void Generate_Act2CurrencyCrisis_CollectsActiveHistoricalEvents()
    {
        var (world, engine, _) = BuildWorld(1684);
        
        // Advance to 1685 so the 1684 sea ban relaxation is active
        AdvanceToYear(world, engine, 1685);
        
        var report = EndgameReport.Generate(
            world, 1684, 1685, "内务府官商", IdentityKind.ImperialMerchant);
        
        // The 1684 event should be active
        Assert.Contains(report.ActiveHistoricalEvents, e => e.Contains("1684"));
    }

    [Fact]
    public void Generate_Act3GlobalResonance_InitializesPortData()
    {
        var (world, _, _) = BuildWorld(1670);
        
        var report = EndgameReport.Generate(
            world, 1670, 1700, "内务府官商", IdentityKind.ImperialMerchant);
        
        // Port trade volumes and visits should be initialized for all markets
        Assert.NotEmpty(report.PortTradeVolumes);
        Assert.NotEmpty(report.PortVisits);
        
        // All values should be 0 initially
        foreach (var kvp in report.PortTradeVolumes)
        {
            Assert.Equal(0, kvp.Value);
        }
        foreach (var kvp in report.PortVisits)
        {
            Assert.Equal(0, kvp.Value);
        }
    }

    [Fact]
    public void Generate_Summary_ContainsAllThreeActs()
    {
        var (world, _, _) = BuildWorld(1670);
        
        var report = EndgameReport.Generate(
            world, 1670, 1700, "内务府官商", IdentityKind.ImperialMerchant);
        
        Assert.Contains("三幕终局结算", report.Summary);
        Assert.Contains("第一幕：家族账本", report.Summary);
        Assert.Contains("第二幕：货币危机记录", report.Summary);
        Assert.Contains("第三幕：万国共振蝴蝶效应", report.Summary);
        Assert.Contains("内务府官商", report.Summary);
    }

    [Fact]
    public void Generate_VictoryPath_QuotasMet_ReportsSuccess()
    {
        var (world, engine, house) = BuildWorld(1670);
        
        // Set up as Imperial Merchant with quota
        world.PlayerIdentity = PlayerIdentityCatalog.ImperialMerchant;
        world.CurrentQuota = new AnnualCopperQuota(1670, 100000);
        
        // Deliver enough copper to meet the quota
        world.CurrentQuota.RecordDelivery(100000);
        
        // Advance to next year to trigger settlement
        AdvanceToYear(world, engine, 1671);
        
        // The quota should have been settled as met
        // Reputation should have been recorded as crisis resolved
        Assert.True(world.Reputation.CrisesResolved >= 1);
        
        var report = EndgameReport.Generate(
            world, 1670, 1671, "内务府官商", IdentityKind.ImperialMerchant);
        
        // Victory path: quota met
        Assert.True(report.TotalQuotasMet >= 1);
    }

    [Fact]
    public void Generate_DefeatPath_QuotasMissed_ReportsFailure()
    {
        var (world, engine, _) = BuildWorld(1670);
        
        // Set up as Imperial Merchant with quota
        world.PlayerIdentity = PlayerIdentityCatalog.ImperialMerchant;
        world.CurrentQuota = new AnnualCopperQuota(1670, 100000);
        
        // Do NOT deliver enough copper
        world.CurrentQuota.RecordDelivery(10000); // Only 10%
        
        // Advance to next year to trigger settlement
        AdvanceToYear(world, engine, 1671);
        
        // The quota should have been settled as NOT met
        // Reputation should NOT have been recorded as crisis resolved
        Assert.Equal(0, world.Reputation.CrisesResolved);
        
        var report = EndgameReport.Generate(
            world, 1670, 1671, "内务府官商", IdentityKind.ImperialMerchant);
        
        // Defeat path: quota missed
        Assert.True(report.TotalQuotasMissed >= 1);
    }

    [Fact]
    public void Generate_EmptyWorld_ProducesValidReport()
    {
        var (world, _, _) = BuildWorld(1670);
        
        var report = EndgameReport.Generate(
            world, 1670, 1700, "江浙民商", IdentityKind.CivilianMerchant);
        
        Assert.NotNull(report);
        Assert.Equal(0, report.FinalCopperMg);
        Assert.Equal(0, report.FinalSilverMg);
        Assert.Equal(0, report.TotalTradeVolumeMg);
        Assert.Equal(0, report.TotalProfitMg);
        Assert.Equal(0, report.TotalShipsDeparted);
        Assert.Equal(0, report.TotalQuotasMet);
        Assert.Equal(0, report.TotalQuotasMissed);
        Assert.Equal(0, report.TotalMeltEvents);
        Assert.Equal(0, report.TotalMintEvents);
        Assert.Equal(0, report.PriceCrisisCount);
        Assert.Equal(0, report.TotalCaravansTraded);
        Assert.NotEmpty(report.Summary);
    }

    [Fact]
    public void Generate_WithTradeVolume_ReportsTradeData()
    {
        var (world, _, _) = BuildWorld(1670);
        
        // Manually set trade volume on the report
        var report = EndgameReport.Generate(
            world, 1670, 1700, "内务府官商", IdentityKind.ImperialMerchant);
        
        report.TotalTradeVolumeMg = 5000000;
        report.TotalProfitMg = 750000;
        report.TotalShipsDeparted = 12;
        
        Assert.Equal(5000000, report.TotalTradeVolumeMg);
        Assert.Equal(750000, report.TotalProfitMg);
        Assert.Equal(12, report.TotalShipsDeparted);
        
        // Regenerate summary so it reflects updated properties
        report.RegenerateSummary();
        
        // Summary should reflect the trade data
        Assert.Contains("5000000", report.Summary);
    }

    [Fact]
    public void Generate_WithMeltMintEvents_ReportsCrisisData()
    {
        var (world, _, _) = BuildWorld(1670);
        
        var report = EndgameReport.Generate(
            world, 1670, 1700, "内务府官商", IdentityKind.ImperialMerchant);
        
        report.TotalMeltEvents = 3;
        report.TotalMintEvents = 2;
        report.PriceCrisisCount = 4;
        
        Assert.Equal(3, report.TotalMeltEvents);
        Assert.Equal(2, report.TotalMintEvents);
        Assert.Equal(4, report.PriceCrisisCount);
        
        // Regenerate summary so it reflects updated properties
        report.RegenerateSummary();
        
        // Summary should reflect the crisis data
        Assert.Contains("3", report.Summary);
        Assert.Contains("2", report.Summary);
        Assert.Contains("4", report.Summary);
    }

    [Fact]
    public void Generate_WithPortData_ReportsGlobalResonance()
    {
        var (world, _, _) = BuildWorld(1670);
        
        var report = EndgameReport.Generate(
            world, 1670, 1700, "内务府官商", IdentityKind.ImperialMerchant);
        
        // Set port trade volumes and visits
        report.PortTradeVolumes["ningbo_zhapu"] = 1000000;
        report.PortTradeVolumes["nagasaki"] = 2000000;
        report.PortVisits["ningbo_zhapu"] = 5;
        report.PortVisits["nagasaki"] = 3;
        report.TotalCaravansTraded = 7;
        
        Assert.Equal(1000000, report.PortTradeVolumes["ningbo_zhapu"]);
        Assert.Equal(2000000, report.PortTradeVolumes["nagasaki"]);
        Assert.Equal(5, report.PortVisits["ningbo_zhapu"]);
        Assert.Equal(3, report.PortVisits["nagasaki"]);
        Assert.Equal(7, report.TotalCaravansTraded);
        
        // Regenerate summary so it reflects updated properties
        report.RegenerateSummary();
        
        // Summary should include port data
        Assert.Contains("ningbo_zhapu", report.Summary);
        Assert.Contains("nagasaki", report.Summary);
    }
}