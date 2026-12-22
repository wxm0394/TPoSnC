namespace SilverCopper.CoreSim.Currency;

/// <summary>
/// A currency definition loaded from <c>data/currencies/currencies.json</c>.
/// </summary>
public sealed class CurrencyDefinition
{
    public CurrencyId Id { get; }

    public string Name { get; }

    public string Kind { get; }

    public string NominalUnit { get; }

    public long NominalUnitMg { get; }

    public PurityBps DefaultSilverPurity { get; }

    public PurityBps DefaultCopperPurity { get; }

    /// <summary>
    /// Private melt wedge in basis points (0-10000). Applied to intrinsic value before comparing to nominal.
    /// </summary>
    public int PrivateMeltWedgeBps { get; }

    /// <summary>
    /// Melt fire loss in basis points (0-10000). Fraction of copper lost when melting this currency.
    /// </summary>
    public int MeltFireLossBps { get; }

    /// <summary>
    /// Private mint wedge in basis points (0-10000). Applied to nominal value before comparing to intrinsic.
    /// </summary>
    public int PrivateMintWedgeBps { get; }

    /// <summary>
    /// Mint fire loss in basis points (0-10000). Fraction of copper lost when minting this currency.
    /// </summary>
    public int MintFireLossBps { get; }

    /// <summary>
    /// Weight per coin in milligrams for minting this currency. Zero if not mintable.
    /// </summary>
    public long MintCoinWeightMg { get; }

    public int TinBps { get; }

    public CurrencyDefinition(
        CurrencyId id,
        string name,
        string kind,
        string nominalUnit,
        long nominalUnitMg,
        PurityBps defaultSilverPurity,
        PurityBps defaultCopperPurity,
        int privateMeltWedgeBps,
        int meltFireLossBps,
        int privateMintWedgeBps,
        int mintFireLossBps,
        long mintCoinWeightMg,
        int tinBps)
    {
        Id = id;
        Name = name;
        Kind = kind;
        NominalUnit = nominalUnit;
        NominalUnitMg = nominalUnitMg;
        DefaultSilverPurity = defaultSilverPurity;
        DefaultCopperPurity = defaultCopperPurity;
        PrivateMeltWedgeBps = privateMeltWedgeBps;
        MeltFireLossBps = meltFireLossBps;
        PrivateMintWedgeBps = privateMintWedgeBps;
        MintFireLossBps = mintFireLossBps;
        MintCoinWeightMg = mintCoinWeightMg;
        TinBps = tinBps;
    }

    public bool IsSilver => Kind == "silver";

    public bool IsCopper => Kind == "copper";
}
