namespace SilverCopper.CoreSim.Currency;

/// <summary>
/// Merges two <see cref="CurrencyLot"/> instances into one. Merging is only allowed
/// when both lots share the same currency AND identical silver and copper purity.
/// Silver ingots of different purity must never be merged into an "average" balance;
/// melting must go through an explicit recipe that accounts for fire loss.
/// </summary>
public static class LotMerger
{
    public static CurrencyLot Merge(CurrencyLot a, CurrencyLot b, long mergedLotId)
    {
        if (a.Currency != b.Currency)
        {
            throw new InvalidOperationException(
                $"Cannot merge lots of different currencies: {a.Currency} and {b.Currency}.");
        }

        if (a.SilverPurity != b.SilverPurity || a.CopperPurity != b.CopperPurity)
        {
            throw new InvalidOperationException(
                "Cannot merge lots with different purity. Melting must go through an explicit recipe.");
        }

        return new CurrencyLot(
            mergedLotId,
            a.Currency,
            a.Weight + b.Weight,
            a.SilverPurity,
            a.CopperPurity,
            a.NominalValue + b.NominalValue);
    }
}
