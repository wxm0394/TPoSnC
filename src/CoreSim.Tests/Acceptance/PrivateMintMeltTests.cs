using SilverCopper.CoreSim.Agents;
using SilverCopper.CoreSim.Calendar;
using SilverCopper.CoreSim.Currency;
using SilverCopper.CoreSim.Logistics;
using SilverCopper.CoreSim.Markets;
using SilverCopper.CoreSim.Navigation;
using SilverCopper.CoreSim.Recipes;
using SilverCopper.CoreSim.Simulation;
using Xunit;

namespace SilverCopper.CoreSim.Tests.Acceptance;

/// <summary>
/// Acceptance tests for ARCHITECTURE.md §4.4 / §11 Step 6: private melt and mint
/// with metal-conservation audit.
/// </summary>
public class PrivateMintMeltTests
{
    private static readonly CurrencyId Huangqian = new("qing_zhizhi_huangqian");
    private static readonly CurrencyId QianlongQingqian = new("qianlong_qingqian");
    private static readonly CurrencyId PrivateSmallCash = new("private_small_cash");
    private static readonly CurrencyId QingWenyin = new("qing_wenyin");
    private static readonly GoodId CopperIngot = new("copper_ingot");

    private static (WorldState World, DayTickEngine Engine, TradingHouse House) BuildWorld()
    {
        var cal = LunarCalendar.Load();
        var clock = new LunarClock(cal, 1645);
        var monsoon = MonsoonGraph.Load();
        var upkeep = UpkeepCatalog.Load();
        var ports = PortCatalog.Load();

        // Use empty production catalog to avoid interference from production recipes
        var production = new ProductionCatalog();
        var world = new WorldState(clock, monsoon, production);

        var house = new TradingHouse(
            world.Ids.Next(),
            "TestHouse",
            new StorageLocation(StorageKind.Warehouse, "wh_test"));
        world.Houses[house.HouseId] = house;

        var engine = new DayTickEngine(world, upkeep, ports);
        return (world, engine, house);
    }

    private static CurrencyLot MakeCopperLot(
        WorldState world,
        CurrencyId currency,
        long weightMg,
        long nominalWen,
        PurityBps copperPurity)
    {
        var lot = new CurrencyLot(
            world.Ids.Next(),
            currency,
            new MassMg(weightMg),
            new PurityBps(0),
            copperPurity,
            new NominalAmount(currency, nominalWen));
        world.Lots[lot.LotId] = lot;
        world.Storage.RegisterLot(lot, new StorageLocation(StorageKind.Warehouse, "wh_test"));
        return lot;
    }

    private static GoodStack MakeCopperIngotStack(WorldState world, long qtyMg)
    {
        var stack = new GoodStack(world.Ids.Next(), CopperIngot, qtyMg, 10000);
        world.Stacks[stack.StackId] = stack;
        world.Storage.RegisterStack(stack, new StorageLocation(StorageKind.Warehouse, "wh_test"));
        return stack;
    }

