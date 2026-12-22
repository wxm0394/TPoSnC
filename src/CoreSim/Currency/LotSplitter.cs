namespace SilverCopper.CoreSim.Currency;

/// <summary>
/// Splits a <see cref="CurrencyLot"/> into two lots while conserving weight and
/// nominal value as integers. Purity is preserved unchanged. The remainder of any
/// integer division stays in one of the two resulting lots.
/// </summary>
public static class LotSplitter
{
    /// <summary>
    /// Splits <paramref name="source"/> into two lots. The first lot carries
    /// <paramref name="firstWeight"/>; the second carries the remainder.
    /// Nominal value is split proportionally by weight, with the remainder
    /// (in the currency's smallest official unit) kept in the first lot.
    /// </summary>
    public static (CurrencyLot First, CurrencyLot Second) Split(
        CurrencyLot source,
        long firstWeightMg,
        long nextLotId)
    {
        if (firstWeightMg <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(firstWeightMg), "First lot weight must be positive.");
        }

        if (firstWeightMg >= source.Weight.Milligrams)
        {
            throw new ArgumentOutOfRangeException(
                nameof(firstWeightMg),
                "First lot weight must be strictly less than the source weight.");
        }

        long totalWeight = source.Weight.Milligrams;
        long secondWeightMg = totalWeight - firstWeightMg;

        // Nominal value split proportionally by weight, remainder stays in the first lot.
        long firstNominal = source.NominalValue.Count * firstWeightMg / totalWeight;
        long secondNominal = source.NominalValue.Count - firstNominal;

        var first = new CurrencyLot(
            nextLotId,
            source.Currency,
            new MassMg(firstWeightMg),
            source.SilverPurity,
            source.CopperPurity,
            new NominalAmount(source.Currency, firstNominal));

        var second = new CurrencyLot(
            nextLotId + 1,
            source.Currency,
            new MassMg(secondWeightMg),
            source.SilverPurity,
            source.CopperPurity,
            new NominalAmount(source.Currency, secondNominal));

        return (first, second);
    }
}
