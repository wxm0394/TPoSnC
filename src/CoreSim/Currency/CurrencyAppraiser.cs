using SilverCopper.CoreSim.Markets;

namespace SilverCopper.CoreSim.Currency;

/// <summary>
/// Appraises a <see cref="CurrencyLot"/> at a specific market node on a specific
/// tick (ARCHITECTURE.md §4.3). The intrinsic value is a metal-mass appraisal, not
/// a spendable balance. The latest appraisal is cached back onto the lot, carrying
/// the market ID and tick so a stale cache cannot be used as a live price.
/// </summary>
public static class CurrencyAppraiser
{
    /// <summary>
    /// Appraises a lot at a market node. Computes the pure copper mass and pure
    /// silver mass from the lot's weight and purities, and caches the result back
    /// onto the lot.
    /// </summary>
    public static Appraisal Appraise(CurrencyLot lot, MarketNode node, long tick)
    {
        long copperMg = lot.Weight.Milligrams * lot.CopperPurity.Bps / 10000;
        long silverMg = lot.Weight.Milligrams * lot.SilverPurity.Bps / 10000;

        var appraisal = new Appraisal(
            node.PortId,
            tick,
            lot.NominalValue,
            new MassMg(copperMg),
            new MassMg(silverMg));

        lot.SetAppraisal(appraisal);
        return appraisal;
    }

    /// <summary>
    /// Computes the pure copper mass (mg) of a lot without caching.
    /// </summary>
    public static long PureCopperMg(CurrencyLot lot) =>
        lot.Weight.Milligrams * lot.CopperPurity.Bps / 10000;
}
