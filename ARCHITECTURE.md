# Silver & Copper: The Global Resonance — Architecture Constitution

Product Name: *Silver & Copper: The Global Resonance*.  
Repository folder name `The Poise of Specie and Coin` remains unchanged. Code identifier: `SilverCopper`.

This document is authoritative for module boundaries and design rationale. Prohibitions are governed by root `.cursorrules` (kept in sync with `CLAUDE.md`). If the two conflict, update the documents before coding—never silently relax rules in code.

Decoupling follows *Victoria 3*, *RimWorld*, and *X4*: the authoritative world lives in simulation while the client only observes and issues commands. However, their treasury balances, credit points, and global `credits` are **strictly forbidden**—this game's core gameplay is arbitrage between silver purity and copper coin nominal value.

## 1. Two Layers, One Dependency Direction

```text
GodotClient  ──Commands──▶  CoreSim  ──Snapshots / Intel──▶  GodotClient
     │                         │
     └── Godot 4 .NET          └── net8.0 BCL only
CoreSim.Tests ───────────────▶ CoreSim
```

| Project | SDK | Allowed References |
| --- | --- | --- |
| `src/CoreSim` | `Microsoft.NET.Sdk`, `net8.0` | BCL only. No Godot, no `GodotClient` |
| `src/CoreSim.Tests` | `Microsoft.NET.Sdk`, `net8.0` | `CoreSim` and test framework |
| `src/GodotClient` | `Godot.NET.Sdk` (Godot 4, `net8.0`) | `CoreSim` and Godot |

`CoreSim` must advance 50 game years headlessly via `dotnet test` with zero Godot assemblies in the process reference closure. Authoritative economic data lives in root `data/` (ports, monsoon edges, currencies, metrology, recipes, policies) and is loaded directly by `CoreSim`; Godot `.tres`/`.tscn` files hold presentation only.

## 2. Directory Layout

```text
.
├── ARCHITECTURE.md
├── CLAUDE.md
├── .cursorrules
├── .cursor/rules/                         # headless-core, currency-lots, information-fog, monsoon-graph, godot-view
├── SilverCopper.sln
├── data/                                  # Authoritative data loaded by CoreSim
│   ├── metrology/units.json               # Milligram atom, Kuping tael, monme, Spanish dollar
│   ├── currencies/currencies.json         # Sycee, chōgin, Spanish dollar, zhiqian, qingqian, xiaoqian, Kan'ei
│   ├── calendar/lunar-months.json         # Lunar month lengths & leap months (integer days only)
│   ├── ports/
│   ├── monsoon/                           # Directed edges & open lunar months
│   ├── recipes/                           # Production, stowage loss, port upkeep
│   └── policy/                            # Shinpai permits, sea bans, Nagasaki entry rules
├── src/
│   ├── CoreSim/
│   │   ├── Simulation/                    # Clock, command queue, daily tick, world root
│   │   ├── Calendar/                      # Lunar calendar (with leap months) → monsoon seasons
│   │   ├── Currency/                      # CurrencyLot, appraisal, private mint/melt
│   │   ├── Logistics/                     # Storage locations (ship holds, warehouses, market counters)
│   │   ├── Markets/                       # OrderBook, clearing, recipes
│   │   ├── Intel/                         # MarketIntelCache
│   │   ├── Navigation/                    # MonsoonGraph
│   │   ├── Agents/                        # Merchant houses, ships, docked agents
│   │   ├── Policy/                        # Shinpai, sea bans, copper-before-silver & DebtContract
│   │   ├── Snapshots/                     # Permission-scoped read-only snapshots
│   │   └── Events/                        # Pure C# domain events
│   ├── CoreSim.Tests/
│   └── GodotClient/
│       ├── Bridge/                        # Commands out, snapshots in
│       ├── Controller/
│       ├── View/                          # TokanStowage (2.5D), PriceChart (dual Y), MacroFlowMap
│       └── addons/                        # Presentation & input only (inventory-system, tau-plot, godot-statecharts, godot_dialogue_manager)
```

Namespaces: `SilverCopper.CoreSim.*`, `SilverCopper.GodotClient.*`.

## 3. Runtime Shape & Daily Tick Order

`WorldState` in `CoreSim` is the sole mutable authority. Interactions are strictly **Commands** (`Sail`, `TransferLot`, `PlaceOrder`, `RequestShinpai`) and **Read Models** (immutable snapshots + timestamped `MarketIntelCache`).

- Entity IDs come from a monotonic world counter (no `Guid.NewGuid()`).
- Randomness comes from a persisted seeded stream (no unseeded `Random()`, no `DateTime.Now`/`UtcNow`).
- Strategic clock is the lunar calendar (including leap months); operational clock is monotonic day `Tick` (`long`).
- Saves serialize `WorldState` directly without Godot.

Fixed deterministic daily tick order:
1. Apply queued commands (monsoon departure checks occur here).
2. Advance lunar calendar by 1 day.
3. Process arriving ships and deliver onboard intel to the destination port and owner house.
4. Execute daily recipes (production, repair, rations).
5. Clear each market node's order book once.
6. Run at most one private-melt round and one private-mint round per market node (never iterate to fixed point).
7. Settle in-port and at-sea upkeep (missed-monsoon ships use higher upkeep recipes).
8. Collect domain events and publish observer-scoped snapshots.

