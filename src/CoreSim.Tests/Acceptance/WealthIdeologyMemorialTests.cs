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

public class WealthIdeologyMemorialTests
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

    private static void AdvanceToMonth(WorldState world, DayTickEngine engine, int targetMonth)
    {
        while (world.Clock.CurrentDate.Month != targetMonth)
        {
            engine.AdvanceOneDay();
        }
    }

    // ===== WealthIdeologyScale drift tests =====

    [Fact]
    public void IdeologyScale_HighRicePrice_DriftsPositive_ProAgriculture()
    {
        var scale = new WealthIdeologyScale();
        Assert.Equal(0, scale.Value);
        
        // Rice price 4000 mg/shi (> 3000) -> drift positive (粟帛为财 / 重农)
        scale.Update(4000, 300);
        // drift = +(4000-3000)/100 = +10
        Assert.Equal(10, scale.Value);
        
        // Rice price 5000 -> drift = +(5000-3000)/100 = +20
        scale.Update(5000, 300);
        Assert.Equal(30, scale.Value);
        
        // Keep drifting positive until the label crosses into 偏农 (Value > 100)
        while (scale.Value <= 100)
        {
            scale.Update(5000, 300);
        }
        
        // Label should be 偏农
        Assert.Equal("偏农", scale.GetLabel());
    }

    [Fact]
    public void IdeologyScale_LowRicePrice_DriftsNegative_ProMerchant()
    {
        var scale = new WealthIdeologyScale();
        Assert.Equal(0, scale.Value);
        
        // Rice price 1000 mg/shi (< 1500) -> drift negative (金银为财 / 厚商通海)
        scale.Update(1000, 300);
        // drift = -(1500-1000)/100 = -5
        Assert.Equal(-5, scale.Value);
        
        // Rice price 500 -> drift = -(1500-500)/100 = -10
        scale.Update(500, 300);
        Assert.Equal(-15, scale.Value);
        
        // Keep drifting negative until the label crosses into 偏商 (Value <= -100)
        while (scale.Value > -100)
        {
            scale.Update(500, 300);
        }
        
        // Label should be 偏商
        Assert.Equal("偏商", scale.GetLabel());
    }

    [Fact]
    public void IdeologyScale_HighSilverScarcity_DriftsNegative_ProMerchant()
    {
        var scale = new WealthIdeologyScale();
        Assert.Equal(0, scale.Value);
        
        // Silver scarcity 600 (> 500) -> drift negative
        scale.Update(2000, 600);
        // drift = -(600-500)/50 = -2
        Assert.Equal(-2, scale.Value);
        
        // Silver scarcity 1000 -> drift = -(1000-500)/50 = -10
        scale.Update(2000, 1000);
        Assert.Equal(-12, scale.Value);
    }

    [Fact]
    public void IdeologyScale_LowSilverScarcity_DriftsPositive_ProAgriculture()
    {
        var scale = new WealthIdeologyScale();
        Assert.Equal(0, scale.Value);
        
        // Silver scarcity 100 (< 200) -> drift positive
        scale.Update(2000, 100);
        // drift = +(200-100)/50 = +2
        Assert.Equal(2, scale.Value);
        
        // Silver scarcity 0 -> drift = +(200-0)/50 = +4
        scale.Update(2000, 0);
        Assert.Equal(6, scale.Value);
    }

    [Fact]
    public void IdeologyScale_NeutralConditions_NoDrift()
    {
        var scale = new WealthIdeologyScale();
        Assert.Equal(0, scale.Value);
        
        // Rice price 2000 (between 1500-3000), silver scarcity 300 (between 200-500)
        scale.Update(2000, 300);
        Assert.Equal(0, scale.Value);
        
        // Boundary: rice 1500, silver 200
        scale.Update(1500, 200);
        Assert.Equal(0, scale.Value);
        
        // Boundary: rice 3000, silver 500
        scale.Update(3000, 500);
        Assert.Equal(0, scale.Value);
    }

    [Fact]
    public void IdeologyScale_Value_ClampedToBounds()
    {
        var scale = new WealthIdeologyScale();
        
        // Push strongly negative (pro-merchant): low rice price (谷贱伤农) + low silver scarcity
        for (int i = 0; i < 200; i++)
        {
            scale.Update(100, 0);
        }
        Assert.Equal(-1000, scale.Value);
        Assert.Equal("极厚商", scale.GetLabel());
        
        // Push strongly positive (pro-agriculture): high rice price (粟帛为财) + high silver scarcity
        for (int i = 0; i < 200; i++)
        {
            scale.Update(10000, 1000);
        }
        Assert.Equal(1000, scale.Value);
        Assert.Equal("极重农", scale.GetLabel());
    }

    [Fact]
    public void IdeologyScale_ApplyMemorialEffect_ShiftsValue()
    {
        var scale = new WealthIdeologyScale();
        Assert.Equal(0, scale.Value);
        
        scale.ApplyMemorialEffect(-300);
        Assert.Equal(-300, scale.Value);
        Assert.Equal("偏商", scale.GetLabel());
        
        scale.ApplyMemorialEffect(100);
        Assert.Equal(-200, scale.Value);
        Assert.Equal("偏商", scale.GetLabel());
    }

    [Fact]
    public void IdeologyScale_GetDescription_MatchesValue()
    {
        var scale = new WealthIdeologyScale();
        
        scale.ApplyMemorialEffect(-800);
        Assert.Contains("开海通商", scale.GetDescription());
        
        scale.ApplyMemorialEffect(800); // +800 from -800 = 0
        Assert.Contains("农商平衡", scale.GetDescription());
        
        scale.ApplyMemorialEffect(500); // +500 = 500 -> 重农抑商
        Assert.Contains("重农抑商", scale.GetDescription());
    }

    // ===== Memorial catalog tests =====

    [Fact]
    public void MemorialCatalog_LoadsAllFiveMemorials()
    {
        var catalog = MemorialCatalog.Load();
        
        Assert.Equal(5, catalog.All.Count);
        Assert.NotNull(catalog.Get("zhang_juzheng_hushang_linong"));
        Assert.NotNull(catalog.Get("gao_gong_xushang_tongqian"));
        Assert.NotNull(catalog.Get("mu_tianyan_kaihai_yucai_shu"));
        Assert.NotNull(catalog.Get("qian_bingdian_yinshou_xiangzhong_ce"));
        Assert.NotNull(catalog.Get("chen_hongmou_chusu_zhenzai_yiju"));
    }

    [Fact]
    public void MemorialCatalog_GetAvailable_FiltersByYear()
    {
        var catalog = MemorialCatalog.Load();
        
        // Before 1567: none available
        Assert.Empty(catalog.GetAvailable(1566));
        
        // 1567: 高拱 available
        var available1567 = catalog.GetAvailable(1567);
        Assert.Single(available1567);
        Assert.Equal("gao_gong_xushang_tongqian", available1567[0].Id);
        
        // 1572: 张居正 + 高拱
        var available1572 = catalog.GetAvailable(1572);
        Assert.Equal(2, available1572.Count);
        
        // 1684: 慕天颜 added
        var available1684 = catalog.GetAvailable(1684);
        Assert.Equal(3, available1684.Count);
        
        // 1711: 钱秉镫 added
        var available1711 = catalog.GetAvailable(1711);
        Assert.Equal(4, available1711.Count);
        
        // 1735: all 5 available
        var available1735 = catalog.GetAvailable(1735);
        Assert.Equal(5, available1735.Count);
    }

    [Fact]
    public void Memorial_ZhangJuzheng_HasCorrectEffects()
    {
        var catalog = MemorialCatalog.Load();
        var memorial = catalog.Get("zhang_juzheng_hushang_linong");
        
        Assert.NotNull(memorial);
        Assert.Equal("张居正", memorial.Author);
        Assert.Equal(1572, memorial.Year);
        Assert.Equal(-300, memorial.IdeologyEffect);
        Assert.Equal(100, memorial.ReputationEffect);
    }

    [Fact]
    public void Memorial_GaoGong_HasCorrectEffects()
    {
        var catalog = MemorialCatalog.Load();
        var memorial = catalog.Get("gao_gong_xushang_tongqian");
        
        Assert.NotNull(memorial);
        Assert.Equal("高拱", memorial.Author);
        Assert.Equal(1567, memorial.Year);
        Assert.Equal(-200, memorial.IdeologyEffect);
        Assert.Equal(80, memorial.ReputationEffect);
    }

    [Fact]
    public void Memorial_MuTianyan_HasCorrectEffects()
    {
        var catalog = MemorialCatalog.Load();
        var memorial = catalog.Get("mu_tianyan_kaihai_yucai_shu");
        
        Assert.NotNull(memorial);
        Assert.Equal("慕天颜", memorial.Author);
        Assert.Equal(1684, memorial.Year);
        Assert.Equal(-350, memorial.IdeologyEffect);
        Assert.Equal(120, memorial.ReputationEffect);
    }

    [Fact]
    public void Memorial_QianBingdian_HasCorrectEffects()
    {
        var catalog = MemorialCatalog.Load();
        var memorial = catalog.Get("qian_bingdian_yinshou_xiangzhong_ce");
        
        Assert.NotNull(memorial);
        Assert.Equal("钱秉镫", memorial.Author);
        Assert.Equal(1711, memorial.Year);
        Assert.Equal(-150, memorial.IdeologyEffect);
        Assert.Equal(90, memorial.ReputationEffect);
    }

    [Fact]
    public void Memorial_ChenHongmou_HasCorrectEffects()
    {
        var catalog = MemorialCatalog.Load();
        var memorial = catalog.Get("chen_hongmou_chusu_zhenzai_yiju");
        
        Assert.NotNull(memorial);
        Assert.Equal("陈宏谋", memorial.Author);
        Assert.Equal(1735, memorial.Year);
        Assert.Equal(100, memorial.IdeologyEffect);
        Assert.Equal(150, memorial.ReputationEffect);
    }

    // ===== Memorial submission via engine =====

    [Fact]
    public void SubmitMemorial_AppliesIdeologyAndReputationEffects()
    {
        var (world, engine, _) = BuildWorld(1684);
        
        // Advance to a month where memorial is available
        AdvanceToMonth(world, engine, 2);
        
        int initialIdeology = world.WealthIdeology.Value;
        long initialReputation = world.Reputation.ReputationPoints;
        
        // Submit 慕天颜 memorial (available 1684)
        world.Commands.Enqueue(new SubmitMemorialCommand("mu_tianyan_kaihai_yucai_shu"));
        engine.AdvanceOneDay();
        
        // Ideology should shift by -350
        Assert.Equal(initialIdeology - 350, world.WealthIdeology.Value);
        
        // Reputation should gain 50 points (RecordMemorial)
        Assert.Equal(initialReputation + 50, world.Reputation.ReputationPoints);
        Assert.Equal(1, world.Reputation.MemorialsSubmitted);
    }

    [Fact]
    public void SubmitMemorial_NotYetAvailable_IsIgnored()
    {
        var (world, engine, _) = BuildWorld(1645);
        
        AdvanceToMonth(world, engine, 2);
        
        int initialIdeology = world.WealthIdeology.Value;
        long initialReputation = world.Reputation.ReputationPoints;
        
        // 穆天颜 memorial is from 1684, not available in 1645
        world.Commands.Enqueue(new SubmitMemorialCommand("mu_tianyan_kaihai_yucai_shu"));
        engine.AdvanceOneDay();
        
        // No effect
        Assert.Equal(initialIdeology, world.WealthIdeology.Value);
        Assert.Equal(initialReputation, world.Reputation.ReputationPoints);
    }

    [Fact]
    public void SubmitMemorial_UnknownId_IsIgnored()
    {
        var (world, engine, _) = BuildWorld(1684);
        
        AdvanceToMonth(world, engine, 2);
        
        int initialIdeology = world.WealthIdeology.Value;
        long initialReputation = world.Reputation.ReputationPoints;
        
        world.Commands.Enqueue(new SubmitMemorialCommand("nonexistent_memorial"));
        engine.AdvanceOneDay();
        
        Assert.Equal(initialIdeology, world.WealthIdeology.Value);
        Assert.Equal(initialReputation, world.Reputation.ReputationPoints);
    }

    [Fact]
    public void SubmitAllFiveMemorials_AccumulatesEffects()
    {
        var (world, engine, _) = BuildWorld(1735);
        
        AdvanceToMonth(world, engine, 2);
        
        // Submit all 5 memorials
        world.Commands.Enqueue(new SubmitMemorialCommand("zhang_juzheng_hushang_linong"));
        world.Commands.Enqueue(new SubmitMemorialCommand("gao_gong_xushang_tongqian"));
        world.Commands.Enqueue(new SubmitMemorialCommand("mu_tianyan_kaihai_yucai_shu"));
        world.Commands.Enqueue(new SubmitMemorialCommand("qian_bingdian_yinshou_xiangzhong_ce"));
        world.Commands.Enqueue(new SubmitMemorialCommand("chen_hongmou_chusu_zhenzai_yiju"));
        engine.AdvanceOneDay();
        
        // Total ideology effect: -300 + -200 + -350 + -150 + 100 = -900
        Assert.Equal(-900, world.WealthIdeology.Value);
        
        // Total reputation: 5 * 50 = 250
        Assert.Equal(250, world.Reputation.ReputationPoints);
        Assert.Equal(5, world.Reputation.MemorialsSubmitted);
    }

    // ===== Metal conservation tests =====

    [Fact]
    public void MetalConservation_AfterMemorialAndTransfers_ErrorStaysZero()
    {
        var (world, engine, house) = BuildWorld(1684);
        
        // Add some copper and silver
        var copperStack = new GoodStack(world.Ids.Next(), CopperIngot, 100000);
        world.Stacks[copperStack.StackId] = copperStack;
        world.Storage.RegisterStack(copperStack, house.HomeWarehouse);
        
        var silverLot = new CurrencyLot(
            world.Ids.Next(),
            QingWenyin,
            new MassMg(50000),
            new PurityBps(9350),
            new PurityBps(650),
            new NominalAmount(QingWenyin, 1));
        world.Lots[silverLot.LotId] = silverLot;
        world.Storage.RegisterLot(silverLot, house.HomeWarehouse);
        
        // Record initial metal totals AFTER adding test stacks/lots
        long initialCopper = world.AuditTotalCopperMg();
        long initialSilver = world.AuditTotalSilverMg();
        
        // Submit a memorial
        AdvanceToMonth(world, engine, 1);
        world.Commands.Enqueue(new SubmitMemorialCommand("mu_tianyan_kaihai_yucai_shu"));
        engine.AdvanceOneDay();
        
        // Run several days to trigger various systems
        for (int i = 0; i < 30; i++)
        {
            engine.AdvanceOneDay();
        }
        
        // Metal conservation error must be strictly 0
        Assert.Equal(0, world.AuditCopperErrorMg(initialCopper));
        Assert.Equal(0, world.AuditSilverErrorMg(initialSilver));
    }

    [Fact]
    public void MetalConservation_AfterReliefBatchTransfer_ErrorStaysZero()
    {
        var (world, engine, house) = BuildWorld(1684);
        
        // Create a relief batch: copper and silver in warehouse
        var reliefCopper = new GoodStack(world.Ids.Next(), CopperIngot, 50000);
        world.Stacks[reliefCopper.StackId] = reliefCopper;
        world.Storage.RegisterStack(reliefCopper, house.HomeWarehouse);
        
        var reliefSilver = new CurrencyLot(
            world.Ids.Next(),
            QingWenyin,
            new MassMg(20000),
            new PurityBps(9350),
            new PurityBps(650),
            new NominalAmount(QingWenyin, 1));
        world.Lots[reliefSilver.LotId] = reliefSilver;
        world.Storage.RegisterLot(reliefSilver, house.HomeWarehouse);
        
        // Record initial metal totals AFTER adding test stacks/lots
        long initialCopper = world.AuditTotalCopperMg();
        long initialSilver = world.AuditTotalSilverMg();
        
        // Transfer relief to a customs location (simulating donation/relief)
        var customs = new StorageLocation(StorageKind.Warehouse, "customs_relief");
        world.Storage.TransferStack(reliefCopper.StackId, customs);
        world.Storage.TransferLot(reliefSilver.LotId, customs);
        
        // Run several days
        for (int i = 0; i < 30; i++)
        {
            engine.AdvanceOneDay();
        }
        
        // Metal conservation error must be strictly 0
        Assert.Equal(0, world.AuditCopperErrorMg(initialCopper));
        Assert.Equal(0, world.AuditSilverErrorMg(initialSilver));
    }
}