    /// <summary>
    /// Test 1: Private melt triggers, fire loss recorded, AuditTotalCopperMg conserved.
    /// Huangqian (privateMeltWedgeBps=300, meltFireLossBps=500, copperPurity=7000)
    /// at CopperMgPerWen=2000 should melt. Because one melt AND one mint run per
    /// node per tick, the melted ingot is then minted into private_small_cash in the
    /// same tick, so the final state is a private_small_cash lot and no ingot stack.
    /// </summary>
    [Fact]
    public void PrivateMelt_Triggers_FireLossRecorded_AuditConserved()
    {
        var (world, engine, house) = BuildWorld();

        // Set copper price: 2000 mg pure copper per wen (expensive copper -> melt profitable)
        var node = world.MarketFor("ningbo_zhapu");
        node.CopperMgPerWen = 2000;

        // Huangqian: weight=370000mg, nominal=100 wen, copperPurity=7000
        // pureCu = 370000 * 7000 / 10000 = 259000 mg
        // nominalInCopperMg = 100 * 2000 = 200000
        // nominalAfterWedge = 200000 * 9700 / 10000 = 194000
        // Melt condition: 259000 > 194000 -> TRUE
        var lot = MakeCopperLot(world, Huangqian, 370000, 100, new PurityBps(7000));

        long totalBefore = world.AuditTotalCopperMg();
        Assert.Equal(259000, totalBefore); // pure copper in the lot

        // Advance one day tick to run melt then mint
        engine.AdvanceOneDay();

        // The huangqian lot should be gone (melted)
        Assert.False(world.Lots.ContainsKey(lot.LotId));

        // Melt fire loss recorded: 259000 * 500 / 10000 = 12950 mg
        Assert.Equal(12950, world.MetalAudit.CopperMeltFireLossMg);

        // The melted ingot (246050 mg) is then minted in the same tick.
        // Mint: pureCu=246050, fireLoss=246050*600/10000=14763,
        // available=231287, copperPerWen=1200, wenMinted=231287/1200=192,
        // remainder=231287%1200=887.
        Assert.Equal(14763, world.MetalAudit.CopperMintLossMg);
        Assert.Equal(887, world.MetalAudit.CopperRemainderMg);

        // Final state: one private_small_cash lot, no ingot stack.
        Assert.Single(world.Lots);
        Assert.Empty(world.Stacks);
        var mintedLot = world.Lots.Values.First();
        Assert.Equal(PrivateSmallCash, mintedLot.Currency);
        Assert.Equal(192, mintedLot.NominalValue.Count);

        // Audit total conserved: 192*3000*4000/10000=230400 (lot) + 12950+14763+887=28600
        // 230400 + 28600 = 259000
        long totalAfter = world.AuditTotalCopperMg();
        Assert.Equal(totalBefore, totalAfter);
    }

    /// <summary>
    /// Test 2: Qianlong qing coin immune to melt due to high wedge (1200 bps).
    /// Same weight/nominal as huangqian but copperPurity=5000, wedge=1200.
    /// At CopperMgPerWen=2200, huangqian melts but qianlong does not.
    /// The melted huangqian ingot is then minted in the same tick.
    /// </summary>
    [Fact]
    public void QianlongQingCoin_ImmuneToMelt_HighWedge()
    {
        var (world, engine, house) = BuildWorld();

        // Set copper price: 2200 mg pure copper per wen
        var node = world.MarketFor("ningbo_zhapu");
        node.CopperMgPerWen = 2200;

        // Huangqian: pureCu = 370000 * 7000 / 10000 = 259000
        // nominalInCopperMg = 100 * 2200 = 220000
        // nominalAfterWedge = 220000 * 9700 / 10000 = 213400
        // 259000 > 213400 -> MELTS
        var huangqianLot = MakeCopperLot(world, Huangqian, 370000, 100, new PurityBps(7000));

        // Qianlong: pureCu = 370000 * 5000 / 10000 = 185000
        // nominalInCopperMg = 100 * 2200 = 220000
        // nominalAfterWedge = 220000 * 8800 / 10000 = 193600
        // 185000 > 193600 -> FALSE (immune)
        var qianlongLot = MakeCopperLot(world, QianlongQingqian, 370000, 100, new PurityBps(5000));

        long totalBefore = world.AuditTotalCopperMg();
        Assert.Equal(259000 + 185000, totalBefore);

        // Advance one day tick
        engine.AdvanceOneDay();

        // Huangqian should have melted
        Assert.False(world.Lots.ContainsKey(huangqianLot.LotId));

        // Qianlong should remain (immune to melt)
        Assert.True(world.Lots.ContainsKey(qianlongLot.LotId));

        // Melt fire loss from huangqian only: 259000 * 500 / 10000 = 12950
        Assert.Equal(12950, world.MetalAudit.CopperMeltFireLossMg);

        // The melted huangqian ingot (246050 mg) is minted in the same tick.
        // Mint: pureCu=246050, fireLoss=14763, available=231287, wenMinted=192, remainder=887.
        Assert.Equal(14763, world.MetalAudit.CopperMintLossMg);
        Assert.Equal(887, world.MetalAudit.CopperRemainderMg);

        // Final state: qianlong lot + one private_small_cash lot, no ingot stack.
        Assert.Equal(2, world.Lots.Count);
        Assert.Empty(world.Stacks);

        // Audit total conserved
        long totalAfter = world.AuditTotalCopperMg();
        Assert.Equal(totalBefore, totalAfter);
    }

