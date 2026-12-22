using SilverCopper.CoreSim.Currency;
using Xunit;

namespace SilverCopper.CoreSim.Tests.Currency;

public class CurrencyLotTests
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
    public void CurrencyLot_RejectsNegativeLotId()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => MakeLot(-1, 100, 1));
    }

    [Fact]
    public void CurrencyLot_AppraisalCache_CarriesMarketAndTick()
    {
        var lot = MakeLot(1, 37300, 1);
        var appraisal = new Appraisal("nagasaki", 42, lot.NominalValue, new MassMg(1000), new MassMg(2000));
        lot.SetAppraisal(appraisal);

        Assert.NotNull(lot.IntrinsicValue);
        Assert.Equal("nagasaki", lot.IntrinsicValue.Value.MarketId);
        Assert.Equal(42, lot.IntrinsicValue.Value.Tick);
        Assert.False(lot.IntrinsicValue.Value.IsStaleAt(42));
        Assert.True(lot.IntrinsicValue.Value.IsStaleAt(43));
    }

    [Fact]
    public void CurrencyLot_ClearAppraisal_RemovesCache()
    {
        var lot = MakeLot(1, 37300, 1);
        lot.SetAppraisal(new Appraisal("ningbo", 1, lot.NominalValue, new MassMg(1), new MassMg(1)));
        lot.ClearAppraisal();
        Assert.Null(lot.IntrinsicValue);
    }
}
