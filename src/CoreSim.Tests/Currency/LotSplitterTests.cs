using SilverCopper.CoreSim.Currency;
using Xunit;

namespace SilverCopper.CoreSim.Tests.Currency;

public class LotSplitterTests
{
    private static readonly CurrencyId QingWenyin = new("qing_wenyin");

    private static CurrencyLot MakeLot(long id, long weightMg, long nominal)
    {
        return new CurrencyLot(
            id,
            QingWenyin,
            new MassMg(weightMg),
            new PurityBps(9350),
            new PurityBps(650),
            new NominalAmount(QingWenyin, nominal));
    }

    [Fact]
    public void Split_ConservesWeightAndNominal()
    {
        var source = MakeLot(1, 37300, 100);
        var (first, second) = LotSplitter.Split(source, 10000, 2);

        Assert.Equal(10000, first.Weight.Milligrams);
        Assert.Equal(27300, second.Weight.Milligrams);
        Assert.Equal(100, first.NominalValue.Count + second.NominalValue.Count);
        Assert.Equal(source.SilverPurity, first.SilverPurity);
        Assert.Equal(source.SilverPurity, second.SilverPurity);
        Assert.Equal(source.CopperPurity, first.CopperPurity);
        Assert.Equal(source.CopperPurity, second.CopperPurity);
    }

    [Fact]
    public void Split_RemainderStaysInFirstLot()
    {
        // 100 nominal over 37300 mg: 10000 mg carries floor(100*10000/37300)=26,
        // remainder 74 stays in the second lot.
        var source = MakeLot(1, 37300, 100);
        var (first, second) = LotSplitter.Split(source, 10000, 2);

        Assert.Equal(26, first.NominalValue.Count);
        Assert.Equal(74, second.NominalValue.Count);
    }

    [Fact]
    public void Split_RejectsZeroOrFullWeight()
    {
        var source = MakeLot(1, 37300, 100);
        Assert.Throws<ArgumentOutOfRangeException>(() => LotSplitter.Split(source, 0, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => LotSplitter.Split(source, 37300, 2));
    }
}