    /// <summary>
    /// Regression test for the melt-wedge sign bug: two lots with identical weight
    /// and copper purity (7000 bps) but different privateMeltWedgeBps (300 vs 1200).
    /// At a critical copper price the low-wedge lot melts while the high-wedge lot
    /// stays immune. A higher wedge must make melt HARDER, never easier.
    /// </summary>
    [Fact]
    public void MeltWedge_HigherWedge_IsHarderToMelt_SamePurity()
    {
        var (world, engine, house) = BuildWorld();

        // Critical copper price: 2400 mg pure copper per wen.
        // Both lots: weight=370000, purity=7000 -> pureCu=259000, nominal=100.
        //   Low wedge (300): 259000*9700 = 2,512,300,000 > 100*2400*10000 = 2,400,000,000 -> MELTS
        //   High wedge (1200): 259000*8800 = 2,279,200,000 <= 2,400,000,000 -> IMMUNE
        var node = world.MarketFor("ningbo_zhapu");
        node.CopperMgPerWen = 2400;

        // Low-wedge lot: huangqian (privateMeltWedgeBps=300), purity 7000.
        var lowWedgeLot = MakeCopperLot(world, Huangqian, 370000, 100, new PurityBps(7000));

        // High-wedge lot: qianlong (privateMeltWedgeBps=1200), but override the lot's
        // copper purity to 7000 so the ONLY difference is the wedge.
        var highWedgeLot = MakeCopperLot(world, QianlongQingqian, 370000, 100, new PurityBps(7000));

        long totalBefore = world.AuditTotalCopperMg();
        Assert.Equal(259000 + 259000, totalBefore);

        // Advance one day tick
        engine.AdvanceOneDay();

        // Low-wedge lot melted; high-wedge lot immune.
        Assert.False(world.Lots.ContainsKey(lowWedgeLot.LotId));
        Assert.True(world.Lots.ContainsKey(highWedgeLot.LotId));

        // Melt fire loss from the low-wedge lot only: 259000 * 500 / 10000 = 12950.
        Assert.Equal(12950, world.MetalAudit.CopperMeltFireLossMg);

        // Audit total conserved.
        long totalAfter = world.AuditTotalCopperMg();
        Assert.Equal(totalBefore, totalAfter);
    }

    /// <summary>
    /// Test 3: Private mint triggers, copper conservation verified.
    /// copper_ingot stack: 120000 mg pure copper.
    /// private_small_cash: MintCoinWeightMg=3000, DefaultCopperPurity=4000,
    /// MintFireLossBps=600, PrivateMintWedgeBps=1500.
    /// At CopperMgPerWen=2000, mint should trigger.
    /// </summary>
    [Fact]
    public void PrivateMint_Triggers_CopperConserved()
    {
        var (world, engine, house) = BuildWorld();

        // Set copper price: 2000 mg pure copper per wen (cheap copper -> mint profitable)
        var node = world.MarketFor("ningbo_zhapu");
        node.CopperMgPerWen = 2000;

        // copper_ingot: 120000 mg pure copper
        var stack = MakeCopperIngotStack(world, 120000);

        long totalBefore = world.AuditTotalCopperMg();
        Assert.Equal(120000, totalBefore);

        // Advance one day tick to run mint
        engine.AdvanceOneDay();

        // Stack should be consumed
        Assert.False(world.Stacks.ContainsKey(stack.StackId));

        // One private_small_cash lot created
        Assert.Single(world.Lots);
        var mintedLot = world.Lots.Values.First();
        Assert.Equal(PrivateSmallCash, mintedLot.Currency);

        // Fire loss: 120000 * 600 / 10000 = 7200 mg
        Assert.Equal(7200, world.MetalAudit.CopperMintLossMg);
        Assert.Equal(0, world.MetalAudit.CopperMeltFireLossMg);
        Assert.Equal(0, world.MetalAudit.CopperRemainderMg);

        // copperPerWen = 3000 * 4000 / 10000 = 1200 mg/wen
        // availableCopper = 120000 - 7200 = 112800
        // wenMinted = 112800 / 1200 = 94 wen
        // remainder = 112800 % 1200 = 0
        Assert.Equal(94, mintedLot.NominalValue.Count);
        Assert.Equal(94 * 3000, mintedLot.Weight.Milligrams); // 282000 mg
        Assert.Equal(4000, mintedLot.CopperPurity.Bps);

        // Audit total conserved: 94 * 3000 * 4000/10000 = 112800 (lot) + 7200 (loss) = 120000
        long totalAfter = world.AuditTotalCopperMg();
        Assert.Equal(totalBefore, totalAfter);
    }

