using SilverCopper.CoreSim.Currency;
using SilverCopper.CoreSim.Logistics;
using SilverCopper.CoreSim.Markets;

namespace SilverCopper.CoreSim.Simulation;

/// <summary>
/// Private melt and mint system (ARCHITECTURE.md §4.4, §11 Step 6).
/// Runs at most one melt round and one mint round per market node per tick.
/// Only processes copper-currency lots and copper_ingot stacks at Warehouse
/// locations (not MarketCounter escrow). Silver currencies are immune.
///
/// The ruler is <see cref="MarketNode.CopperMgPerWen"/>: how many milligrams of
/// pure copper one wen buys at this node.
///   - Melt is profitable when a coin's intrinsic copper mass, after the melt wedge,
///     exceeds its nominal face value in copper terms:
///         pureCu * (10000 - meltWedge) > nominalWen * CopperMgPerWen * 10000
///   - Mint is profitable when a coin's nominal face value in copper terms, after
///     the mint wedge, exceeds the copper consumed:
///         nominalWen * CopperMgPerWen * (10000 - mintWedge) > pureCu * 10000
///   Both comparisons use Int128 cross-multiplication to avoid overflow and truncation.
/// </summary>
public static class PrivateMintMeltSystem
{
    /// <summary>
    /// Precomputed copper lot candidate for melt evaluation.
    /// All fields are node-independent except the melt condition which uses node.CopperMgPerWen.
    /// </summary>
    private readonly struct CopperLotCandidate
    {
        public readonly long LotId;
        public readonly long PureCuMg;
        public readonly long NominalWen;
        public readonly int MeltWedgeBps;
        public readonly int MeltFireLossBps;
        public readonly StorageLocation Location;
        public readonly CurrencyId Currency;

        public CopperLotCandidate(
            long lotId,
            long pureCuMg,
            long nominalWen,
            int meltWedgeBps,
            int meltFireLossBps,
            StorageLocation location,
            CurrencyId currency)
        {
            LotId = lotId;
            PureCuMg = pureCuMg;
            NominalWen = nominalWen;
            MeltWedgeBps = meltWedgeBps;
            MeltFireLossBps = meltFireLossBps;
            Location = location;
            Currency = currency;
        }
    }

    /// <summary>
    /// Precomputed copper_ingot stack candidate for mint evaluation.
    /// All fields are node-independent except the mint condition which uses node.CopperMgPerWen.
    /// </summary>
    private readonly struct CopperStackCandidate
    {
        public readonly long StackId;
        public readonly long PureCopperMg;
        public readonly long WenMinted;
        public readonly long FireLossMg;
        public readonly long RemainderMg;
        public readonly StorageLocation Location;
        public readonly int MintWedgeBps;
        public readonly long CopperPerWen;

        public CopperStackCandidate(
            long stackId,
            long pureCopperMg,
            long wenMinted,
            long fireLossMg,
            long remainderMg,
            StorageLocation location,
            int mintWedgeBps,
            long copperPerWen)
        {
            StackId = stackId;
            PureCopperMg = pureCopperMg;
            WenMinted = wenMinted;
            FireLossMg = fireLossMg;
            RemainderMg = remainderMg;
            Location = location;
            MintWedgeBps = mintWedgeBps;
            CopperPerWen = copperPerWen;
        }
    }

