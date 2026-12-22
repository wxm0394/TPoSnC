using Godot;
using System.Collections.Generic;
using System.Linq;
using SilverCopper.GodotClient.Bridge;

namespace SilverCopper.GodotClient.View;

/// <summary>
/// Endgame scroll view: displays the three-act endgame report (三幕终局结算).
/// Act 1: 家族账本 (Family Ledger)
/// Act 2: 货币危机记录 (Currency Crisis Record)
/// Act 3: 万国共振蝴蝶效应 (Global Resonance Butterfly Effect)
/// Consumes only Bridge DTOs and dispatches commands through SimulationBridge.
///
/// Information fog (§6): before the game ends, this tab must NOT reveal any
/// remote port's live copper prices. It only shows known archives from the
/// MarketIntelCache (stale entries). Full global real-time causal review is
/// unlocked only after entering endgame state.
/// </summary>
public partial class EndgameScroll : ScrollContainer
{
    private SimulationBridge _bridge = null!;
    private WorldSnapshotDto? _snapshot;
    private VBoxContainer _content = null!;

    public override void _Ready()
    {
        _bridge = GetNode<SimulationBridge>("/root/SimulationBridge");

        _content = new VBoxContainer();
        AddChild(_content);

        _bridge.SnapshotReady += OnSnapshot;

        if (_bridge.LatestSnapshot is not null)
        {
            OnSnapshot(_bridge.LatestSnapshot);
        }
    }

    private void OnSnapshot(WorldSnapshotDto snapshot)
    {
        _snapshot = snapshot;
        Rebuild();
    }

    private void Rebuild()
    {
        if (_snapshot is null) return;

        ClearContent();

        // Title row with the CSV export button in the corner.
        var titleRow = new HBoxContainer();
        _content.AddChild(titleRow);

        var title = new Label { Text = "三幕终局结算" };
        title.AddThemeFontSizeOverride("font_size", 24);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        titleRow.AddChild(title);

        var exportButton = new Button { Text = "导出行情账册 (CSV)" };
        exportButton.Pressed += OnExportCsv;
        titleRow.AddChild(exportButton);

        // If not in endgame state, seal the information fog.
        if (!_snapshot.IsEndgame)
        {
            AddLockedNotice();
            return;
        }

        // Player identity
        if (_snapshot.PlayerIdentity is not null)
        {
            var id = _snapshot.PlayerIdentity;
            string kindName = id.Kind == "ImperialMerchant" ? "内务府官商" : "江浙民商";
            var identityLabel = new Label { Text = $"身份：{id.Name} ({kindName})" };
            identityLabel.AddThemeFontSizeOverride("font_size", 16);
            identityLabel.HorizontalAlignment = HorizontalAlignment.Center;
            _content.AddChild(identityLabel);
        }

        // Date range
        var clock = _snapshot.Clock;
        var dateLabel = new Label { Text = $"时间：{clock.Year}年 {clock.Month}月 {clock.Day}日" };
        dateLabel.HorizontalAlignment = HorizontalAlignment.Center;
        _content.AddChild(dateLabel);

        AddSeparator();

        // Act 1: Family Ledger
        AddActTitle("第一幕：家族账本");
        AddAct1FamilyLedger();

        AddSeparator();

        // Act 2: Currency Crisis Record
        AddActTitle("第二幕：货币危机记录");
        AddAct2CurrencyCrisis();

        AddSeparator();

        // Act 3: Global Resonance Butterfly Effect
        AddActTitle("第三幕：万国共振蝴蝶效应");
        AddAct3GlobalResonance();

        AddSeparator();

        // Summary
        AddActTitle("总结");
        AddSummary();
    }

