namespace SilverCopper.CoreSim.Calendar;

/// <summary>
/// A date in the Chinese lunisolar calendar: year, month (1..12), whether the
/// month is a leap month, and day (1..29/30). Month order includes leap months.
/// </summary>
public readonly struct LunarDate : IEquatable<LunarDate>
{
    public int Year { get; }

    public int Month { get; }

    public bool IsLeap { get; }

    public int Day { get; }

    public LunarDate(int year, int month, bool isLeap, int day)
    {
        if (month < 1 || month > 12)
        {
            throw new ArgumentOutOfRangeException(nameof(month), "Lunar month must be in 1..12.");
        }

        if (day < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(day), "Lunar day must be positive.");
        }

        Year = year;
        Month = month;
        IsLeap = isLeap;
        Day = day;
    }

    public bool Equals(LunarDate other) =>
        Year == other.Year && Month == other.Month && IsLeap == other.IsLeap && Day == other.Day;

    public override bool Equals(object? obj) => obj is LunarDate other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(Year, Month, IsLeap, Day);

    public static bool operator ==(LunarDate a, LunarDate b) => a.Equals(b);

    public static bool operator !=(LunarDate a, LunarDate b) => !a.Equals(b);

    public override string ToString() =>
        $"{Year}年{(IsLeap ? "闰" : "")}{Month}月{Day}日";
}
