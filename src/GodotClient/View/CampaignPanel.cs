using Godot;
using System.Linq;
using SilverCopper.GodotClient.Bridge;

namespace SilverCopper.GodotClient.View;

/// <summary>
/// Campaign panel: player identity, annual copper quota progress, four-class
/// reputation badge, wealth ideology scale bar, and memorial submission dialog.
/// Consumes only Bridge DTOs and dispatches commands through SimulationBridge.
/// </summary>
public partial class CampaignPanel : VBoxContainer
{
    private SimulationBridge _bridge = null!;
    private WorldSnapshotDto? _snapshot;

    private Label _identityLabel = null!;
    private Label _identityDescription = null!;
    private Label _quotaLabel = null!;
    private Label _reputationLabel = null!;
    private Label _ideologyLabel = null!;
    private Label _ideologyDescription = null!;
    private ProgressBar _ideologyBar = null!;
    private Label _memorialLabel = null!;
    private GridContainer _memorialGrid = null!;
    private Label _debtLabel = null!;
    private GridContainer _debtGrid = null!;

    public override void _Ready()
    {
        _bridge = GetNode<SimulationBridge>("/root/SimulationBridge");

        // Title
        var title = new Label { Text = "商贾生涯" };
        title.AddThemeFontSizeOverride("font_size", 20);
        AddChild(title);

        // Player identity
        _identityLabel = new Label { Text = "" };
        _identityLabel.AddThemeFontSizeOverride("font_size", 16);
        AddChild(_identityLabel);

        _identityDescription = new Label { Text = "" };
        _identityDescription.AddThemeFontOverride("font", null);
        _identityDescription.AddThemeColorOverride("font_color", new Color(0.7f, 0.7f, 0.7f));
        AddChild(_identityDescription);

        // Annual copper quota
        var quotaTitle = new Label { Text = "年度洋铜配额" };
        AddChild(quotaTitle);
        _quotaLabel = new Label { Text = "" };
        AddChild(_quotaLabel);

        // Reputation badge
        var repTitle = new Label { Text = "四民声望" };
        AddChild(repTitle);
        _reputationLabel = new Label { Text = "" };
        _reputationLabel.AddThemeFontSizeOverride("font_size", 18);
        AddChild(_reputationLabel);

        // Wealth ideology scale
        var ideologyTitle = new Label { Text = "财观念刻度" };
        AddChild(ideologyTitle);
        _ideologyLabel = new Label { Text = "" };
        _ideologyLabel.AddThemeFontSizeOverride("font_size", 16);
        AddChild(_ideologyLabel);
        _ideologyDescription = new Label { Text = "" };
        _ideologyDescription.AddThemeColorOverride("font_color", new Color(0.7f, 0.7f, 0.7f));
        AddChild(_ideologyDescription);
        _ideologyBar = new ProgressBar { MinValue = -1000, MaxValue = 1000, CustomMinimumSize = new Vector2(0, 20) };
        AddChild(_ideologyBar);

        // Memorials
        var memorialTitle = new Label { Text = "经世策论" };
        AddChild(memorialTitle);
        _memorialLabel = new Label { Text = "点击策论以呈递：" };
        AddChild(_memorialLabel);
        _memorialGrid = new GridContainer { Columns = 2 };
        AddChild(_memorialGrid);

        // 先铜后帑·户部期票 (Copper First promissory notes)
        var debtTitle = new Label { Text = "先铜后帑·户部期票" };
        debtTitle.AddThemeFontSizeOverride("font_size", 16);
        AddChild(debtTitle);
        _debtLabel = new Label { Text = "暂无未结期票" };
        AddChild(_debtLabel);
        _debtGrid = new GridContainer { Columns = 2 };
        AddChild(_debtGrid);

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

        // Player identity
        if (_snapshot.PlayerIdentity is not null)
        {
            var id = _snapshot.PlayerIdentity;
            string kindName = id.Kind == "ImperialMerchant" ? "内务府官商" : "江浙民商";
            _identityLabel.Text = $"{id.Name} ({kindName})";
            _identityDescription.Text = id.Description;
        }
        else
        {
            _identityLabel.Text = "未选择身份";
            _identityDescription.Text = "";
        }

        // Annual copper quota
        if (_snapshot.CurrentQuota is not null)
        {
            var quota = _snapshot.CurrentQuota;
            int pct = quota.RequiredCopperMg > 0
                ? (int)(quota.DeliveredCopperMg * 100 / quota.RequiredCopperMg)
                : 0;
            string status = quota.IsSettled
                ? (quota.WasMet ? "✓ 已达成" : "✗ 未达成")
                : $"进行中 ({pct}%)";
            _quotaLabel.Text = $"第{quota.Year}年：需 {quota.RequiredCopperMg}mg，已交 {quota.DeliveredCopperMg}mg — {status}";
        }
        else
        {
            _quotaLabel.Text = "无年度配额（民商身份）";
        }

        // Reputation
        var rep = _snapshot.Reputation;
        _reputationLabel.Text = $"{rep.CurrentClassName}  (声望 {rep.ReputationPoints}，贸易 {rep.TotalTradeVolumeMg}mg，策论 {rep.MemorialsSubmitted}，解危 {rep.CrisesResolved})";

        // Wealth ideology
        var ideology = _snapshot.WealthIdeology;
        _ideologyLabel.Text = $"{ideology.Label} ({ideology.Value})";
        _ideologyDescription.Text = ideology.Description;
        _ideologyBar.Value = ideology.Value;

        // Memorials
        ClearGrid(_memorialGrid);
        foreach (var memorial in _snapshot.AvailableMemorials.Where(m => m.IsAvailable))
        {
            AddMemorialRow(memorial);
        }

        // 先铜后帑·户部期票
        ClearGrid(_debtGrid);
        var openDebts = _snapshot.DebtContracts
            .Where(d => !d.IsSettled)
            .OrderBy(d => d.DaysRemaining)
            .ToList();
        if (openDebts.Count == 0)
        {
            _debtLabel.Text = "暂无未结期票";
        }
        else
        {
            _debtLabel.Text = $"共 {openDebts.Count} 张未结期票：";
            foreach (var debt in openDebts)
            {
                AddDebtRow(debt);
            }
        }
    }

