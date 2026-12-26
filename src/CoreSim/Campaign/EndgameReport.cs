using System.Collections.Generic;
using System.Linq;
using SilverCopper.CoreSim.Navigation;
using SilverCopper.CoreSim.Simulation;

namespace SilverCopper.CoreSim.Campaign;

/// <summary>
/// Three-act endgame report (三幕终局结算):
/// Act 1: 家族账本 (Family Ledger) - total wealth, trade volume, profit
/// Act 2: 货币危机记录 (Currency Crisis Record) - melt/mint events, price crises
/// Act 3: 万国共振蝴蝶效应 (Global Resonance Butterfly Effect) - how player actions
///        affected the global economy across ports.
/// </summary>
public sealed class EndgameReport
{
    public int StartYear { get; }
    public int EndYear { get; }
    public string PlayerIdentityName { get; }
    public IdentityKind IdentityKind { get; }

    // Act 1: Family Ledger
    public long FinalCopperMg { get; set; }
    public long FinalSilverMg { get; set; }
    public long TotalTradeVolumeMg { get; set; }
    public long TotalProfitMg { get; set; }
    public int TotalShipsDeparted { get; set; }
    public int TotalQuotasMet { get; set; }
    public int TotalQuotasMissed { get; set; }

    // Act 2: Currency Crisis Record
    public int TotalMeltEvents { get; set; }
    public int TotalMintEvents { get; set; }
    public long TotalMeltLossMg { get; set; }
    public long TotalMintLossMg { get; set; }
    public int PriceCrisisCount { get; set; }
    public List<string> ActiveHistoricalEvents { get; } = new();

    // Act 3: Global Resonance Butterfly Effect
    public Dictionary<string, long> PortTradeVolumes { get; } = new();
    public Dictionary<string, int> PortVisits { get; } = new();
    public int TotalCaravansTraded { get; set; }
    public string Summary { get; set; } = "";

    public EndgameReport(int startYear, int endYear, string playerIdentityName, IdentityKind identityKind)
    {
        StartYear = startYear;
        EndYear = endYear;
        PlayerIdentityName = playerIdentityName;
        IdentityKind = identityKind;
    }

    /// <summary>
    /// Generates the three-act report text from a world state.
    /// </summary>
    public static EndgameReport Generate(WorldState world, int startYear, int endYear, string playerIdentityName, IdentityKind identityKind)
    {
        var report = new EndgameReport(startYear, endYear, playerIdentityName, identityKind);

        // Act 1: Family Ledger
        report.FinalCopperMg = world.AuditTotalCopperMg();
        report.FinalSilverMg = world.AuditTotalSilverMg();

        if (identityKind == IdentityKind.ImperialMerchant || (world.PlayerIdentity != null && world.PlayerIdentity.MustMeetAnnualCopperQuota))
        {
            report.TotalQuotasMet = world.Reputation.CrisesResolved;
            int totalYearsPassed = endYear - startYear;
            if (totalYearsPassed > 0)
            {
                report.TotalQuotasMissed = System.Math.Max(0, totalYearsPassed - report.TotalQuotasMet);
            }
            if (world.CurrentQuota != null && world.CurrentQuota.IsSettled)
            {
                if (world.CurrentQuota.IsMet && report.TotalQuotasMet == 0)
                {
                    report.TotalQuotasMet = 1;
                }
                else if (!world.CurrentQuota.IsMet && report.TotalQuotasMissed == 0)
                {
                    report.TotalQuotasMissed = 1;
                }
            }
        }

        // Act 2: Currency Crisis Record
        report.TotalMeltLossMg = world.MetalAudit.CopperMeltFireLossMg;
        report.TotalMintLossMg = world.MetalAudit.CopperMintLossMg;

        // Collect active historical events at end year
        var calendar = world.Clock.Calendar;
        var endTick = world.Clock.Tick;
        var activeEvents = world.HistoricalEvents.GetActiveEvents(endTick, calendar);
        foreach (var evt in activeEvents)
        {
            report.ActiveHistoricalEvents.Add($"{evt.Name} ({evt.Year})");
        }

        // Act 3: Global Resonance
        try
        {
            var portCatalog = PortCatalog.Load();
            foreach (var port in portCatalog.All)
            {
                report.PortTradeVolumes[port.Id] = 0;
                report.PortVisits[port.Id] = 0;
            }
        }
        catch
        {
            // fallback if ports data missing
        }

        foreach (var market in world.Markets.Values)
        {
            report.PortTradeVolumes[market.PortId] = 0;
            report.PortVisits[market.PortId] = 0;
        }

        report.Summary = GenerateSummary(report);
        return report;
    }

    /// <summary>
    /// Recomputes the human-readable summary from the report's current property
    /// values. Call this after mutating report properties (e.g. in tests) so the
    /// summary reflects the latest state.
    /// </summary>
    public void RegenerateSummary()
    {
        Summary = GenerateSummary(this);
    }

    /// <summary>
    /// Generates a human-readable summary of the three acts.
    /// </summary>
    private static string GenerateSummary(EndgameReport report)
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"=== 三幕终局结算 ({report.StartYear}-{report.EndYear}) ===");
        sb.AppendLine($"身份: {report.PlayerIdentityName}");
        sb.AppendLine();
        sb.AppendLine("第一幕：家族账本");
        sb.AppendLine($"  最终铜: {report.FinalCopperMg} mg, 最终银: {report.FinalSilverMg} mg");
        sb.AppendLine($"  总贸易量: {report.TotalTradeVolumeMg} mg");
        sb.AppendLine($"  配额完成: {report.TotalQuotasMet}, 配额失败: {report.TotalQuotasMissed}");
        sb.AppendLine();
        sb.AppendLine("第二幕：货币危机记录");
        sb.AppendLine($"  私销事件: {report.TotalMeltEvents}, 私铸事件: {report.TotalMintEvents}");
        sb.AppendLine($"  火耗损失: {report.TotalMeltLossMg} mg, 铸耗损失: {report.TotalMintLossMg} mg");
        sb.AppendLine($"  价格危机次数: {report.PriceCrisisCount}");
        sb.AppendLine();
        sb.AppendLine("第三幕：万国共振蝴蝶效应");
        foreach (var port in report.PortTradeVolumes.Keys.OrderBy(p => p))
        {
            sb.AppendLine($"  {port}: 贸易量 {report.PortTradeVolumes[port]} mg, 访问 {report.PortVisits[port]} 次");
        }
        return sb.ToString();
    }
}
