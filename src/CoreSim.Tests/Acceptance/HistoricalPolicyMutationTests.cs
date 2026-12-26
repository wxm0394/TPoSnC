using SilverCopper.CoreSim.Calendar;
using SilverCopper.CoreSim.Policy;
using SilverCopper.CoreSim.Simulation;
using Xunit;

namespace SilverCopper.CoreSim.Tests.Acceptance;

/// <summary>
/// Iteration 2B tests: 表3/表4 historical policy mutations.
/// Verifies that the 7 new historical events (1684, 1688, 1695, 1702, 1711, 1715, 1740)
/// correctly mutate PolicyState when they become active in the day tick.
/// </summary>
public class HistoricalPolicyMutationTests
{
    private static (WorldState World, DayTickEngine Engine) BuildWorld(int startYear)
    {
        var cal = LunarCalendar.Load();
        var clock = new LunarClock(cal, startYear);
        var monsoon = SilverCopper.CoreSim.Navigation.MonsoonGraph.Load();
        var upkeep = SilverCopper.CoreSim.Recipes.UpkeepCatalog.Load();
        var ports = SilverCopper.CoreSim.Navigation.PortCatalog.Load();

        var world = new WorldState(clock, monsoon);
        var engine = new DayTickEngine(world, upkeep, ports);
        return (world, engine);
    }

    /// <summary>Advances the world until the clock reaches the given year/month.</summary>
    private static void AdvanceTo(WorldState world, DayTickEngine engine, int year, int month)
    {
        int guard = 0;
        while (guard < 200000 &&
               (world.Clock.CurrentDate.Year < year ||
                (world.Clock.CurrentDate.Year == year && world.Clock.CurrentDate.Month < month)))
        {
            engine.AdvanceOneDay();
            guard++;
        }
    }

    [Fact]
    public void SeaBanRelaxation_1684_ReducesCashWeightTo3730()
    {
        var (world, engine) = BuildWorld(1680);
        Assert.Equal(5222, world.PolicyState.QingStandardCashWeightMg);

        AdvanceTo(world, engine, 1684, 2);
        Assert.Equal(3730, world.PolicyState.QingStandardCashWeightMg);
        Assert.Equal(300, world.PolicyState.JiangnanTradeFrictionBps); // 500 - 200
    }

    [Fact]
    public void JapanShipLimit_1688_SetsShinpaiQuotaAndCopperCap()
    {
        var (world, engine) = BuildWorld(1685);
        Assert.Equal(70, world.PolicyState.AnnualShinpaiQuota);
        Assert.Equal(long.MaxValue, world.PolicyState.NagasakiCopperExportCapMg);

        AdvanceTo(world, engine, 1688, 7);
        Assert.Equal(70, world.PolicyState.AnnualShinpaiQuota);
        Assert.Equal(500000000, world.PolicyState.NagasakiCopperExportCapMg);
    }

    [Fact]
    public void GenrokuRecoinage_1695_SetsGenrokuChoginSilverPurityTo6400()
    {
        var (world, engine) = BuildWorld(1690);
        Assert.Equal(-1, world.PolicyState.GenrokuChoginSilverPurityBpsOverride);

        AdvanceTo(world, engine, 1695, 11);
        Assert.Equal(6400, world.PolicyState.GenrokuChoginSilverPurityBpsOverride);
    }

    [Fact]
    public void CopperCoinRestoration_1702_RestoresWeightAndWedges()
    {
        var (world, engine) = BuildWorld(1680);
        // 1684 event already reduced weight to 3730
        AdvanceTo(world, engine, 1684, 2);
        Assert.Equal(3730, world.PolicyState.QingStandardCashWeightMg);

        AdvanceTo(world, engine, 1702, 4);
        Assert.Equal(5222, world.PolicyState.QingStandardCashWeightMg);
        Assert.Equal(800, world.PolicyState.PrivateMeltWedgeBpsOverride);
        Assert.Equal(1000, world.PolicyState.PrivateMintWedgeBpsOverride);
    }

