namespace SilverCopper.CoreSim.Policy;

/// <summary>
/// Wealth Ideology Scale (财观念刻度): -1000 (厚商利农) to +1000 (重农抑商).
/// Driven by rice prices, silver scarcity, and memorial submissions.
/// </summary>
public sealed class WealthIdeologyScale
{
    public int Value { get; private set; } = 0; // -1000 to +1000
    public int RicePriceMgPerShi { get; private set; } = 2000; // mg copper per shi
    public int SilverScarcityIndex { get; private set; } = 0; // 0-1000

    /// <summary>
    /// Updates the ideology scale based on current economic conditions.
    /// Called monthly.
    /// </summary>
    public void Update(int ricePriceMgPerShi, int silverScarcityIndex)
    {
        RicePriceMgPerShi = ricePriceMgPerShi;
        SilverScarcityIndex = silverScarcityIndex;

        // Base drift: high rice price -> pro-agriculture (positive, 粟帛为财), low rice price -> pro-merchant (negative, 金银为财/谷贱伤农)
        int drift = 0;

        // Rice price effect: >3000 mg/shi = famine/shortage -> pro-agriculture (positive)
        if (ricePriceMgPerShi > 3000)
        {
            drift += (ricePriceMgPerShi - 3000) / 100;
        }
        else if (ricePriceMgPerShi < 1500)
        {
            drift -= (1500 - ricePriceMgPerShi) / 100;
        }

        // Silver scarcity effect: >500 = scarce -> pro-merchant
        if (silverScarcityIndex > 500)
        {
            drift -= (silverScarcityIndex - 500) / 50;
        }
        else if (silverScarcityIndex < 200)
        {
            drift += (200 - silverScarcityIndex) / 50;
        }

        // Apply drift with damping
        Value = Math.Clamp(Value + drift, -1000, 1000);
    }

    /// <summary>
    /// Applies a memorial's effect on the ideology scale.
    /// </summary>
    public void ApplyMemorialEffect(int effect)
    {
        Value = Math.Clamp(Value + effect, -1000, 1000);
    }

    /// <summary>
    /// Returns the Chinese label for the current ideology position.
    /// </summary>
    public string GetLabel()
    {
        if (Value <= -700) return "极厚商";
        if (Value <= -400) return "厚商利农";
        if (Value <= -100) return "偏商";
        if (Value <= 100) return "中庸";
        if (Value <= 400) return "偏农";
        if (Value <= 700) return "重农抑商";
        return "极重农";
    }

    /// <summary>
    /// Returns a description of the current ideology.
    /// </summary>
    public string GetDescription()
    {
        return Value switch
        {
            <= -700 => "主张彻底开海通商，商利即国利，铜钱自由铸造。",
            <= -400 => "主张宽商利农，减轻商税，鼓励海外贸易引入白银铜料。",
            <= -100 => "倾向商业自由，认为适度放宽管制可活跃经济。",
            <= 100 => "主张农商平衡，不偏不倚，随时调整。",
            <= 400 => "倾向抑商重农，认为商业投机有害农本。",
            <= 700 => "主张重农抑商，严控海禁，限制铜钱外流。",
            _ => "主张极端重农，彻底禁海，铜钱专营，商人末流。"
        };
    }
}
