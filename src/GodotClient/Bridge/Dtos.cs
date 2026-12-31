namespace SilverCopper.GodotClient.Bridge;

/// <summary>
/// Read-only snapshot of the lunar clock. Pure primitives; no CoreSim types.
/// </summary>
public sealed record ClockDto(
    int Year,
    int Month,
    bool IsLeap,
    int Day,
    long Tick);

/// <summary>
/// Player identity (Imperial Merchant or Civilian Merchant).
/// </summary>
public sealed record PlayerIdentityDto(
    string Id,
    string Name,
    string Kind, // "ImperialMerchant" or "CivilianMerchant"
    string HomePortId,
    long StartingCapitalMg,
    long StartingSilverMg,
    int AnnualShinpaiQuota,
    bool MustMeetAnnualCopperQuota,
    bool RequiresShinpaiForNagasaki,
    string Description);

/// <summary>
/// Annual copper quota status.
/// </summary>
public sealed record AnnualCopperQuotaDto(
    int Year,
    long RequiredCopperMg,
    long DeliveredCopperMg,
    bool IsSettled,
    bool WasMet);

/// <summary>
/// Four-class reputation (四民声望).
/// </summary>
public sealed record FourClassReputationDto(
    string CurrentClassName,
    long ReputationPoints,
    int TotalTradeVolumeMg,
    int MemorialsSubmitted,
    int CrisesResolved);

/// <summary>
/// Wealth Ideology Scale (财观念刻度).
/// </summary>
public sealed record WealthIdeologyDto(
    int Value, // -1000 to +1000
    string Label,
    string Description,
    int RicePriceMgPerShi,
    int SilverScarcityIndex);

/// <summary>
/// A memorial (经世策论) available for submission.
/// </summary>
public sealed record MemorialDto(
    string Id,
    string Name,
    string Author,
    int Year,
    int IdeologyEffect,
    int ReputationEffect,
    string Description,
    string Content,
    bool IsAvailable);

/// <summary>
/// A single currency lot (batch) as shown in the stowage view. Never merged into
/// a global money total. All masses are integer milligrams.
/// </summary>
public sealed record LotDto(
    long LotId,
    string CurrencyId,
    string CurrencyName,
    long WeightMg,
    int SilverPurityBps,
    int CopperPurityBps,
    long NominalCount,
    string NominalUnit,
    string LocationId);

/// <summary>
/// A single physical good stack (silk, copper ingot, live pigs, provisions...).
/// </summary>
public sealed record GoodStackDto(
    long StackId,
    string GoodId,
    string GoodName,
    long Quantity,
    int QualityBps,
    string LocationId);

/// <summary>
/// A price observation for a port. If the observer is physically present the price
/// is live; otherwise it is a stale intel-cache entry carrying ObservedTick and
/// DeliveredTick so the UI can show the information fog.
/// </summary>
public sealed record PricePointDto(
    string PortId,
    string ItemKey,
    long CopperMgPerWen,
    long ObservedTick,
    long DeliveredTick,
    bool IsLive);

/// <summary>
/// A single domain event line for the event log (arrival intel, private melt/mint,
/// copper-first debt, monsoon rejection, etc.).
/// </summary>
public sealed record EventLogDto(
    long Tick,
    string Text);

/// <summary>
/// A directed monsoon route with its open months, for the macro flow map.
/// </summary>
public sealed record RouteDto(
    string Id,
    string From,
    string To,
    int TravelDays,
    bool RequiresShinpai,
    bool IsOpenThisMonth);

/// <summary>
/// The ship's navigation state for the macro flow map.
/// </summary>
public sealed record ShipDto(
    long ShipId,
    string Name,
    string CurrentPortId,
    bool IsSailing,
    string? EdgeFrom,
    string? EdgeTo,
    int DaysAtSea,
    int TravelDays,
    int GridSlots,
    long MaxCargoMassMg,
    int OccupiedSlots,
    long CurrentCargoMassMg);

/// <summary>
/// A historical crisis event banner for the UI.
/// </summary>
public sealed record CrisisBannerDto(
    string EventId,
    string Name,
    int Year,
    int Month,
    int DurationMonths,
    string Kind,
    double Severity,
    IReadOnlyList<string> AffectedPorts,
    string Notes);

/// <summary>
/// A promissory note / debt contract for 先铜后帑 (Copper First).
/// </summary>
public sealed record DebtContractDto(
    long Id,
    string CreditorHouseName,
    string DebtorOfficeName,
    long PromisedLotId,
    long DueTick,
    long DaysRemaining,
    bool IsSettled,
    bool IsOverdue);

/// <summary>
/// Read-only snapshot of current policy knobs and accumulated audit losses.
/// </summary>
public sealed record PolicySnapshotDto(
    int AnnualShinpaiQuota,
    long NagasakiCopperExportCapMg,
    bool RequireSeafoodBarterForCopper,
    int CopperFirstOfficialRatioPct,
    int QingStandardCashWeightMg,
    int GenrokuChoginSilverPurityBpsOverride,
    int HoeiSilverPurityBpsOverride,
    int QianlongTinBpsOverride,
    int QianlongPrivateMeltWedgeBpsOverride,
    long CumulativeMeltFireLossMg,
    long CumulativeMintLossMg);

/// <summary>
/// Authoritative seasonal monsoon classification derived from data/monsoon/routes.json.
/// </summary>
public enum MonsoonSeasonDto
{
    SummerSouthwest,
    WinterNortheast,
    ClosedDetention,
}

/// <summary>
/// Precomputed per-port presentation metrics so View scripts never hardcode
/// historical purity defaults, quota tiers, or Chinese port labels.
/// </summary>
public sealed record PortViewStateDto(
    string PortId,
    string DisplayName,
    int DisplaySilverPurityBps,
    string DisplaySilverLabel,
    int ExpectedHarborShipCount,
    bool IsNagasakiLockdown,
    bool ShowShinpaiQuota);

/// <summary>
/// Precomputed world-level presentation metadata derived from CoreSim state.
/// </summary>
public sealed record WorldPresentationDto(
    MonsoonSeasonDto MonsoonSeason,
    string MonsoonLabel,
    bool IsCrisisActive,
    IReadOnlyDictionary<string, PortViewStateDto> Ports);

/// <summary>
/// The full read-only snapshot pushed to the view after each day tick. It is
/// cropped by the player house's information-fog permission: remote ports only
/// expose stale intel-cache entries, never live order-book prices.
/// </summary>
public sealed record WorldSnapshotDto(
    ClockDto Clock,
    IReadOnlyList<PricePointDto> Prices,
    IReadOnlyList<LotDto> Lots,
    IReadOnlyList<GoodStackDto> Stacks,
    IReadOnlyList<RouteDto> Routes,
    IReadOnlyList<ShipDto> Ships,
    IReadOnlyList<EventLogDto> Events,
    IReadOnlyList<CrisisBannerDto> CrisisBanners,
    long CopperAuditMg,
    long SilverAuditMg,
    PlayerIdentityDto? PlayerIdentity,
    AnnualCopperQuotaDto? CurrentQuota,
    FourClassReputationDto Reputation,
    WealthIdeologyDto WealthIdeology,
    IReadOnlyList<MemorialDto> AvailableMemorials,
    IReadOnlyList<DebtContractDto> DebtContracts,
    bool IsEndgame,
    PolicySnapshotDto Policy,
    WorldPresentationDto Presentation);