    private void AddDebtRow(DebtContractDto debt)
    {
        string status = debt.IsOverdue
            ? "逾期"
            : $"剩 {debt.DaysRemaining} 日";
        string text = $"户部期票 #{debt.Id} · 债权人 {debt.CreditorHouseName} · 债务人 {debt.DebtorOfficeName} · 期铜批 {debt.PromisedLotId}";
        var label = new Label { Text = text, CustomMinimumSize = new Vector2(360, 0) };
        var statusLabel = new Label { Text = status };
        statusLabel.AddThemeColorOverride("font_color", debt.IsOverdue ? new Color(0.65f, 0.20f, 0.16f) : new Color(0.18f, 0.42f, 0.37f));
        _debtGrid.AddChild(label);
        _debtGrid.AddChild(statusLabel);
    }

    private void AddMemorialRow(MemorialDto memorial)
    {
        string text = $"{memorial.Name} ({memorial.Author}, {memorial.Year}年)";
        var label = new Label { Text = text, CustomMinimumSize = new Vector2(320, 0) };
        var button = new Button { Text = "呈递" };
        string memorialId = memorial.Id;
        button.Pressed += () => OnSubmitMemorial(memorialId, memorial.Name);
        _memorialGrid.AddChild(label);
        _memorialGrid.AddChild(button);
    }

    private void OnSubmitMemorial(string memorialId, string memorialName)
    {
        _bridge.EnqueueSubmitMemorial(memorialId);
        _memorialLabel.Text = $"已呈递：{memorialName}";
    }

    private static void ClearGrid(GridContainer grid)
    {
        foreach (var child in grid.GetChildren().ToList())
        {
            grid.RemoveChild(child);
            child.QueueFree();
        }
    }
}
