# 银铜之衡：万国共振 — 开发铁律

产品：《银铜之衡：万国共振》（Silver & Copper: The Global Resonance）。代码标识 `SilverCopper`。模块解释见 `ARCHITECTURE.md`。禁止项以本文件为准。两份文档冲突时，先改文档再写代码，禁止在实现里私下放宽。

本文件与 `.cursorrules` 必须保持同一正文。

技术栈：Godot 4（.NET / C#，TFM `net8.0`）+ 纯 C# 仿真核心。参照《Victoria 3》《RimWorld》《X4》的解耦方式。禁止参照它们的国库余额、信用点或全局 `credits`。

## 1. Headless Core

- `src/CoreSim` 是 `Microsoft.NET.Sdk` 的 `net8.0` 类库，只引用 BCL。禁止 `using Godot`，禁止引用任何 `Godot*` 程序集，禁止引用 `GodotClient`。
- `src/GodotClient` 独占引擎 API。它把输入收成命令队列，把经济状态读成快照和 `MarketIntelCache`。
- 权威经济数据在仓库根目录 `data/`，由 `CoreSim` 加载。`.tres` 不是行情、风期、币制、配方的唯一来源。
- 时间是世界里的 `Tick` 与农历（含闰月）。ID 来自世界计数器。随机流保存在世界中。
- 禁止 `DateTime.Now`、`DateTime.UtcNow`、`Guid.NewGuid()`、无种子 `new Random()`。
- 存档只序列化 `CoreSim` 的 `WorldState`。
- 验收命令是无显示终端中的 `dotnet test`：最小局面连续跑完 50 个农历年，且测试进程不加载 Godot。

```csharp
// 禁止出现在 src/CoreSim
using Godot;
var shown = GetNode<Label>("Price").Text;

// 允许
world.Enqueue(new Sail(shipId, edgeId));
LocalSnapshot snapshot = world.Capture(houseId);
```

日刻顺序固定，禁止在 Godot `_Process` 里改经济：

1. 应用已入队命令（含季风离港检查）。
2. 推进农历一日。
3. 到港，并在这一步交付船上情报。
4. 配方。
5. 每节点清算一次订单簿。
6. 每节点最多一轮私销、一轮私铸。
7. 在港 / 在航 / 误风损耗。
8. 领域事件与按权限裁剪的快照。

已离港的船走完当前边。季风锁只拒绝尚未出发的船。

## 2. 货币批次

禁止可花费的全局金钱，包括但不限于：`PlayerMoney`、`Gold`、`playerGold`、`Treasury`、`Credits`、`Wallet`、`Balance`，以及 `float` / `double` 的货币字段。也禁止把「商馆总财富」存成字段再扣款。

所有白银（大清纹银、日本丁银、西班牙银元）和铜钱（大清制钱、私铸小钱、宽永通宝）都是 `CurrencyLot`，字段至少包括：

- `Weight`：`MassMg`，底层 `long`，原子单位是毫克。`data/metrology/units.json` 的整数换算固定为：库平两 37300 mg（1 两 = 10 钱 = 100 分，故 1 钱 = 3730 mg，1 分 = 373 mg）、日匁 3750 mg（1 贯 = 1000 匁 = 3750000 mg）、西班牙银元法定重 27468 mg。禁止第二套浮点质量。
- `SilverPurity`、`CopperPurity`：`PurityBps`，万分比整数 `0…10000`。
- `NominalValue`：`NominalAmount`，带币种 ID。禁止隐式转换成 `float` / `double` / `decimal` / `int`。不同币种禁止相加。
- `IntrinsicValue`：某一市场、某一 `Tick` 的鉴定结果 `Appraisal`，不是余额。批次上的缓存必须带 `MarketId` 与 `Tick`。

每一批位于恰好一个存放点：船舱、仓库、市场柜口，或在航船的船舱。支出指定具体批次。欠债是 `DebtContract`，禁止负数余额。

铜料与货物是 `GoodStack`。禁止用名为 `Silver` 或 `Copper` 的商品数量代替货币批次。

拆批保持成色，重量与面值用整数守恒。成色不同的银禁止并成一个平均余额；熔炼必须是计入火耗的配方。

Godot 的坐标和像素可以用浮点，禁止把这些浮点写回经济数量。

```csharp
// 禁止
float playerMoney = 1200f;
int gold = wallet.Gold;
lot.IntrinsicValue += market.Spot; // 无市场、无时点的累计

// 允许
Appraisal quote = appraiser.Appraise(lot, nagasaki, world.Tick);
hold.Transfer(lotId, tokanWarehouse);
```

## 3. 私铸与私销