Ships already at sea finish their current edge; monsoon locks apply only before departure.

## 4. Byte-Level Currency Model

### 4.1 Lots, Not Balances
Every silver and copper coin unit is a `CurrencyLot` (`Weight: MassMg`, `SilverPurity: PurityBps`, `CopperPurity: PurityBps`, `NominalValue: NominalAmount`, `IntrinsicValue: Appraisal`) located in exactly one storage slot. Global money fields and negative balances are forbidden; debts use `DebtContract`, and raw copper/commodities use `GoodStack`.

### 4.2 Integer Metrology
Atomic mass unit is 1 milligram (`MassMg`, `long`):
| Unit | Milligrams |
| --- | --- |
| `mg` | 1 |
| Qing Kuping candareen (1 tael = 100 fen) | 373 |
| Qing Kuping mace (1 tael = 10 qian) | 3730 |
| Qing Kuping tael | 37300 |
| Japanese *monme* | 3750 |
| Japanese *kan* (1000 *monme*) | 3750000 |
| Spanish silver dollar (8 reales legal weight) | 27468 |

Purity uses integer `PurityBps` (`0…10000`). `NominalAmount` forbids implicit numeric conversions and cross-currency addition. Splitting conserves mass and nominal value in integers; merging requires identical currency and purity (different purities must run through an explicit smelting recipe with fire loss).

### 4.3 IntrinsicValue Is an Appraisal, Not a Wallet
`Appraisal { MarketId, Tick, Nominal, Intrinsic }` depends on a specific port's metal prices on a specific tick. Cached appraisals carry `MarketId` and `Tick` and cannot be spent or treated as live remote quotes.

### 4.4 Private Minting & Melting
Runs automatically on copper coin currencies at tick step 6 for both players and NPCs using per-currency `privateMeltWedgeBps` in `data/currencies/currencies.json`. Post-1740 Qianlong blue cash (`tinBps = 200`, 2% tin) carries a significantly higher melt wedge than earlier yellow cash. Silver lots do not trigger auto-melt. Copper mass is fully auditable; customs copper-before-silver requisition (§8) is tracked separately via `DebtContract`.

## 5. Matching: Clean bazaarBot2 Implementation
`CoreSim/Markets` implements per-node, per-good `OrderBook`s with two explicit settlement modes:
1. **Currency Settlement**: Buyer escrows concrete `CurrencyLot`s; seller delivers `GoodStack`.
2. **Barter-in-Kind (*Daibutsugae*)**: Priced in a reference currency (e.g., *chōgin*) while both sides escrow and settle `GoodStack` (silk for bar copper / sea cucumber), leaving port silver stocks untouched.

## 6. Information Fog
Remote port prices live in `MarketNode` order books for local agents only; player UI reads remote quotes strictly from `MarketIntelCache` (`ObservedTick`, `CarrierAgentId`, `DeliveredTick`). Own holds/warehouses and the currently docked port's public book are locally readable; other houses' holds are hidden.

## 7. Monsoon Graph
Directed `MonsoonGraph` in `CoreSim/Navigation` driven by `data/monsoon/` lunar months (default China → Nagasaki months 4–6 SW; Nagasaki → China months 9–11 NE). Entering Nagasaki also checks `Shinpai` permits in `CoreSim/Policy`.

## 8. Policy Authority & View State Machines
Authoritative Sino-Japanese policy and `Shinpai` lifecycles live in `CoreSim/Policy`. Qing customs **copper-before-silver (*xiantong-houtang*)** forcibly transfers a configured share of arriving foreign copper `GoodStack` to government storage and issues a `DebtContract` payable in concrete silver lots at `DueTick` (marking overdue if insufficient stock, never negative balances). `godot-statecharts` and `godot_dialogue_manager` mirror state and enqueue commands only.

## 9. Godot View & Input Only
`Bridge` is the sole client layer referencing `CoreSim` types. Views (`TokanStowage`, `PriceChart`, `MacroFlowMap`) and reserved `addons/` consume permission-scoped DTOs and emit commands.

## 10. Test Gates
`src/CoreSim.Tests` enforces:
1. **Assembly boundary**: Zero `Godot*` assemblies in `SilverCopper.CoreSim` reference closure.
2. **No global money**: Source audit forbidding spendable balance fields.
3. **50-year headless run**: Fixed-seed minimal scenario verifying copper conservation, monsoon departure locks, and fogged remote quotes in seconds via `dotnet test`.

## 11. Implementation Order
1. Solution, `CoreSim`, `CoreSim.Tests`, assembly boundary test.
2. Lunar calendar, storage locations, `CurrencyLot`, integer metrology.
3. Monsoon graph & missed-monsoon upkeep recipes.
4. Intel cache & "refresh only on ship arrival" test.
5. Order book, escrowed lots, currency + barter-in-kind clearing.
6. Single-round private mint/melt & metal conservation test.
7. 50-year headless minimal scenario.
8. `GodotClient`, `Bridge`, and reserved `addons/`.
