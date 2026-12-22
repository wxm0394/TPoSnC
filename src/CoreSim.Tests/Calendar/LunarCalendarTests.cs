using SilverCopper.CoreSim.Calendar;
using Xunit;

namespace SilverCopper.CoreSim.Tests.Calendar;

public class LunarCalendarTests
{
    [Fact]
    public void Load_LunarMonths_HasCorrectAnchors()
    {
        var cal = LunarCalendar.Load();
        Assert.Equal(1645, cal.FirstYear);
        Assert.Equal(1795, cal.LastYear);

        var months1694 = cal.MonthsOfYear(1694);
        Assert.Contains(months1694, m => m.Month == 5 && m.IsLeap);
        Assert.Contains(months1694, m => m.Month == 5 && !m.IsLeap);

        var months1740 = cal.MonthsOfYear(1740);
        Assert.Contains(months1740, m => m.Month == 6 && m.IsLeap);
        Assert.Contains(months1740, m => m.Month == 6 && !m.IsLeap);
    }

    [Fact]
    public void Load_AllMonthsAre29Or30Days()
    {
        var cal = LunarCalendar.Load();
        for (int year = cal.FirstYear; year <= cal.LastYear; year++)
        {
            foreach (var m in cal.MonthsOfYear(year))
            {
                Assert.Contains(m.Days, new[] { 29, 30 });
            }
        }
    }

    [Fact]
    public void Load_LeapMonthDetection()
    {
        var cal = LunarCalendar.Load();
        Assert.True(cal.IsLeapMonth(1694, 5));
        Assert.False(cal.IsLeapMonth(1694, 6));
        Assert.True(cal.IsLeapMonth(1740, 6));
    }
}
