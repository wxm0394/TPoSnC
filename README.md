# 银铜之衡：万国共振（Silver & Copper: The Global Resonance）

[![.NET 8.0](https://img.shields.io/badge/.NET-8.0-512BD4?logo=dotnet)](https://dotnet.microsoft.com/)
[![Godot 4.3](https://img.shields.io/badge/Godot-4.3--NET-478CBF?logo=godotengine)](https://godotengine.org/)
[![License: CC-BY-4.0](https://img.shields.io/badge/License-CC--BY--4.0-blue.svg)](LICENSE)

《银铜之衡：万国共振》是一款基于真实历史经济学模型构建的宏观历史仿真与策略重演游戏。游戏以 17 至 18 世纪东亚海上丝绸之路与环太平洋银铜循环为核心背景，严肃还原了清朝康乾盛世、幕府元禄/正德改铸、宁波-长崎商路以及江南钱荒中的白银成色套利、铜钱面值拆解与跨国大宗贸易。

---

## 目录

- [学术背景与历史考据](#学术背景与历史考据)
- [架构亮点与核心设计](#架构亮点与核心设计)
  - [1. Headless Core 与双层解耦架构](#1-headless-core-与双层解耦架构)
  - [2. 货币批次与鉴定模型（CurrencyLot）](#2-货币批次与鉴定模型currencylot)
  - [3. 私销私铸与自动套利（Private Mint/Melt）](#3-私销私铸与自动套利private-mintmelt)
  - [4. 季风图与网络航运（Monsoon Graph）](#4-季风图与网络航运monsoon-graph)
  - [5. 信息迷雾与快照机制（Information Fog）](#5-信息迷雾与快照机制information-fog)
- [环境依赖与要求](#环境依赖与要求)
- [编译、测试与运行](#编译测试与运行)
  - [全量编译](#全量编译)
  - [无头单元测试与 50 年门禁](#无头单元测试与-50-年门禁)
  - [运行 Godot 客户端](#运行-godot-客户端)
- [CSV 数据导出与统计分析](#csv-数据导出与统计分析)
- [项目结构说明](#项目结构说明)

---

## 学术背景与历史考据

在 17 世纪末至 18 世纪初（康熙展界开海至乾隆盛世，对应日本元禄至正德年间），东亚经济圈存在着深刻的白银与铜钱双重本位套利空间：

1. **白银成色与汇率差异**：清朝使用库平两（37,300 mg）、纹银（成色 9350 bps）及散银；日本使用丁银（庆长丁银成色 8000 bps，元禄丁银改铸降至 6400 bps，宝永丁银更低）；西班牙银元（本洋，法定重 27,468 mg，成色 9027 bps）在东南沿海流通。
2. **长崎信牌与棹铜贸易**：德川幕府为遏制白银外流，先后推行《元禄改铸》（1695）与新井白石《海舶互市新例》（1715，正德新例），严格限制唐船数量（30 艘/年），强制实行“海货代物替”（以干鲍、海参、昆布等折抵铜价），形成了独特的“信牌配额-棹铜出口”机制。
3. **私销与钱荒循环**：江南市场制钱、小钱与熔钱铸器之间存在格雷欣法则互动。当铜钱熔销成铜料的实值高于面值时引发民间私销；当面值高于金属实值时产生私铸。

本作严格基于上述历史史料建模，货币质量单位精确至整数毫克（mg），成色精确至万分比（bps），杜绝任何浮点数余额与全局虚拟金钱。

---

## 架构亮点与核心设计

按 [`ARCHITECTURE.md`](ARCHITECTURE.md) 与 [`CLAUDE.md`](CLAUDE.md) 规定，项目严格划分边界：

### 1. Headless Core 与双层解耦架构
- **`SilverCopper.CoreSim`**：纯 C# .NET 8.0 类库，仅引用 .NET Standard / BCL。无任何 Godot 程序集依赖，可在完全无显卡、无 GUI 的服务器终端中高速运行。
- **`SilverCopper.GodotClient`**：基于 Godot 4.3 .NET 渲染层，仅负责用户交互、UI 控件、对话树与地图表现。通过单向命令（`ICommand`）与只读快照（`WorldSnapshot` / `MarketIntelCache`）与 CoreSim 交互。

### 2. 货币批次与鉴定模型（`CurrencyLot`）
不存在 `PlayerMoney` 或 `wallet.Gold` 字段。所有货币（大清纹银、日本丁银、宽永通宝、制钱、散银等）均为具体的物理批次 `CurrencyLot`：
- **`MassMg`**：整数毫克质量。
- **`PurityBps`**：0~10000 整数成色（万分比）。
- **`NominalAmount`**：法定面值与币种。
- **`Appraisal`**：特定市场在特定日刻（Tick）对该批次给出的市场认定价值（`IntrinsicValue`），绝非钱包余额。

### 3. 私销私铸与自动套利（`Private Mint/Melt`）
每个市场节点在每日 Tick 的固定阶段自动触发私销与私铸评估：
- **私销**：当 `单枚金属实值 > 法定面值 + 火耗/工本楔子` 时，自动熔毁铜钱生成铜料（`GoodStack`）。
- **私铸**：当 `法定面值 > 单枚金属实值 + 工本楔子` 时，消耗铜料生成私铸小钱。

### 4. 季风图与网络航运（`Monsoon Graph`）
- 战略时钟采用中国农历（含闰月计算），开航与航速严格受季节性季风（东北季风、西南季风）锁死。
- 不在此季风开航月份的航线将被强行阻断；错过风期的船只必须留在港口，承担更高的留港损耗配方。

### 5. 信息迷雾与快照机制（`Information Fog`）
- 商馆与玩家无法获取全局实时行情，只能通过进港船只或回传情报更新本地的 `MarketIntelCache`。
- 只有船只抵达目标港口后，该港口的市场深度与价格快照才被写入对应商馆。

---

## 环境依赖与要求

1. **.NET 8.0 SDK** (v8.0.x 或更高版本)
2. **Godot Engine v4.3+ .NET Edition** (用于运行 GUI 客户端)
3. 操作系统：Linux / macOS / Windows

---

## 编译、测试与运行

### 全量编译

在项目根目录下执行：

```bash
dotnet build SilverCopper.sln
```

期望输出：`0 Error(s)`, `0 Warning(s)`。

### 无头单元测试与 50 年门禁

`src/CoreSim.Tests` 包含了全套自动化测试，涵盖边界检查、货币拆分/合并、私销/私铸逻辑、季风锁、信牌机制以及 **50 年无头长程仿真门禁**（`FiftyYearHeadlessGateTests`）：

```bash
dotnet test src/CoreSim.Tests --logger "console;verbosity=normal"
```

> **测试性能指标**：经过缓存与重构优化，全量 164 项单元与长程验收测试（含 50 年与 75 年无头仿真）可在 **约 14 秒** 内完成跑通。

### 运行 Godot 客户端

你可以使用 Godot 4.3 .NET 可执行文件打开 `src/GodotClient` 目录，或者在命令行中运行：

```bash
godot --path src/GodotClient
```

---

## CSV 数据导出与统计分析

CoreSim 引擎内置季频与终局数据导出模块，便于学术研究与量化分析：

1. **季频宏观经济数据** (`ExportQuarterlyCsv`)
   导出包含农历年份、季度、各港口银钱比价、铜料存量、商品价格指数及在航船只数的 CSV 文件。
2. **终局评估报告** (`EndgameReport.ExportCsv`)
   游戏结束时自动生成，输出四民声望（末流商贾/乡里义商/士商相混/御赐皇商）、累计配额完成率、商业通俗思想标尺（Wealth-Ideology Scale）及各币种汇总实值。

---

## 项目结构说明

```text
.
├── ARCHITECTURE.md                          # 架构宪法与两层解耦规范
├── CLAUDE.md                                # 开发铁律与禁止项清单
├── SilverCopper.sln                         # Visual Studio / .NET 解决方案文件
├── data/                                    # 权威静态经济数据 (JSON)
│   ├── calendar/lunar-months.json           # 农历月长与闰月数据
│   ├── currencies/currencies.json           # 货币成色与私销楔子定义
│   ├── metrology/units.json                 # 库平两、日匁、毫克换算表
│   ├── monsoon/routes.json                  # 季风航线与开航月份网络
│   ├── policy/                              # 奏折、信牌与历史事件
│   └── ports/ports.json                     # 港口与市场节点
├── src/
│   ├── CoreSim/                             # 纯 C# 无头仿真引擎 (net8.0)
│   ├── CoreSim.Tests/                       # 单元测试与 50 年跑通门禁
│   └── GodotClient/                         # Godot 4.3 .NET 视图客户端
└── tools/                                   # 工具链与数据生成脚本
```
