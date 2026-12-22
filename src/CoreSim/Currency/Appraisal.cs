namespace SilverCopper.CoreSim.Currency;

/// <summary>
/// An appraisal record: the result of evaluating a <see cref="CurrencyLot"/>
/// at a specific market on a specific tick. This is NOT a spendable balance.
/// The cache on a lot must carry <see cref="MarketId"/> and <see cref="Tick"/>.
/// </summary>
public readonly struct Appraisal
{
    public string MarketId { get; }

    public long Tick { get; }

    public NominalAmount Nominal { get; }

    /// <summary>Intrinsic value expressed as equivalent copper mass (mg).</summary>
    public MassMg IntrinsicCopperMass { get; }

    /// <summary>Intrinsic value expressed as equivalent silver mass (mg).</summary>
    public MassMg IntrinsicSilverMass { get; }

    public Appraisal(
        string marketId,
        long tick,
        NominalAmount nominal,
        MassMg intrinsicCopperMass,
        MassMg intrinsicSilverMass)
    {
        if (string.IsNullOrWhiteSpace(marketId))
        {
            throw new ArgumentException("Market ID must not be empty.", nameof(marketId));
        }

        MarketId = marketId;
        Tick = tick;
        Nominal = nominal;
        IntrinsicCopperMass = intrinsicCopperMass;
        IntrinsicSilverMass = intrinsicSilverMass;
    }

    public bool IsStaleAt(long currentTick) => Tick != currentTick;

    public override string ToString() =>
        $"Appraisal[{MarketId}@{Tick}] nominal={Nominal} copper={IntrinsicCopperMass} silver={IntrinsicSilverMass}";
}