    /// <summary>
    /// Shows a locked notice with an "提前结档归隐" button. The full global
    /// real-time causal review is only unlocked after entering endgame state.
    /// </summary>
    private void AddLockedNotice()
    {
        var notice = new Label
        {
            Text = "战役尚未结束。\n" +
                   "终局长卷将在结档后解锁全球上帝视角复盘。\n" +
                   "当前仅可查看已送达的情报档案。",
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        notice.AddThemeColorOverride("font_color", new Color(0.6f, 0.6f, 0.6f));
        _content.AddChild(notice);

        AddSeparator();

        // Known archives from MarketIntelCache (stale entries only, never live).
        AddActTitle("已送达情报档案");
        AddKnownIntelArchives();

        AddSeparator();

        // Early retirement button.
        var retireButton = new Button { Text = "提前结档归隐" };
        retireButton.Pressed += OnEarlyRetire;
        _content.AddChild(retireButton);
    }

    /// <summary>
    /// Shows only known archives from the MarketIntelCache. Remote ports expose
    /// stale intel entries (IsLive=false), never live order-book prices.
    /// </summary>
    private void AddKnownIntelArchives()
    {
        if (_snapshot is null) return;

        var grid = new GridContainer { Columns = 2 };
        _content.AddChild(grid);

        // Only stale (non-live) intel entries are known archives.
        var knownArchives = _snapshot.Prices
            .Where(p => !p.IsLive && p.ObservedTick > 0)
            .GroupBy(p => p.PortId)
            .ToDictionary(g => g.Key, g => g.First());

        if (knownArchives.Count == 0)
        {
            AddGridRow(grid, "情报档案", "暂无已送达的情报");
            return;
        }

        foreach (var kvp in knownArchives.OrderBy(k => k.Key))
        {
            var price = kvp.Value;
            string portName = kvp.Key switch
            {
                "ningbo_zhapu" => "宁波·乍浦",
                "nagasaki" => "长崎",
                "manila" => "马尼拉",
                "canton_macau" => "广州·澳门",
                "kyakhta" => "恰克图",
                "ryukyu_annam" => "琉球·安南",
                _ => kvp.Key
            };
            AddGridRow(grid, portName, $"{price.CopperMgPerWen:N0} mg/文 (观察于 {price.ObservedTick})");
        }
    }

    private void OnEarlyRetire()
    {
        // Enter endgame state to unlock the full report.
        _bridge.EnterEndgame();
        if (_bridge.LatestSnapshot is not null)
        {
            OnSnapshot(_bridge.LatestSnapshot);
        }
    }

    private void OnExportCsv()
    {
        string path = _bridge.ExportQuarterlyCsv();
        var notice = new Label
        {
            Text = $"行情账册已导出至:\n{path}",
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        notice.AddThemeColorOverride("font_color", new Color(0.5f, 0.7f, 0.5f));
        _content.AddChild(notice);
    }

    private void AddActTitle(string text)
    {
        var label = new Label { Text = text };
        label.AddThemeFontSizeOverride("font_size", 20);
        label.AddThemeColorOverride("font_color", new Color(0.9f, 0.8f, 0.3f));
        _content.AddChild(label);
    }

    private void AddSeparator()
    {
        var sep = new HSeparator();
        _content.AddChild(sep);
    }

    private void AddAct1FamilyLedger()
    {
        if (_snapshot is null) return;
        
        // We need to get data from the world state - for now we'll show what we can from the snapshot
        // The full report data would come from EndgameReport.Generate() in CoreSim
        
        var grid = new GridContainer { Columns = 2 };
        _content.AddChild(grid);

        // Final metals
        AddGridRow(grid, "最终铜储量", $"{_snapshot.CopperAuditMg:N0} mg");
        AddGridRow(grid, "最终银储量", $"{_snapshot.SilverAuditMg:N0} mg");

        // Quota info
        if (_snapshot.CurrentQuota is not null)
        {
            var quota = _snapshot.CurrentQuota;
            AddGridRow(grid, "本年配额", $"{quota.RequiredCopperMg:N0} mg");
            AddGridRow(grid, "已交配额", $"{quota.DeliveredCopperMg:N0} mg");
            AddGridRow(grid, "配额状态", quota.IsSettled ? (quota.WasMet ? "✓ 达成" : "✗ 失败") : "进行中");
        }

        // Reputation
        var rep = _snapshot.Reputation;
        AddGridRow(grid, "四民声望", $"{rep.CurrentClassName} ({rep.ReputationPoints} 点)");
        AddGridRow(grid, "累计贸易量", $"{rep.TotalTradeVolumeMg:N0} mg");
        AddGridRow(grid, "呈递策论数", $"{rep.MemorialsSubmitted}");
        AddGridRow(grid, "化解危机数", $"{rep.CrisesResolved}");

        // Wealth ideology
        var ideology = _snapshot.WealthIdeology;
        AddGridRow(grid, "财观念刻度", $"{ideology.Label} ({ideology.Value})");
    }

    private void AddAct2CurrencyCrisis()
    {
        if (_snapshot is null) return;
        
        var grid = new GridContainer { Columns = 2 };
        _content.AddChild(grid);

        // Crisis banners from snapshot
        var crisisBanners = _snapshot.CrisisBanners;
        if (crisisBanners.Count > 0)
        {
            AddGridRow(grid, "活跃危机事件", $"{crisisBanners.Count} 个");
            foreach (var crisis in crisisBanners)
            {
                AddGridRow(grid, $"  {crisis.Name} ({crisis.Year}年)", crisis.Notes);
            }
        }
        else
        {
            AddGridRow(grid, "活跃危机事件", "无");
        }

        // Historical events active
        // Note: We'd need to add this to the snapshot DTO for full data
        AddGridRow(grid, "历史事件影响", "见事件日志");
    }

    private void AddAct3GlobalResonance()
    {
        if (_snapshot is null) return;
        
        var grid = new GridContainer { Columns = 2 };
        _content.AddChild(grid);

        // Port trade volumes from routes and ships
        var routes = _snapshot.Routes;
        var ships = _snapshot.Ships;

        AddGridRow(grid, "活跃航线数", $"{routes.Count(r => r.IsOpenThisMonth)}");
        AddGridRow(grid, "船只总数", $"{ships.Count}");

        foreach (var ship in ships)
        {
            string status = ship.IsSailing
                ? $"航行中 {ship.EdgeFrom}→{ship.EdgeTo} (第{ship.DaysAtSea}/{ship.TravelDays}天)"
                : $"停泊于 {ship.CurrentPortId}";
            AddGridRow(grid, $"  {ship.Name}", status);
        }

        // Price observations.
        // Information fog (§6): before endgame, only known archives (stale intel
        // entries) are shown. Live prices are only revealed after endgame.
        var prices = _snapshot.Prices;

        if (_snapshot.IsEndgame)
        {
            // Endgame: full global real-time causal review unlocked.
            var livePrices = prices
                .Where(p => p.IsLive)
                .GroupBy(p => p.PortId)
                .ToDictionary(g => g.Key, g => g.First());

            if (livePrices.Count > 0)
            {
                AddGridRow(grid, "实时铜价 (mg/文)", "");
                foreach (var kvp in livePrices.OrderBy(k => k.Key))
                {
                    AddGridRow(grid, $"  {kvp.Key}", $"{kvp.Value.CopperMgPerWen:N0}");
                }
            }
        }
        else
        {
            // Before endgame: only known archives from MarketIntelCache.
            var knownArchives = prices
                .Where(p => !p.IsLive && p.ObservedTick > 0)
                .GroupBy(p => p.PortId)
                .ToDictionary(g => g.Key, g => g.First());

            if (knownArchives.Count > 0)
            {
                AddGridRow(grid, "已送达情报铜价 (mg/文)", "");
                foreach (var kvp in knownArchives.OrderBy(k => k.Key))
                {
                    AddGridRow(grid, $"  {kvp.Key}", $"{kvp.Value.CopperMgPerWen:N0} (观察于 {kvp.Value.ObservedTick})");
                }
            }
            else
            {
                AddGridRow(grid, "情报铜价", "暂无已送达的情报");
            }
        }
    }

    private void AddSummary()
    {
        var label = new Label
        {
            Text = "商贾一生，浮沉于银铜之间。\n" +
                   "配额之重，声望之阶，财观念之偏，皆在抉择中定乾坤。\n" +
                   "万国共振，蝴蝶振翅，风起云涌，尽在掌握。",
            HorizontalAlignment = HorizontalAlignment.Center
        };
        label.AddThemeColorOverride("font_color", new Color(0.7f, 0.7f, 0.7f));
        _content.AddChild(label);
    }

    private void AddGridRow(GridContainer grid, string key, string value)
    {
        var keyLabel = new Label { Text = key };
        keyLabel.AddThemeColorOverride("font_color", new Color(0.8f, 0.8f, 0.8f));
        var valueLabel = new Label { Text = value };
        grid.AddChild(keyLabel);
        grid.AddChild(valueLabel);
    }

    private void ClearContent()
    {
        foreach (var child in _content.GetChildren().ToList())
        {
            _content.RemoveChild(child);
            child.QueueFree();
        }
    }
}