using SilverCopper.CoreSim.Currency;
using Xunit;

namespace SilverCopper.CoreSim.Tests.Currency;

public class MassMgTests
{
    [Fact]
    public void MassMg_RejectsNegative()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new MassMg(-1));
    }

    [Fact]
    public void MassMg_Addition_IsIntegerExact()
    {
        var a = new MassMg(37300);
        var b = new MassMg(3730);
        Assert.Equal(41030, (a + b).Milligrams);
    }

    [Fact]
    public void MassMg_Subtraction_IsIntegerExact()
    {
        var a = new MassMg(37300);
        var b = new MassMg(3730);
        Assert.Equal(33570, (a - b).Milligrams);
    }

    [Fact]
    public void MassMg_Equality_ComparesMilligrams()
    {
        Assert.Equal(new MassMg(100), new MassMg(100));
        Assert.NotEqual(new MassMg(100), new MassMg(101));
    }

    [Fact]
    public void MassMg_Comparison_OrdersByMilligrams()
    {
        Assert.True(new MassMg(1) < new MassMg(2));
        Assert.True(new MassMg(2) > new MassMg(1));
    }
}
