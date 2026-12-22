using SilverCopper.CoreSim.Currency;
using Xunit;

namespace SilverCopper.CoreSim.Tests.Currency;

public class NominalAmountTests
{
    private static readonly CurrencyId QingWenyin = new("qing_wenyin");
    private static readonly CurrencyId KanEi = new("kan_ei_tsuho");

    [Fact]
    public void NominalAmount_Add_SameCurrency_Works()
    {
        var a = new NominalAmount(QingWenyin, 10);
        var b = new NominalAmount(QingWenyin, 5);
        Assert.Equal(new NominalAmount(QingWenyin, 15), a + b);
    }

    [Fact]
    public void NominalAmount_Add_DifferentCurrency_Throws()
    {
        var a = new NominalAmount(QingWenyin, 10);
        var b = new NominalAmount(KanEi, 5);
        Assert.Throws<InvalidOperationException>(() => a + b);
    }

    [Fact]
    public void NominalAmount_Subtract_DifferentCurrency_Throws()
    {
        var a = new NominalAmount(QingWenyin, 10);
        var b = new NominalAmount(KanEi, 5);
        Assert.Throws<InvalidOperationException>(() => a - b);
    }

    [Fact]
    public void NominalAmount_Subtract_MoreThanAvailable_Throws()
    {
        var a = new NominalAmount(QingWenyin, 3);
        var b = new NominalAmount(QingWenyin, 5);
        Assert.Throws<InvalidOperationException>(() => a - b);
    }

    [Fact]
    public void NominalAmount_RejectsNegativeCount()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new NominalAmount(QingWenyin, -1));
    }
}
