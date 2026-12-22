namespace SilverCopper.CoreSim.Currency;

/// <summary>
/// A single batch of currency (silver ingot or copper coin lot).
/// Every lot must reside in exactly one <see cref="Logistics.StorageLocation"/>.
/// There is no global wallet, no spendable balance, and no cross-currency sum.
/// </summary>
public sealed class CurrencyLot
{
    public long LotId { get; }

    public CurrencyId Currency { get; }

    public MassMg Weight { get; private set; }

    public PurityBps SilverPurity { get; }

    public PurityBps CopperPurity { get; }

    public NominalAmount NominalValue { get; private set; }

    /// <summary>
    /// Optional cached appraisal. Must carry <see cref="Appraisal.MarketId"/>
    /// and <see cref="Appraisal.Tick"/>. A stale cache cannot be used for spending
    /// or as a live price for a remote port.
    /// </summary>
    public Appraisal? IntrinsicValue { get; private set; }

    public CurrencyLot(
        long lotId,
        CurrencyId currency,
        MassMg weight,
        PurityBps silverPurity,
        PurityBps copperPurity,
        NominalAmount nominalValue)
    {
        if (lotId < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(lotId), "Lot ID must be non-negative.");
        }

        LotId = lotId;
        Currency = currency;
        Weight = weight;
        SilverPurity = silverPurity;
        CopperPurity = copperPurity;
        NominalValue = nominalValue;
    }

    public void SetAppraisal(Appraisal appraisal) => IntrinsicValue = appraisal;

    public void ClearAppraisal() => IntrinsicValue = null;

    internal void MutateWeight(MassMg weight) => Weight = weight;

    internal void MutateNominal(NominalAmount nominal) => NominalValue = nominal;

    public override string ToString() =>
        $"Lot#{LotId}[{Currency}] w={Weight} Ag={SilverPurity} Cu={CopperPurity} nom={NominalValue}";
}
