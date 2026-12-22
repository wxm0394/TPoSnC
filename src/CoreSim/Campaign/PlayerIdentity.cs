using System.Linq;

namespace SilverCopper.CoreSim.Campaign;

/// <summary>
/// The player's dual identity: 内务府官商 (Imperial Merchant) vs 江浙民商 (Civilian Merchant).
/// Each identity has different starting conditions, access rights, and reputation paths.
/// </summary>
public sealed class PlayerIdentity
{
    public string Id { get; }
    public string Name { get; }
    public IdentityKind Kind { get; }
    public string StartingPort { get; }
    public long StartingCopperMg { get; }
    public long StartingSilverMg { get; }
    public int StartingShinpaiQuota { get; }
    public bool CanAccessNagasakiDirectly { get; }
    public bool MustMeetAnnualCopperQuota { get; }
    public string Description { get; }

    public PlayerIdentity(
        string id,
        string name,
        IdentityKind kind,
        string startingPort,
        long startingCopperMg,
        long startingSilverMg,
        int startingShinpaiQuota,
        bool canAccessNagasakiDirectly,
        bool mustMeetAnnualCopperQuota,
        string description)
    {
        Id = id;
        Name = name;
        Kind = kind;
        StartingPort = startingPort;
        StartingCopperMg = startingCopperMg;
        StartingSilverMg = startingSilverMg;
        StartingShinpaiQuota = startingShinpaiQuota;
        CanAccessNagasakiDirectly = canAccessNagasakiDirectly;
        MustMeetAnnualCopperQuota = mustMeetAnnualCopperQuota;
        Description = description;
    }
}

public enum IdentityKind
{
    /// <summary>
    /// 内务府官商: Direct access to Nagasaki, must meet annual copper quota,
    /// higher starting capital, imperial backing.
    /// </summary>
    ImperialMerchant,

    /// <summary>
    /// 江浙民商: Must earn shinpai to access Nagasaki, no annual quota,
    /// lower starting capital, civilian reputation path.
    /// </summary>
    CivilianMerchant
}

/// <summary>
/// Catalog of available player identities.
/// </summary>
public static class PlayerIdentityCatalog
{
    public static readonly PlayerIdentity ImperialMerchant = new(
        "imperial_merchant",
        "内务府官商",
        IdentityKind.ImperialMerchant,
        "ningbo_zhapu",
        startingCopperMg: 500000,   // 500 kg
        startingSilverMg: 200000,   // 200 kg
        startingShinpaiQuota: 70,
        canAccessNagasakiDirectly: true,
        mustMeetAnnualCopperQuota: true,
        description: "内务府委派之官商，直通长崎，须完成年度洋铜配额。");

    public static readonly PlayerIdentity CivilianMerchant = new(
        "civilian_merchant",
        "江浙民商",
        IdentityKind.CivilianMerchant,
        "ningbo_zhapu",
        startingCopperMg: 100000,   // 100 kg
        startingSilverMg: 50000,    // 50 kg
        startingShinpaiQuota: 0,
        canAccessNagasakiDirectly: false,
        mustMeetAnnualCopperQuota: false,
        description: "江浙民商，须凭印判入长崎，无年度配额压力，以声望晋升。");

    public static IReadOnlyList<PlayerIdentity> All => new[]
    {
        ImperialMerchant,
        CivilianMerchant
    };

    public static PlayerIdentity Get(string id)
    {
        return All.FirstOrDefault(p => p.Id == id) ?? CivilianMerchant;
    }
}
