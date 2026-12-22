using System;

namespace SilverCopper.CoreSim.Campaign;

/// <summary>
/// Annual copper quota system for Imperial Merchants (内务府官商).
/// Each year, the player must deliver a minimum amount of copper to the imperial treasury.
/// Failure to meet the quota results in penalties; success grants reputation and rewards.
/// </summary>
public sealed class AnnualCopperQuota
{
    public int Year { get; }
    public long RequiredCopperMg { get; private set; }
    public long DeliveredCopperMg { get; private set; }
    public bool IsSettled { get; private set; }
    public bool IsMet => DeliveredCopperMg >= RequiredCopperMg;

    public AnnualCopperQuota(int year, long requiredCopperMg)
    {
        Year = year;
        RequiredCopperMg = requiredCopperMg;
        DeliveredCopperMg = 0;
        IsSettled = false;
    }

    /// <summary>
    /// Records copper delivered to the imperial treasury.
    /// </summary>
    public void RecordDelivery(long copperMg)
    {
        if (IsSettled) return;
        DeliveredCopperMg += copperMg;
    }

    /// <summary>
    /// Settles the quota at year end. Returns true once settlement completes
    /// (regardless of whether the quota was met). Use <see cref="IsMet"/> to
    /// determine whether the quota was actually met.
    /// </summary>
    public bool Settle()
    {
        if (IsSettled) return true;
        IsSettled = true;
        return true;
    }

    /// <summary>
    /// Resets for a new year with a new quota.
    /// </summary>
    public AnnualCopperQuota NextYear(int newYear, long newRequiredCopperMg)
    {
        return new AnnualCopperQuota(newYear, newRequiredCopperMg);
    }

    /// <summary>
    /// Calculates the required copper for a given year.
    /// Base quota: 100,000 mg (100 kg) in 1670, increasing 5% per year.
    /// </summary>
    public static long CalculateRequiredCopperMg(int year)
    {
        const int baseYear = 1670;
        const long baseQuotaMg = 100000; // 100 kg
        const double annualGrowth = 1.05;

        int yearsElapsed = year - baseYear;
        if (yearsElapsed < 0) yearsElapsed = 0;

        return (long)(baseQuotaMg * Math.Pow(annualGrowth, yearsElapsed));
    }
}