    /// <summary>
    /// Test 4: Silver currencies immune to melt/mint; escrowed lots at MarketCounter immune.
    /// </summary>
    [Fact]
    public void SilverAndEscrowed_Immune()
    {
        var (world, engine, house) = BuildWorld();

        var node = world.MarketFor("ningbo_zhapu");
        node.CopperMgPerWen = 1000; // Very expensive copper, would trigger melt if eligible

        // Silver lot at Warehouse - should NOT melt (silver currencies have wedge=0)
        var silverLot = new CurrencyLot(
            world.Ids.Next(),
            QingWenyin,
            new MassMg(37300),
            new PurityBps(9350),
            new PurityBps(650),
            new NominalAmount(QingWenyin, 1));
        world.Lots[silverLot.LotId] = silverLot;
        world.Storage.RegisterLot(silverLot, new StorageLocation(StorageKind.Warehouse, "wh_test"));

        // Copper lot at MarketCounter (escrow) - should NOT melt (not Warehouse)
        var escrowLot = MakeCopperLot(world, Huangqian, 370000, 100, new PurityBps(7000));
        // Move to MarketCounter
        world.Storage.TransferLot(escrowLot.LotId, new StorageLocation(StorageKind.MarketCounter, "escrow_test"));

        long totalBefore = world.AuditTotalCopperMg();
        // AuditTotalCopperMg only counts copper-currency lots (qing_zhizhi, qianlong,
        // private_small, kan_ei). The silver lot "qing_wenyin" is excluded.
        // The escrow huangqian lot is copper currency but at MarketCounter, so it
        // IS counted in the audit (audit counts all copper lots regardless of location).
        Assert.Equal(259000, totalBefore);

        // Advance one day tick
        engine.AdvanceOneDay();

        // Neither should have melted
        Assert.True(world.Lots.ContainsKey(silverLot.LotId));
        Assert.True(world.Lots.ContainsKey(escrowLot.LotId));

        // No copper_ingot stacks created
        Assert.Empty(world.Stacks);

        // No losses recorded
        Assert.Equal(0, world.MetalAudit.CopperMeltFireLossMg);
        Assert.Equal(0, world.MetalAudit.CopperMintLossMg);

        // Audit total unchanged
        long totalAfter = world.AuditTotalCopperMg();
        Assert.Equal(totalBefore, totalAfter);
    }

    /// <summary>
    /// Test 5: One round per node per tick - no oscillation.
    /// Multiple eligible lots at same node: only first melts.
    /// Multiple eligible stacks at same node: only first mints.
    /// </summary>
    [Fact]
    public void OneRoundPerNodePerTick_NoOscillation()
    {
        var (world, engine, house) = BuildWorld();

        var node = world.MarketFor("ningbo_zhapu");
        node.CopperMgPerWen = 2000;

        // Two huangqian lots, both eligible to melt
        var lot1 = MakeCopperLot(world, Huangqian, 370000, 100, new PurityBps(7000));
        var lot2 = MakeCopperLot(world, Huangqian, 370000, 100, new PurityBps(7000));

        // Two copper_ingot stacks, both eligible to mint
        var stack1 = MakeCopperIngotStack(world, 120000);
        var stack2 = MakeCopperIngotStack(world, 120000);

        long totalBefore = world.AuditTotalCopperMg();
        Assert.Equal(259000 + 259000 + 120000 + 120000, totalBefore);

        // Advance one day tick
        engine.AdvanceOneDay();

        // Only ONE lot should have melted (the first one encountered)
        // lot2 remains; one private_small_cash lot created from mint
        Assert.Equal(2, world.Lots.Count); // lot2 + minted private_small_cash

        // Only ONE stack should have been minted (the first one encountered)
        // stack2 remains; one copper_ingot created from melt
        Assert.Equal(2, world.Stacks.Count); // stack2 + new copper_ingot

        // Advance another day tick - second lot and second stack should process
        engine.AdvanceOneDay();

        // Now lot2 should be gone, stack2 should be gone
        // Two private_small_cash lots, two copper_ingot stacks
        Assert.Equal(2, world.Lots.Count);
        Assert.Equal(2, world.Stacks.Count);

        // Audit total still conserved
        long totalAfter = world.AuditTotalCopperMg();
        Assert.Equal(totalBefore, totalAfter);
    }
}