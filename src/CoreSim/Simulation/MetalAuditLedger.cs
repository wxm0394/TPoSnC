namespace SilverCopper.CoreSim.Simulation;

/// <summary>
/// The metal-conservation audit ledger (ARCHITECTURE.md §4.4). Tracks every
/// milligram of copper that leaves the live lots/stacks due to private melt or
/// private mint, so the total copper in the world is always auditable. Losses are
/// never deducted from any virtual balance.
///
/// Iteration 2A extends the ledger with auditable exogenous sources and sinks so
/// the century-long economy keeps oscillating instead of flattening after ~50 years:
///   - ExogenousCopperInflowMg  : 日本别子/足尾铜山与滇铜产出 (copper enters the world).
///   - ExogenousSilverInflowMg  : 马尼拉美洲白银流入 (silver enters the world).
///   - CopperConsumptionSinkMg  : 民间铜器消耗 (copper leaves the world permanently).
///   - SilverHoardingSinkMg     : 战乱/紧缩期民间地主白银窖藏 (silver leaves the world).
///
/// The conservation identity becomes:
///   初始总金属 + 累计外生注入 == 当前全宇宙流通与库存金属 + 累计火耗 + 累计消费/窖藏汇
/// i.e.  initial + inflow == current + losses + sinks  (error asserted strictly 0 mg).
/// </summary>
public sealed class MetalAuditLedger
{
    /// <summary>Accumulated copper lost to fire during private melt (mg).</summary>
    public long CopperMeltFireLossMg { get; private set; }

    /// <summary>Accumulated copper lost to fire during private mint (mg).</summary>
    public long CopperMintLossMg { get; private set; }

    /// <summary>Accumulated integer-conversion remainder from melt/mint (mg).</summary>
    public long CopperRemainderMg { get; private set; }

    /// <summary>
    /// Accumulated exogenous copper injected into the world (mg): Japanese Besshi/Ashio
    /// mines and Yunnan (滇铜) production. This is a source term in the conservation
    /// identity, so it increases the auditable total.
    /// </summary>
    public long ExogenousCopperInflowMg { get; private set; }

    /// <summary>
    /// Accumulated exogenous silver injected into the world (mg): Manila American silver
    /// inflow. This is a source term in the conservation identity.
    /// </summary>
    public long ExogenousSilverInflowMg { get; private set; }

    /// <summary>
    /// Accumulated copper permanently consumed by civilian bronze/utensil use (mg).
    /// This is a sink term: copper leaves the live lots/stacks and never returns.
    /// </summary>
    public long CopperConsumptionSinkMg { get; private set; }

    /// <summary>
    /// Accumulated silver permanently hoarded by civilian landlords during war/credit
    /// crunches (mg). This is a sink term: silver leaves the live lots and never returns.
    /// </summary>
    public long SilverHoardingSinkMg { get; private set; }

    public void RecordMeltFireLoss(long mg)
    {
        if (mg < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(mg), "Melt fire loss cannot be negative.");
        }

        CopperMeltFireLossMg += mg;
    }

    public void RecordMintLoss(long mg)
    {
        if (mg < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(mg), "Mint loss cannot be negative.");
        }

        CopperMintLossMg += mg;
    }

    public void RecordRemainder(long mg)
    {
        if (mg < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(mg), "Remainder cannot be negative.");
        }

        CopperRemainderMg += mg;
    }

    /// <summary>Records an exogenous copper inflow (source term).</summary>
    public void RecordExogenousCopperInflow(long mg)
    {
        if (mg < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(mg), "Exogenous copper inflow cannot be negative.");
        }

        ExogenousCopperInflowMg += mg;
    }

    /// <summary>Records an exogenous silver inflow (source term).</summary>
    public void RecordExogenousSilverInflow(long mg)
    {
        if (mg < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(mg), "Exogenous silver inflow cannot be negative.");
        }

        ExogenousSilverInflowMg += mg;
    }

    /// <summary>Records a permanent copper consumption sink.</summary>
    public void RecordCopperConsumptionSink(long mg)
    {
        if (mg < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(mg), "Copper consumption sink cannot be negative.");
        }

        CopperConsumptionSinkMg += mg;
    }

    /// <summary>Records a permanent silver hoarding sink.</summary>
    public void RecordSilverHoardingSink(long mg)
    {
        if (mg < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(mg), "Silver hoarding sink cannot be negative.");
        }

        SilverHoardingSinkMg += mg;
    }

    /// <summary>
    /// Total copper that has left the live lots/stacks due to melt and mint.
    /// </summary>
    public long TotalLossMg => CopperMeltFireLossMg + CopperMintLossMg + CopperRemainderMg;

    /// <summary>
    /// Total copper that has left the live lots/stacks permanently (losses + sinks).
    /// </summary>
    public long TotalCopperOutflowMg => TotalLossMg + CopperConsumptionSinkMg;

    /// <summary>
    /// Total silver that has left the live lots/stacks permanently (hoarding sink).
    /// </summary>
    public long TotalSilverOutflowMg => SilverHoardingSinkMg;

    /// <summary>
    /// Restores the ledger from a serialized snapshot (used by WorldStateSerializer).
    /// </summary>
    public void Restore(
        long meltFireLossMg,
        long mintLossMg,
        long remainderMg,
        long exogenousCopperInflowMg,
        long exogenousSilverInflowMg,
        long copperConsumptionSinkMg,
        long silverHoardingSinkMg)
    {
        CopperMeltFireLossMg = meltFireLossMg;
        CopperMintLossMg = mintLossMg;
        CopperRemainderMg = remainderMg;
        ExogenousCopperInflowMg = exogenousCopperInflowMg;
        ExogenousSilverInflowMg = exogenousSilverInflowMg;
        CopperConsumptionSinkMg = copperConsumptionSinkMg;
        SilverHoardingSinkMg = silverHoardingSinkMg;
    }
}
