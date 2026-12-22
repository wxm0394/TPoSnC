using SilverCopper.CoreSim.Calendar;
using Xunit;

namespace SilverCopper.CoreSim.Tests.Calendar;

public class LunarClockTests
{
    [Fact]
    public void Clock_StartsAtEpoch()
    {
        var cal = LunarCalendar.Load();
        var clock = new LunarClock(cal, 1645);
        Assert.Equal(0, clock.Tick);
        Assert.Equal(1645, clock.CurrentDate.Year);
        Assert.Equal(1, clock.CurrentDate.Month);
        Assert.False(clock.CurrentDate.IsLeap);
        Assert.Equal(1, clock.CurrentDate.Day);
    }

    [Fact]
    public void Clock_AdvanceOneDay_IncrementsTickAndDay()
    {
        var cal = LunarCalendar.Load();
        var clock = new LunarClock(cal, 1645);
        clock.AdvanceOneDay();
        Assert.Equal(1, clock.Tick);
        Assert.Equal(2, clock.CurrentDate.Day);
    }

    [Fact]
    public void Clock_AdvanceAcrossMonthBoundary()
    {
        var cal = LunarCalendar.Load();
        var clock = new LunarClock(cal, 1645);
        var firstMonth = cal.MonthsOfYear(1645)[0];
        var secondMonth = cal.MonthsOfYear(1645)[1];

        // Advance through the entire first month. After firstMonth.Days advances,
        // tick = firstMonth.Days and we are at day 1 of the second month.
        for (int i = 0; i < firstMonth.Days; i++)
        {
            clock.AdvanceOneDay();
        }

        Assert.Equal(firstMonth.Days, clock.Tick);
        Assert.Equal(secondMonth.Month, clock.CurrentDate.Month);
        Assert.Equal(1, clock.CurrentDate.Day);

        // One more day stays within the second month.
        clock.AdvanceOneDay();
        Assert.Equal(firstMonth.Days + 1, clock.Tick);
        Assert.Equal(2, clock.CurrentDate.Day);
    }

    [Fact]
    public void Clock_Deterministic_SameSeedSameResult()
    {
        var cal = LunarCalendar.Load();
        var a = new LunarClock(cal, 1694);
        var b = new LunarClock(cal, 1694);
        for (int i = 0; i < 100; i++)
        {
            a.AdvanceOneDay();
            b.AdvanceOneDay();
        }

        Assert.Equal(a.Tick, b.Tick);
        Assert.Equal(a.CurrentDate, b.CurrentDate);
    }
}