触发器在市场节点上，于日刻第 6 步自动执行，玩家与 NPC 同一套规则。只作用于铜钱币种。每个节点每个日刻最多一轮私销、一轮私铸，禁止同一 tick 内迭代到不动点。

鉴定在该节点、该日完成，并先计入**该币种自己的**火耗 / 工本楔子。楔子配置在 `data/currencies/currencies.json` 的 `privateMeltWedgeBps`，禁止全局共用一个火耗常数。乾隆青钱 `tinBps` 为 200（加锡 2%），其私销楔子必须显著高于顺治、康熙黄钱。

- 金属实值高于官定面值 → 私销。销毁铜钱，铜料（减去火耗）进入同一所有者的同一存放点。
- 官定面值高于金属实值 → 私铸。消耗铜料与工本，在同一存放点生成小钱批次。
- 白银不走这条自动触发。

金属铜必须可审计。禁止把差价扣进钱包。先铜后帑不是私销：它移走洋铜 `GoodStack` 并生成延期 `DebtContract`，见第 7 节。

## 4. 订单簿

在 `CoreSim` 内干净实现 bazaarBot2 式的 `OrderBook` 与配方代理人。禁止引入带 `float` 货币的原库当仿真内核。

买盘把具体 `CurrencyLot` 托管进订单。清算转移批次与货物。代理人的价格信念只被已送达的情报更新。在港损耗、口粮、熔炼都是配方。

除「`CurrencyLot` 换 `GoodStack`」外，必须支持**代物替**：以某币种（如日本丁银）作计价尺子，托管与交割双方都是 `GoodStack`（生丝换棹铜、海参）。尺子上的丁银不进出订单，港口白银存量不变。禁止先折成虚拟余额再买回。1695 年禁银出口之后的长崎贸易走这条路径。

## 5. 信息雾

玩家 UI 禁止读取远方港口订单簿的实时价格。远方价格只读 `MarketIntelCache`：条目含观察 `Tick`、承运船、送达 `Tick`。

情报在船上，进港那一步才写入目的港与船东商馆。离港后条目老化，界面保留并显示观察日。

例外：本商馆自己的船舱与仓库始终可读；代理人正停泊的港口，其公开订单簿可作为当地行情。别人的船舱默认不可见。

视图代码禁止引用 `OrderBook`。宏观地图只画已完成航行和已送达情报。

```csharp
// 禁止（界面或 Bridge 的远方查询）
var live = world.Markets[nagasaki].OrderBook.BestAsk;

// 允许
IntelEntry? intel = house.Intel.TryGet(nagasaki, goodId); // 可能陈旧，必须带 Timestamp
```

测试门禁：远方牌价在承运船入港之前不得刷新。

## 6. 季风图

航线是有向图。通行月份绑定农历月。中国→长崎默认四月至六月（西南风），长崎→中国默认九月至十一月（东北风），以 `data/monsoon/` 为准，禁止把月份写死在 UI。

A→B 开放不表示 B→A 开放。误风：`Sail` 失败，船留港，每日走更高损耗的在港配方（物资、船况、缴入港方仓库的批次）。禁止用 Godot `NavigationServer` 判定开航。入长崎另需 `CoreSim/Policy` 中的信牌实体。

## 7. 视图、政策镜像、插件

`src/GodotClient/Bridge` 是客户端里接触 `CoreSim` 类型的边界。政策与信牌的权威状态在 `CoreSim/Policy`。`godot-statecharts` 只镜像并发送命令。`godot_dialogue_manager` 的经济后果只能是命令，对话变量禁止持有可花费金钱。

**先铜后帑**是入港政策触发的强制交割：规定比例的洋铜 `GoodStack` 进入官府仓库，同时生成 `DebtContract`（债权人商馆、债务人海关、给付批次、`DueTick`）。到期只从官库转出真实批次。铜与银的质量始终在某个存放点上。禁止用负余额或「已入账未付款」的金钱字段表示欠帑。青钱楔子与欠帑分账。

预留目录（接入前保持为空位，禁止把账本写进插件）：

```text
src/GodotClient/addons/inventory-system/       # 船舱与唐馆网格配载
src/GodotClient/addons/tau-plot/               # 双 Y 轴银钱比价，点数据来自情报或当地快照
src/GodotClient/addons/godot-statecharts/      # 中日政策与信牌的视图状态机
src/GodotClient/addons/godot_dialogue_manager/ # 经世策论与通事交涉
```

实现顺序：先 `CoreSim` 与五十年无头测试，再创建 Godot 工程与 `addons/`。禁止从界面倒推一个全局金钱变量。