    /// <summary>
    /// Runs one melt round and one mint round for ALL market nodes in a single pass.
    /// Precomputes copper lot and stack candidates once per tick, then iterates nodes
    /// against the precomputed lists. This reduces complexity from O(nodes × lots) to
    /// O(lots + nodes × copper_lots) per tick.
    /// </summary>
    public static void RunAll(
        IReadOnlyList<MarketNode> nodes,
        WorldState world,
        CurrencyCatalog catalog)
    {
        // Precompute copper lot candidates (node-independent values)
        var lotCandidates = new List<CopperLotCandidate>();
        foreach (var location in world.Storage.LocationsWithLots)
        {
            if (location.Kind != StorageKind.Warehouse)
            {
                continue;
            }

            foreach (var lotId in world.Storage.GetLotsAt(location))
            {
                if (!world.Lots.TryGetValue(lotId, out var lot))
                {
                    continue;
                }

                if (!IsCopperCurrency(lot.Currency))
                {
                    continue;
                }

                var def = catalog.Get(lot.Currency);
                int meltWedgeBps = (lot.Currency.Value == "qianlong_qingqian" && world.PolicyState.QianlongPrivateMeltWedgeBpsOverride >= 0)
                    ? world.PolicyState.QianlongPrivateMeltWedgeBpsOverride
                    : (world.PolicyState.PrivateMeltWedgeBpsOverride >= 0
                        ? world.PolicyState.PrivateMeltWedgeBpsOverride
                        : def.PrivateMeltWedgeBps);

                if (meltWedgeBps <= 0)
                {
                    continue;
                }

                // Pure copper mass and nominal wen are node-independent
                long pureCuMg = CurrencyAppraiser.PureCopperMg(lot);
                long nominalWen = lot.NominalValue.Count;

                lotCandidates.Add(new CopperLotCandidate(
                    lotId,
                    pureCuMg,
                    nominalWen,
                    meltWedgeBps,
                    def.MeltFireLossBps,
                    location,
                    lot.Currency));
            }
        }

        // Precompute copper_ingot stack candidates (node-independent values)
        var stackCandidates = new List<CopperStackCandidate>();
        var mintDef = catalog.Get(new CurrencyId("private_small_cash"));
        int mintWedgeBps = world.PolicyState.PrivateMintWedgeBpsOverride >= 0
            ? world.PolicyState.PrivateMintWedgeBpsOverride
            : mintDef.PrivateMintWedgeBps;

        bool canMint = mintWedgeBps > 0 && mintDef.MintCoinWeightMg > 0;
        long copperPerWen = canMint ? mintDef.MintCoinWeightMg * mintDef.DefaultCopperPurity.Bps / 10000 : 0;

        if (canMint)
        {
            foreach (var location in world.Storage.LocationsWithStacks)
            {
                if (location.Kind != StorageKind.Warehouse)
                {
                    continue;
                }

                foreach (var stackId in world.Storage.GetStacksAt(location))
                {
                    if (!world.Stacks.TryGetValue(stackId, out var stack) || stack.Good.Value != "copper_ingot")
                    {
                        continue;
                    }

                    long pureCopperMg = stack.Quantity * stack.QualityBps / 10000;
                    long fireLossMg = pureCopperMg * mintDef.MintFireLossBps / 10000;
                    long availableCopperMg = pureCopperMg - fireLossMg;
                    long wenMinted = availableCopperMg / copperPerWen;
                    long remainderMg = availableCopperMg % copperPerWen;

                    if (wenMinted <= 0)
                    {
                        continue;
                    }

                    stackCandidates.Add(new CopperStackCandidate(
                        stackId,
                        pureCopperMg,
                        wenMinted,
                        fireLossMg,
                        remainderMg,
                        location,
                        mintWedgeBps,
                        copperPerWen));
                }
            }
        }

        // Iterate nodes in PortId order (deterministic)
        foreach (var node in nodes)
        {
            if (node.CopperMgPerWen <= 0)
            {
                continue;
            }

            // Melt round: find first eligible copper lot
            var (newStack, newStackLoc) = RunMeltRoundForNode(node, world, catalog, lotCandidates);

            // If a lot melted, the resulting copper_ingot stack must be visible to this node's mint round
            if (newStack != null && canMint)
            {
                AddStackCandidate(newStack, newStackLoc, mintDef, mintWedgeBps, copperPerWen, stackCandidates);
            }

            // Mint round: find first eligible copper_ingot stack
            RunMintRoundForNode(node, world, stackCandidates, mintDef);
        }
    }

    private static (GoodStack? Stack, StorageLocation Location) RunMeltRoundForNode(
        MarketNode node,
        WorldState world,
        CurrencyCatalog catalog,
        List<CopperLotCandidate> candidates)
    {
        foreach (var candidate in candidates)
        {
            // Skip if lot was already melted by a previous node this tick
            if (!world.Lots.ContainsKey(candidate.LotId))
            {
                continue;
            }

            // Melt condition: pureCu * (10000 - wedge) > nominalWen * CopperMgPerWen * 10000
            Int128 meltLhs = (Int128)candidate.PureCuMg * (10000 - candidate.MeltWedgeBps);
            Int128 meltRhs = (Int128)candidate.NominalWen * node.CopperMgPerWen * 10000;

            if (meltLhs > meltRhs)
            {
                // Melt this lot - need to re-fetch the lot for MeltLot
                if (world.Lots.TryGetValue(candidate.LotId, out var lot))
                {
                    var def = catalog.Get(candidate.Currency);
                    return MeltLot(lot, def, candidate.Location, world);
                }
            }
        }

        return (null, default);
    }