    [Fact]
    public void HoeiRecoinage_1711_SetsHoeiPurities()
    {
        var (world, engine) = BuildWorld(1708);
        Assert.Equal(-1, world.PolicyState.HoeiSilverPurityBpsOverride);
        Assert.Equal(-1, world.PolicyState.HoeiCopperPurityBpsOverride);

        AdvanceTo(world, engine, 1711, 5);
        Assert.Equal(2000, world.PolicyState.HoeiSilverPurityBpsOverride);
        Assert.Equal(8000, world.PolicyState.HoeiCopperPurityBpsOverride);
    }

    [Fact]
    public void KaichangNewRegulations_1715_RequiresSeafoodBarterAndRaisesSilkTax()
    {
        var (world, engine) = BuildWorld(1712);
        Assert.False(world.PolicyState.RequireSeafoodBarterForCopper);
        Assert.Equal(200, world.PolicyState.SilkExportTaxBps);
        Assert.Equal(70, world.PolicyState.AnnualShinpaiQuota);

        AdvanceTo(world, engine, 1715, 2);
        Assert.True(world.PolicyState.RequireSeafoodBarterForCopper);
        Assert.Equal(500, world.PolicyState.SilkExportTaxBps);
        Assert.Equal(30, world.PolicyState.AnnualShinpaiQuota);
    }

    [Fact]
    public void QianlongCopperTinAlloy_1740_SetsTinAndMeltWedge()
    {
        var (world, engine) = BuildWorld(1737);
        Assert.Equal(-1, world.PolicyState.QianlongTinBpsOverride);
        Assert.Equal(-1, world.PolicyState.QianlongPrivateMeltWedgeBpsOverride);

        AdvanceTo(world, engine, 1740, 7);
        Assert.Equal(200, world.PolicyState.QianlongTinBpsOverride);
        Assert.Equal(1200, world.PolicyState.QianlongPrivateMeltWedgeBpsOverride);
    }

    [Fact]
    public void PolicyMutations_AreAppliedOnlyOnce()
    {
        var (world, engine) = BuildWorld(1680);
        AdvanceTo(world, engine, 1684, 2);
        Assert.Equal(3730, world.PolicyState.QingStandardCashWeightMg);

        // Advance well past the event; the mutation should not re-apply.
        AdvanceTo(world, engine, 1685, 1);
        Assert.Equal(3730, world.PolicyState.QingStandardCashWeightMg);
        Assert.Contains("sea_ban_relaxation", world.PolicyState.AppliedEventIds);
    }

    [Fact]
    public void PolicyMutation_AddOperation_Works()
    {
        var state = new PolicyState();
        var mutation = new PolicyMutation("JiangnanTradeFrictionBps", "add", -200L);
        mutation.Apply(state);
        Assert.Equal(300, state.JiangnanTradeFrictionBps);
    }

    [Fact]
    public void PolicyMutation_SetBool_Works()
    {
        var state = new PolicyState();
        var mutation = new PolicyMutation("RequireSeafoodBarterForCopper", "set", true);
        mutation.Apply(state);
        Assert.True(state.RequireSeafoodBarterForCopper);
    }

    [Fact]
    public void PolicyMutation_UnknownProperty_IsIgnored()
    {
        var state = new PolicyState();
        var mutation = new PolicyMutation("NonExistentProperty", "set", 5L);
        mutation.Apply(state); // Should not throw
        Assert.Equal(5222, state.QingStandardCashWeightMg);
    }

    [Fact]
    public void PolicyState_ResetToDefaults_RestoresAllKnobs()
    {
        var state = new PolicyState();
        state.QingStandardCashWeightMg = 3730;
        state.GenrokuChoginSilverPurityBpsOverride = 6400;
        state.RequireSeafoodBarterForCopper = true;
        state.AppliedEventIds.Add("test_event");

        state.ResetToDefaults();

        Assert.Equal(5222, state.QingStandardCashWeightMg);
        Assert.Equal(-1, state.GenrokuChoginSilverPurityBpsOverride);
        Assert.False(state.RequireSeafoodBarterForCopper);
        Assert.Empty(state.AppliedEventIds);
    }
}
