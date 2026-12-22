using SilverCopper.CoreSim.Currency;
using Xunit;

namespace SilverCopper.CoreSim.Tests.Currency;

public class PurityBpsTests
{
    [Theory]
    [InlineData(-1)]
    [InlineData(10001)]
    public void PurityBps_RejectsOutOfRange(int bps)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new PurityBps(bps));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2000)]
    [InlineData(9350)]
    [InlineData(10000)]
    public void PurityBps_AcceptsInRange(int bps)
    {
        Assert.Equal(bps, new PurityBps(bps).Bps);
    }

    [Fact]
    public void PurityBps_Equality_ComparesBps()
    {
        Assert.Equal(new PurityBps(9350), new PurityBps(9350));
        Assert.NotEqual(new PurityBps(9350), new PurityBps(6400));
    }
}
