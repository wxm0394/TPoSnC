namespace SilverCopper.CoreSim.Calendar;

/// <summary>
/// A single lunar month definition: its year, month number, leap flag, and
/// integer day count (29 or 30). Loaded from <c>data/calendar/lunar-months.json</c>.
/// </summary>
public readonly struct LunarMonth
{
    public int Year { get; }

    public int Month { get; }

    public bool IsLeap { get; }

    public int Days { get; }

    public LunarMonth(int year, int month, bool isLeap, int days)
    {
        if (days is not (29 or 30))
        {
            throw new ArgumentOutOfRangeException(nameof(days), "Lunar month length must be 29 or 30.");
        }

        Year = year;
        Month = month;
        IsLeap = isLeap;
        Days = days;
    }

    public override string ToString() => $"{Year}年{(IsLeap ? "闰" : "")}{Month}月({Days}日)";
}
