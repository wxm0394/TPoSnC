# Silver & Copper: The Global Resonance — Engineering Invariants

Product: *Silver & Copper: The Global Resonance*. Code identifier: `SilverCopper`. See `ARCHITECTURE.md` for module explanations. Prohibitions in this file are authoritative. If the two documents conflict, update the documents before writing code—never silently relax rules in implementation.

This file and `.cursorrules` must maintain identical text.

Tech stack: Godot 4 (.NET / C#, TFM `net8.0`) + pure C# simulation core. Modeled on the decoupling of *Victoria 3*, *RimWorld*, and *X4*, while explicitly forbidding their treasury balances, credit points, or global `credits`.

## 1. Headless Core

- `src/CoreSim` is a `Microsoft.NET.Sdk` `net8.0` class library referencing only the BCL. No `using Godot`, no `Godot*` assembly references, no reference to `GodotClient`.
- `src/GodotClient` exclusively owns engine APIs. It collects input into a command queue and reads economic state via snapshots and `MarketIntelCache`.
- Authoritative economic data lives in repository root `data/` and is loaded by `CoreSim`. `.tres` files are never the single source of truth for quotes, monsoon seasons, currencies, or recipes.
- Time is world `Tick` plus the lunar calendar (including leap months). IDs come from world counters. RNG streams live inside the world state.
- Forbidden: `DateTime.Now`, `DateTime.UtcNow`, `Guid.NewGuid()`, unseeded `new Random()`.
- Saves serialize only `CoreSim`'s `WorldState`.
- Acceptance command: headless `dotnet test` advancing a minimal scenario through 50 consecutive lunar years without loading Godot in the test process.

```csharp
// Forbidden in src/CoreSim
using Godot;
var shown = GetNode<Label>("Price").Text;

// Allowed
world.Enqueue(new Sail(shipId, edgeId));
LocalSnapshot snapshot = world.Capture(houseId);
```

Daily tick order is fixed; never mutate economy inside Godot `_Process`:

1. Apply queued commands (including monsoon departure checks).
2. Advance the lunar calendar by one day.
3. Process ship arrivals and deliver onboard intel.
4. Execute recipes.
5. Clear each market node's order book once.
6. Run at most one private-melt round and one private-mint round per node.
7. Apply in-port / at-sea / missed-monsoon upkeep recipes.
8. Emit domain events and permission-scoped snapshots.

Ships already at sea complete their current edge. Monsoon locks reject only ships that have not yet departed.

## 2. Currency Lots

Spendable global money is strictly forbidden—including `PlayerMoney`, `Gold`, `playerGold`, `Treasury`, `Credits`, `Wallet`, `Balance`, and any `float`/`double` currency fields. Storing a "merchant house total wealth" field and deducting from it is also forbidden.

All silver (Qing sycee, Japanese *chōgin*, Spanish silver dollars) and copper coins (Qing *zhiqian*, privately minted *xiaoqian*, *Kan'ei Tsūhō*) are `CurrencyLot` instances with at least:

- `Weight`: `MassMg` (`long` underlying, atomic unit: 1 milligram). Integer conversions in `data/metrology/units.json` are fixed: Qing Kuping tael = `37300` mg (1 tael = 10 mace = 100 candareens; 1 mace = `3730` mg, 1 candareen = `373` mg), Japanese *monme* = `3750` mg (1 *kan* = 1000 *monme* = `3750000` mg), Spanish 8-real legal weight = `27468` mg. No secondary floating-point mass system.
- `SilverPurity`, `CopperPurity`: `PurityBps`, integer basis points `0…10000`.
- `NominalValue`: `NominalAmount` tagged with currency ID. No implicit conversions to `float` / `double` / `decimal` / `int`. Different currencies cannot be added.
- `IntrinsicValue`: an `Appraisal` for a specific market and `Tick`, not a spendable balance. Cached appraisals on a lot must carry `MarketId` and `Tick`.

Every lot resides in exactly one storage location: ship hold, warehouse, market counter, or an in-transit ship's hold. Spending specifies concrete lots. Debt is represented as a `DebtContract`—negative balances are forbidden.

Raw copper and trade goods are `GoodStack`. Never use a commodity named `Silver` or `Copper` as a substitute for `CurrencyLot`.

Splitting preserves purity and conserves mass and nominal value in integers. Silver lots of different purities cannot be merged into an averaged balance; melting must run through an explicit recipe with fire-loss accounting.

Godot coordinates and pixels may use floats, but never write floats back into economic quantities.

```csharp
// Forbidden
float playerMoney = 1200f;
int gold = wallet.Gold;
lot.IntrinsicValue += market.Spot; // marketless, timeless accumulation

// Allowed
Appraisal quote = appraiser.Appraise(lot, nagasaki, world.Tick);
hold.Transfer(lotId, tokanWarehouse);
```

## 3. Private Minting & Melting

Triggers live on market nodes and execute automatically in tick step 6 under identical rules for players and NPCs. Scope is copper coin currencies only. At most one melt round and one mint round per node per tick—never iterate to a fixed point within one tick.

Appraisal runs at that node on that tick and applies **that currency's own** fire-loss / minting wedge configured via `privateMeltWedgeBps` in `data/currencies/currencies.json` (never a global constant). Qianlong blue cash (*qingqian*) has `tinBps = 200` (2% tin) and must have a significantly higher melt wedge than Shunzhi/Kangxi yellow cash.

- Metal intrinsic value > official nominal value → private melt: destroy coins, deposit raw copper (minus fire loss) into the same owner's same storage location.
- Official nominal value > metal intrinsic value → private mint: consume raw copper and inputs, mint lower-grade *xiaoqian* lots in the same location.
- Silver never uses this automatic trigger.

Copper mass must remain fully auditable. Never deduct spreads into a wallet. Customs copper-before-silver requisition (*xiantong-houtang*) is not private melting: it transfers foreign copper `GoodStack` and creates a deferred `DebtContract` (see §7).

## 4. Order Book

Implement a clean bazaarBot2-style `OrderBook` and recipe agents inside `CoreSim`. Do not import the original float-currency library into the simulation core.

Buy orders escrow concrete `CurrencyLot`s. Clearing transfers lots and goods. Agent price beliefs update strictly from delivered intel. In-port upkeep, rations, and smelting are all recipes.

In addition to `CurrencyLot`-for-`GoodStack` settlement, **barter-in-kind (*daibutsugae*)** must be supported: priced using a reference currency (e.g., Japanese *chōgin*) while both escrowed and settled sides are `GoodStack` (raw silk for bar copper or sea cucumber). Reference *chōgin* never enters or leaves the order, and port silver stock stays unchanged. Never convert through a virtual balance. Post-1695 Nagasaki trade follows this path.

## 5. Information Fog

Player UI must never read live remote order-book prices. Remote prices come solely from `MarketIntelCache` entries carrying `ObservedTick`, carrier ship, and `DeliveredTick`.

Intel travels aboard ships and is written to the destination port and owner house only upon arrival. Once departed, entries age and the UI must display their observation date.

Exceptions: a house's own holds and warehouses are always readable; the public order book of the port where an agent is currently docked serves as local quotes. Other houses' holds are hidden by default.

View code must never reference `OrderBook`. The macro map renders only completed voyages and delivered intel.

```csharp
// Forbidden (UI or Bridge remote lookup)
var live = world.Markets[nagasaki].OrderBook.BestAsk;

// Allowed
IntelEntry? intel = house.Intel.TryGet(nagasaki, goodId); // may be stale; carries Timestamp
```

Test gate: remote quotes must not refresh before the carrier ship arrives in port.

## 6. Monsoon Graph

Sea lanes form a directed graph whose open months bind to lunar months. Default China → Nagasaki: lunar months 4–6 (SW monsoon); Nagasaki → China: lunar months 9–11 (NE monsoon), loaded from `data/monsoon/` (never hardcoded in UI).

Open A → B does not imply open B → A. Missed monsoon: `Sail` fails and the ship stays in port paying higher missed-monsoon upkeep recipes (supplies, hull wear, fee lots transferred to port storage). Never use Godot `NavigationServer` for sailing eligibility. Entering Nagasaki also requires a `Shinpai` permit entity in `CoreSim/Policy`.

## 7. View, Policy Mirrors & Addons

`src/GodotClient/Bridge` is the sole client boundary touching `CoreSim` types. Authoritative policy and `Shinpai` state lives in `CoreSim/Policy`. `godot-statecharts` only mirrors state and emits commands. Economic effects from `godot_dialogue_manager` must be commands only; dialogue variables must never hold spendable money.

**Copper-before-silver (*xiantong-houtang*)** is an arrival-triggered mandatory delivery: a configured share of foreign copper `GoodStack` moves to the government warehouse while generating a `DebtContract` (creditor house, debtor customs, target silver lot, `DueTick`). At maturity, real lots transfer out of government storage—never negative balances or "booked unpaid" money fields.

Reserved addon slots (keep empty until integration; never turn addons into a second ledger):

```text
src/GodotClient/addons/inventory-system/       # Ship hold & Tokan grid stowage
src/GodotClient/addons/tau-plot/               # Dual Y-axis silver/copper ratio from intel/local snapshots
src/GodotClient/addons/godot-statecharts/      # View state-machine mirror for Sino-Japanese policy & Shinpai
src/GodotClient/addons/godot_dialogue_manager/ # Statecraft treatises & interpreter negotiations
```

Implementation order: complete `CoreSim` and the 50-year headless test gate first, then build `GodotClient` and `addons/`. Never back-propagate a global money variable from the UI.
