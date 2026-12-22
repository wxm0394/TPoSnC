using SilverCopper.CoreSim.Currency;
using Xunit;

namespace SilverCopper.CoreSim.Tests.Currency;

public class LotMergerTests
{
    private static readonly CurrencyId QingWenyin = new("qing_wenyin");
    private static readonly CurrencyId KanEi = new("kan_ei_tsuho");

    private static CurrencyLot MakeLot(long id, CurrencyId currency, long weightMg, int silverBps, int copperBps, long nominal)
    {
        return new CurrencyLot(
            id,
            currency,
            new MassMg(weightMg),
            new PurityBps(silverBps),
            new PurityBps(copperBps),
            new NominalAmount(currency, nominal));
    }

    [Fact]
    public void Merge_SameCurrencySamePurity_Works()
    {
        var a = MakeLot(1, QingWenyin, 10000, 9350, 650, 10);
        var b = MakeLot(2, QingWenyin, 20000, 9350, 650, 20);
        var merged = LotMerger.Merge(a, b, 3);

        Assert.Equal(30000, merged.Weight.Milligrams);
        Assert.Equal(30, merged.NominalValue.Count);
        Assert.Equal(new PurityBps(9350), merged.SilverPurity);
    }

    [Fact]
    public void Merge_DifferentCurrency_Throws()
    {
        var a = MakeLot(1, QingWenyin, 10000, 9350, 650, 10);
        var b = MakeLot(2, KanEi, 20000, 8000, 2000, 20);
        Assert.Throws<InvalidOperationException>(() => LotMerger.Merge(a, b, 3));
    }

    [Fact]
    public void Merge_DifferentPurity_Throws()
    {
        var a = MakeLot(1, QingWenyin, 10000, 9350, 650, 10);
        var b = MakeLot(2, QingWenyin, 20000, 6400, 3600, 20);
        Assert.Throws<InvalidOperationException>(() => LotMerger.Merge(a, b, 3));
    }
}