    private static void RunMintRoundForNode(
        MarketNode node,
        WorldState world,
        List<CopperStackCandidate> candidates,
        CurrencyDefinition mintDef)
    {
        foreach (var candidate in candidates)
        {
            // Skip if stack was already minted by a previous node this tick
            if (!world.Stacks.ContainsKey(candidate.StackId))
            {
                continue;
            }

            // Mint condition: nominalWen * CopperMgPerWen * (10000 - mintWedge) > pureCu * 10000
            Int128 mintLhs = (Int128)candidate.WenMinted * node.CopperMgPerWen * (10000 - candidate.MintWedgeBps);
            Int128 mintRhs = (Int128)candidate.PureCopperMg * 10000;

            if (mintLhs > mintRhs)
            {
                // Mint this stack - need to re-fetch the stack for MintStack
                if (world.Stacks.TryGetValue(candidate.StackId, out var stack))
                {
                    MintStack(stack, mintDef, candidate.WenMinted, candidate.FireLossMg, candidate.RemainderMg, candidate.Location, world);
                    return; // Only one mint per node per tick
                }
            }
        }
    }

    private static (GoodStack Stack, StorageLocation Location) MeltLot(
        CurrencyLot lot,
        CurrencyDefinition def,
        StorageLocation loc,
        WorldState world)
    {
        long pureCopperMg = CurrencyAppraiser.PureCopperMg(lot);
        long fireLossMg = pureCopperMg * def.MeltFireLossBps / 10000;
        long outputCopperMg = pureCopperMg - fireLossMg;

        // Record losses
        world.MetalAudit.RecordMeltFireLoss(fireLossMg);

        // Remove the lot
        world.Storage.UnregisterLot(lot.LotId);
        world.Lots.Remove(lot.LotId);

        // Create copper_ingot GoodStack at same location
        var copperStack = new GoodStack(
            world.Ids.Next(),
            new GoodId("copper_ingot"),
            outputCopperMg,
            10000); // Pure copper

        world.Stacks[copperStack.StackId] = copperStack;
        world.Storage.RegisterStack(copperStack, loc);

        return (copperStack, loc);
    }

    private static void AddStackCandidate(
        GoodStack stack,
        StorageLocation location,
        CurrencyDefinition mintDef,
        int mintWedgeBps,
        long copperPerWen,
        List<CopperStackCandidate> stackCandidates)
    {
        if (stack.Good.Value != "copper_ingot") return;
        long pureCopperMg = stack.Quantity * stack.QualityBps / 10000;
        long fireLossMg = pureCopperMg * mintDef.MintFireLossBps / 10000;
        long availableCopperMg = pureCopperMg - fireLossMg;
        long wenMinted = availableCopperMg / copperPerWen;
        long remainderMg = availableCopperMg % copperPerWen;

        if (wenMinted <= 0) return;

        stackCandidates.Add(new CopperStackCandidate(
            stack.StackId,
            pureCopperMg,
            wenMinted,
            fireLossMg,
            remainderMg,
            location,
            mintWedgeBps,
            copperPerWen));
    }

    private static void MintStack(
        GoodStack stack,
        CurrencyDefinition mintDef,
        long wenMinted,
        long fireLossMg,
        long remainderMg,
        StorageLocation loc,
        WorldState world)
    {
        // Record losses
        world.MetalAudit.RecordMintLoss(fireLossMg);
        world.MetalAudit.RecordRemainder(remainderMg);

        // Consume the copper_ingot stack
        world.Storage.UnregisterStack(stack.StackId);
        world.Stacks.Remove(stack.StackId);

        // Create the minted lot
        long weightMg = wenMinted * mintDef.MintCoinWeightMg;
        var lot = new CurrencyLot(
            world.Ids.Next(),
            new CurrencyId("private_small_cash"),
            new MassMg(weightMg),
            new PurityBps(0),
            new PurityBps(mintDef.DefaultCopperPurity.Bps),
            new NominalAmount(new CurrencyId("private_small_cash"), wenMinted));

        world.Lots[lot.LotId] = lot;
        world.Storage.RegisterLot(lot, loc);
    }

    private static bool IsCopperCurrency(CurrencyId id)
    {
        string v = id.Value;
        return v.StartsWith("qing_zhizhi") ||
               v.StartsWith("qianlong") ||
               v.StartsWith("private_small") ||
               v.StartsWith("kan_ei");
    }
}
