using System.Collections.Generic;
using SilverCopper.CoreSim.Currency;
using SilverCopper.CoreSim.Navigation;

namespace SilverCopper.CoreSim.Policy;

/// <summary>
/// Mutable policy state that can be modified by historical events.
/// This represents the "authoritative policy knobs" that historical events can twist.
/// </summary>
public sealed class PolicyState
{
    // --- Shinpai / Nagasaki access ---
    public int AnnualShinpaiQuota { get; set; } = 70; // Default: 70 ships/year (1688 limit)
    public long NagasakiCopperExportCapMg { get; set; } = long.MaxValue; // No cap by default
    public bool RequireSeafoodBarterForCopper { get; set; } = false; // 1715 新例

    // --- Copper-first / 先铜后帑 ---
    public int CopperFirstOfficialRatioPct { get; set; } = 60; // 60% official, 40% free
    public int CopperFirstDueDelayDays { get; set; } = 360; // 户部期票到期天数

    // --- Tariffs / Taxes ---
    public int JiangnanTradeFrictionBps { get; set; } = 500; // 5% base friction
    public int SilkExportTaxBps { get; set; } = 200; // 2% base

    // --- Currency minting rules (referenced by CurrencyDefinition but can be overridden) ---
    public int QingStandardCashWeightMg { get; set; } = 5222; // 1.4 qian = 5222mg (1684: 3730mg/1.0 qian, 1702: 5222mg/1.4 qian)
    public int PrivateMeltWedgeBpsOverride { get; set; } = -1; // -1 = use currency def
    public int PrivateMintWedgeBpsOverride { get; set; } = -1;

    // --- Japanese currency mutations ---
    public int GenrokuChoginSilverPurityBpsOverride { get; set; } = -1; // 1695: 6400 bps (Genroku Chogin 64% silver)
    public int HoeiSilverPurityBpsOverride { get; set; } = -1; // 1711: 2000 bps
    public int HoeiCopperPurityBpsOverride { get; set; } = -1; // 1711: 8000 bps

    // --- Qing currency mutations ---
    public int QianlongTinBpsOverride { get; set; } = -1; // 1740: 200 bps (2% tin)
    public int QianlongPrivateMeltWedgeBpsOverride { get; set; } = -1; // 1740: 1200 bps

    // --- Event flags for one-time mutations ---
    public HashSet<string> AppliedEventIds { get; } = new();

    public void ResetToDefaults()
    {
        AnnualShinpaiQuota = 70;
        NagasakiCopperExportCapMg = long.MaxValue;
        RequireSeafoodBarterForCopper = false;
        CopperFirstOfficialRatioPct = 60;
        CopperFirstDueDelayDays = 360;
        JiangnanTradeFrictionBps = 500;
        SilkExportTaxBps = 200;
        QingStandardCashWeightMg = 5222;
        PrivateMeltWedgeBpsOverride = -1;
        PrivateMintWedgeBpsOverride = -1;
        GenrokuChoginSilverPurityBpsOverride = -1;
        HoeiSilverPurityBpsOverride = -1;
        HoeiCopperPurityBpsOverride = -1;
        QianlongTinBpsOverride = -1;
        QianlongPrivateMeltWedgeBpsOverride = -1;
        AppliedEventIds.Clear();
    }
}

/// <summary>
/// A mutation action that a historical event can apply to PolicyState.
/// </summary>
public sealed class PolicyMutation
{
    public string TargetProperty { get; }
    public string Operation { get; } // "set", "add", "multiply"
    public object Value { get; }

    public PolicyMutation(string targetProperty, string operation, object value)
    {
        TargetProperty = targetProperty;
        Operation = operation;
        Value = value;
    }

    public void Apply(PolicyState state)
    {
        var prop = typeof(PolicyState).GetProperty(TargetProperty);
        if (prop is null) return;

        var currentValue = prop.GetValue(state);
        if (currentValue is null) return;
        
        object newValue = Operation switch
        {
            "set" => Value,
            "add" => Convert.ToInt64(currentValue) + Convert.ToInt64(Value),
            "multiply" => (long)(Convert.ToDouble(currentValue) * Convert.ToDouble(Value)),
            _ => currentValue
        };
        
        // Convert to the property's actual type before setting
        var targetType = prop.PropertyType;
        if (targetType == typeof(int))
        {
            newValue = Convert.ToInt32(newValue);
        }
        else if (targetType == typeof(long))
        {
            newValue = Convert.ToInt64(newValue);
        }
        else if (targetType == typeof(bool))
        {
            newValue = Convert.ToBoolean(newValue);
        }
        
        prop.SetValue(state, newValue);
    }
}