using SilverCopper.CoreSim.Logistics;
using Xunit;

namespace SilverCopper.CoreSim.Tests.Logistics;

public class GoodStackTests
{
    [Fact]
    public void GoodStack_RejectsNegativeQuantity()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new GoodStack(1, new GoodId("raw_silk"), -1));
    }

    [Fact]
    public void GoodStack_RejectsNegativeStackId()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new GoodStack(-1, new GoodId("raw_silk"), 100));
    }

    [Fact]
    public void GoodStack_RejectsOutOfRangeQuality()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new GoodStack(1, new GoodId("raw_silk"), 100, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new GoodStack(1, new GoodId("raw_silk"), 100, 10001));
    }

    [Fact]
    public void GoodStack_DefaultQualityIsFull()
    {
        var stack = new GoodStack(1, new GoodId("raw_silk"), 100);
        Assert.Equal(10000, stack.QualityBps);
    }
}
