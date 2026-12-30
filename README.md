# Silver & Copper: The Global Resonance

[![.NET 8.0](https://img.shields.io/badge/.NET-8.0-512BD4?logo=dotnet)](https://dotnet.microsoft.com/)
[![Godot 4.3](https://img.shields.io/badge/Godot-4.3--NET-478CBF?logo=godotengine)](https://godotengine.org/)
[![License: Academic](https://img.shields.io/badge/License-Academic-blue.svg)](#historical--economic-background)

*Silver & Copper: The Global Resonance* is a macro-historical economic simulation and strategy game built on real historical monetary models. Set across the 17th–18th century East Asian maritime silk road and trans-Pacific silver-copper circulation, it models silver purity arbitrage, copper coin face-value vs. bullion-value breakdown, and transnational bulk trade across the Kangxi–Qianlong era, the Tokugawa Genroku/Shōtoku recoinages, the Ningbo–Nagasaki sea lane, and Jiangnan cash famines.

---

## Table of Contents

- [Historical & Economic Background](#historical--economic-background)
- [Architecture Highlights & Core Design](#architecture-highlights--core-design)
  - [1. Headless Core & Two-Layer Decoupling](#1-headless-core--two-layer-decoupling)
  - [2. Physical Currency Lots & Appraisals (`CurrencyLot`)](#2-physical-currency-lots--appraisals-currencylot)
  - [3. Private Minting/Melting & Automated Arbitrage](#3-private-mintingmelting--automated-arbitrage)
  - [4. Monsoon Graph & Network Shipping](#4-monsoon-graph--network-shipping)
  - [5. Information Fog & Snapshots](#5-information-fog--snapshots)
- [Requirements](#requirements)
- [Build, Test & Run](#build-test--run)
  - [Full Build](#full-build)
  - [Headless Unit Tests & 50-Year Gate](#headless-unit-tests--50-year-gate)
  - [Run Godot Client](#run-godot-client)
- [CSV Export & Analytics](#csv-export--analytics)
- [Project Structure](#project-structure)

---

## Historical & Economic Background

From the late 17th to early 18th century (the Kangxi maritime opening through the High Qing, paralleling Japan's Genroku to Shōtoku eras), East Asian markets exhibited deep bimetallic silver/copper arbitrage:

1. **Silver Purity & Exchange Spreads**: Qing China used Kuping taels (`37,300` mg), sycee silver (`9350` bps), and broken silver; Japan minted *chōgin* (Keichō `8000` bps, debased to `6400` bps under Genroku and lower under Hōei); Spanish silver dollars (8 reales, legal weight `27,468` mg, `9030` bps) circulated along the southeast coast.
2. **Nagasaki Shinpai & Bar Copper Trade**: To curb silver outflows, the Tokugawa Shogunate enacted the Genroku Recoinage (1695) and Arai Hakuseki's Shōtoku New Regulations (1715), capping Chinese junks at 30/year and mandating *daibutsugae* barter (dried abalone, sea cucumber, kelp offsetting copper payments) under a quota-permit (*Shinpai*) system.
3. **Private Melting & Cash Famines**: Jiangnan coin markets obeyed Gresham's Law—whenever a copper coin's bullion value exceeded its face value plus melt costs, private melting turned coins into raw copper; when face value exceeded metal value, private mints produced lightweight *xiaoqian*.

All currency mass is modeled in integer milligrams (`mg`) and purity in basis points (`bps`), eliminating floating-point balances and global virtual money.

---

## Architecture Highlights & Core Design

Strict architectural boundaries are defined in [`ARCHITECTURE.md`](ARCHITECTURE.md) and [`CLAUDE.md`](CLAUDE.md):

### 1. Headless Core & Two-Layer Decoupling
- **`SilverCopper.CoreSim`**: Pure C# `.NET 8.0` class library referencing only the BCL with zero Godot dependencies, capable of high-speed headless execution on servers without a GPU or GUI.
- **`SilverCopper.GodotClient`**: Godot 4.3 .NET presentation layer handling UI, dialogue trees, and map visuals, communicating strictly via one-way commands (`ICommand`) and read-only snapshots (`WorldSnapshot` / `MarketIntelCache`).

### 2. Physical Currency Lots & Appraisals (`CurrencyLot`)
There is no `PlayerMoney` or `wallet.Gold`. Every currency is a physical `CurrencyLot`:
- **`MassMg`**: Integer milligram mass.
- **`PurityBps`**: `0–10000` integer basis-point purity.
- **`NominalAmount`**: Official face value and currency ID.
- **`Appraisal`**: Market- and tick-specific valuation (`IntrinsicValue`), never a spendable balance.

### 3. Private Minting/Melting & Automated Arbitrage
Triggered automatically during each market node's daily tick:
- **Private Melt**: When `unit metal value > face value + fire-loss wedge`, melts copper coins into raw copper (`GoodStack`).
- **Private Mint**: When `face value > unit metal value + minting wedge`, consumes raw copper to mint private *xiaoqian*.

### 4. Monsoon Graph & Network Shipping
- Driven by the Chinese lunar calendar (including leap months), with sailing windows locked to seasonal monsoons (NE/SW).
- Off-season departures are blocked; ships missing the monsoon remain in port under higher upkeep recipes.

### 5. Information Fog & Snapshots
- Merchant houses cannot read live remote market prices; `MarketIntelCache` updates only when carrier ships arrive in port.

---

## Requirements

1. **.NET 8.0 SDK** (`v8.0.x` or later)
2. **Godot Engine v4.3+ .NET Edition** (for the GUI client)
3. OS: Linux / macOS / Windows

---

## Build, Test & Run

### Full Build

```bash
dotnet build SilverCopper.sln
```

Expected output: `0 Error(s)`, `0 Warning(s)`.

### Headless Unit Tests & 50-Year Gate

`src/CoreSim.Tests` covers boundary invariants, lot splitting/merging, private mint/melt, monsoon locks, `Shinpai` permits, and the **50-year headless simulation gate** (`FiftyYearHeadlessGateTests`):

```bash
dotnet test src/CoreSim.Tests --logger "console;verbosity=normal"
```

> **Performance**: All 164 unit and long-horizon acceptance tests (including 50-year and 75-year headless runs) complete in **~14 seconds**.

### Run Godot Client

Open `src/GodotClient` in Godot 4.3 .NET, or run from CLI:

```bash
godot --path src/GodotClient
```

---

## CSV Export & Analytics

CoreSim includes quarterly and endgame CSV exporters for quantitative analysis:

1. **Quarterly Macro Data (`ExportQuarterlyCsv`)**: Lunar year/quarter, per-port silver/copper ratios, copper stocks, commodity price indices, and ships at sea.
2. **Endgame Evaluation Report (`EndgameReport.ExportCsv`)**: Four-estates merchant prestige, cumulative quota completion, Wealth-Ideology Scale, and total real value by currency.

---

## Project Structure

```text
.
├── ARCHITECTURE.md                          # Architecture constitution & two-layer decoupling spec
├── CLAUDE.md                                # Engineering invariants & prohibitions
├── SilverCopper.sln                         # Visual Studio / .NET solution
├── data/                                    # Authoritative static economic data (JSON)
│   ├── calendar/lunar-months.json           # Lunar month lengths & leap months
│   ├── currencies/currencies.json           # Currency purities & melt wedges
│   ├── metrology/units.json                 # Kuping tael, monme, milligram conversion table
│   ├── monsoon/routes.json                  # Monsoon lanes & open lunar months
│   ├── policy/                              # Memorials, Shinpai permits & historical events
│   └── ports/ports.json                     # Ports & market nodes
├── src/
│   ├── CoreSim/                             # Pure C# headless simulation core (net8.0)
│   ├── CoreSim.Tests/                       # Unit tests & 50-year headless gate
│   └── GodotClient/                         # Godot 4.3 .NET view client
└── tools/                                   # Tooling & data generation scripts
```
