namespace SilverCopper.CoreSim.Campaign;

/// <summary>
/// Four-class reputation system (四民声望): 末流商贾 → 乡里义商 → 士商相混 → 御赐皇商.
/// Reputation is earned through trade volume, memorial submissions, and crisis response.
/// </summary>
public sealed class FourClassReputation
{
    public ReputationClass CurrentClass { get; private set; }
    public long ReputationPoints { get; private set; }
    public long TotalTradeVolumeMgLong { get; private set; }
    public int TotalTradeVolumeMg => (int)Math.Min(TotalTradeVolumeMgLong, int.MaxValue);
    public int MemorialsSubmitted { get; private set; }
    public int CrisesResolved { get; private set; }

    public FourClassReputation()
    {
        CurrentClass = ReputationClass.LowerMerchant;
        ReputationPoints = 0;
        TotalTradeVolumeMgLong = 0;
        MemorialsSubmitted = 0;
        CrisesResolved = 0;
    }

    /// <summary>
    /// Records trade volume and updates reputation points.
    /// </summary>
    public void RecordTrade(long tradeVolumeMg)
    {
        TotalTradeVolumeMgLong += tradeVolumeMg;
        ReputationPoints += tradeVolumeMg / 1000; // 1 point per 1000 mg traded
        UpdateClass();
    }

    /// <summary>
    /// Records a submitted memorial.
    /// </summary>
    public void RecordMemorial()
    {
        MemorialsSubmitted++;
        ReputationPoints += 50; // 50 points per memorial
        UpdateClass();
    }

    /// <summary>
    /// Records a crisis resolved.
    /// </summary>
    public void RecordCrisisResolved()
    {
        CrisesResolved++;
        ReputationPoints += 100; // 100 points per crisis
        UpdateClass();
    }

    /// <summary>
    /// Updates the reputation class based on accumulated points.
    /// </summary>
    private void UpdateClass()
    {
        CurrentClass = ReputationClass.LowerMerchant;
        if (ReputationPoints >= 5000)
        {
            CurrentClass = ReputationClass.ImperialMerchant;
        }
        else if (ReputationPoints >= 2000)
        {
            CurrentClass = ReputationClass.ScholarMerchant;
        }
        else if (ReputationPoints >= 500)
        {
            CurrentClass = ReputationClass.LocalPhilanthropist;
        }
    }

    /// <summary>
    /// Returns the Chinese name of the current reputation class.
    /// </summary>
    public string GetCurrentClassName()
    {
        return CurrentClass switch
        {
            ReputationClass.LowerMerchant => "末流商贾",
            ReputationClass.LocalPhilanthropist => "乡里义商",
            ReputationClass.ScholarMerchant => "士商相混",
            ReputationClass.ImperialMerchant => "御赐皇商",
            _ => "末流商贾"
        };
    }
}

public enum ReputationClass
{
    /// <summary>
    /// 末流商贾: Starting reputation. Low social standing.
    /// </summary>
    LowerMerchant,

    /// <summary>
    /// 乡里义商: Local philanthropist. Recognized in the community.
    /// </summary>
    LocalPhilanthropist,

    /// <summary>
    /// 士商相混: Scholar-merchant. Can interact with the gentry.
    /// </summary>
    ScholarMerchant,

    /// <summary>
    /// 御赐皇商: Imperial merchant. Highest social standing, imperial recognition.
    /// </summary>
    ImperialMerchant
}
