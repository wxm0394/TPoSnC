using Godot;
using System.Text;
using SilverCopper.GodotClient.Bridge;

namespace SilverCopper.GodotClient.View;

public partial class PolicyMirrorPanel : PanelContainer
{
    private Label _qingRegimeLabel = null!;
    private Label _japanRegimeLabel = null!;
    private Label _shinpaiQuotaLabel = null!;
    private Label _mintPolicyLabel = null!;

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(0, 70);

        var style = new StyleBoxFlat
        {
            BgColor = Color.FromHtml("#F3EAD8"),
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            BorderColor = Color.FromHtml("#3A322C"),
            CornerRadiusTopLeft = 4,
            CornerRadiusTopRight = 4,
            CornerRadiusBottomLeft = 4,
            CornerRadiusBottomRight = 4,
            ContentMarginLeft = 12,
            ContentMarginTop = 8,
            ContentMarginRight = 12,
            ContentMarginBottom = 8
        };
        AddThemeStyleboxOverride("panel", style);

        var mainHBox = new HBoxContainer();
        mainHBox.AddThemeConstantOverride("separation", 24);
        AddChild(mainHBox);

        // Qing Regime Section
        var qingBox = new VBoxContainer();
        mainHBox.AddChild(qingBox);

        var qingTitle = new Label { Text = "【大清制度状态机】" };
        qingTitle.AddThemeColorOverride("font_color", Color.FromHtml("#A63429"));
        qingTitle.AddThemeFontSizeOverride("font_size", 13);
        qingBox.AddChild(qingTitle);

        _qingRegimeLabel = new Label { Text = "海禁/钱制: 展海令 | 1.4钱黄钱" };
        _qingRegimeLabel.AddThemeColorOverride("font_color", Color.FromHtml("#231E1A"));
        _qingRegimeLabel.AddThemeFontSizeOverride("font_size", 12);
        qingBox.AddChild(_qingRegimeLabel);

        // Japan Regime Section
        var japanBox = new VBoxContainer();
        mainHBox.AddChild(japanBox);

        var japanTitle = new Label { Text = "【德川幕府状态机】" };
        japanTitle.AddThemeColorOverride("font_color", Color.FromHtml("#2D6A5E"));
        japanTitle.AddThemeFontSizeOverride("font_size", 13);
        japanBox.AddChild(japanTitle);

        _japanRegimeLabel = new Label { Text = "长崎令: 庆长丁银 (80%) | 自由市易" };
        _japanRegimeLabel.AddThemeColorOverride("font_color", Color.FromHtml("#231E1A"));
        _japanRegimeLabel.AddThemeFontSizeOverride("font_size", 12);
        japanBox.AddChild(_japanRegimeLabel);

        // Shinpai / Quota State
        var quotaBox = new VBoxContainer();
        mainHBox.AddChild(quotaBox);

        var quotaTitle = new Label { Text = "【信牌与官搭】" };
        quotaTitle.AddThemeColorOverride("font_color", Color.FromHtml("#A63429"));
        quotaTitle.AddThemeFontSizeOverride("font_size", 13);
        quotaBox.AddChild(quotaTitle);

        _shinpaiQuotaLabel = new Label { Text = "岁限信牌: 70艘 | 官搭先铜后帑: 60%" };
        _shinpaiQuotaLabel.AddThemeColorOverride("font_color", Color.FromHtml("#231E1A"));
        _shinpaiQuotaLabel.AddThemeFontSizeOverride("font_size", 12);
        quotaBox.AddChild(_shinpaiQuotaLabel);

        // Currency / Minting Status
        var mintBox = new VBoxContainer();
        mintBox.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        mainHBox.AddChild(mintBox);

        var mintTitle = new Label { Text = "【私销与合金】" };
        mintTitle.AddThemeColorOverride("font_color", Color.FromHtml("#2D6A5E"));
        mintTitle.AddThemeFontSizeOverride("font_size", 13);
        mintBox.AddChild(mintTitle);

        _mintPolicyLabel = new Label { Text = "铸钱配比: 标准紫铜/黄钱" };
        _mintPolicyLabel.AddThemeColorOverride("font_color", Color.FromHtml("#231E1A"));
        _mintPolicyLabel.AddThemeFontSizeOverride("font_size", 12);
        mintBox.AddChild(_mintPolicyLabel);

        var bridge = GetTree().Root.GetNodeOrNull<SimulationBridge>("SimulationBridge");
        if (bridge != null)
        {
            bridge.SnapshotReady += OnSnapshot;
            if (bridge.LatestSnapshot != null)
            {
                OnSnapshot(bridge.LatestSnapshot);
            }
        }
    }

    private void OnSnapshot(WorldSnapshotDto snapshot)
    {
        var policy = snapshot.Policy;
        int yr = snapshot.Clock.Year;

        // Qing State machine logic based on policy snapshot
        string seaBanState = yr < 1684 ? "迁界禁海" : "展海开洋";
        string cashWeight;
        if (policy != null && policy.QingStandardCashWeightMg <= 3730)
        {
            cashWeight = "1.0钱黄钱";
        }
        else if (policy != null && policy.QianlongTinBpsOverride >= 0)
        {
            cashWeight = "1.4钱乾隆青钱";
        }
        else
        {
            cashWeight = "1.4钱黄钱";
        }
        _qingRegimeLabel.Text = $"海禁/钱制: {seaBanState} | {cashWeight}";

        // Japan State machine logic based on policy snapshot
        string japanPurity = "庆长丁银 (80%)";
        if (policy != null && policy.HoeiSilverPurityBpsOverride >= 0)
        {
            japanPurity = $"宝永四宝银 ({policy.HoeiSilverPurityBpsOverride / 100}%)";
        }
        else if (policy != null && policy.GenrokuChoginSilverPurityBpsOverride >= 0)
        {
            japanPurity = $"元禄改铸银 ({policy.GenrokuChoginSilverPurityBpsOverride / 100}%)";
        }
        else if (yr >= 1715)
        {
            japanPurity = "正德/乾字银 (84%/30%)";
        }

        string barterState = (policy != null && policy.RequireSeafoodBarterForCopper) ? "俵物海产强制代物替" : "自由银钱市易";
        _japanRegimeLabel.Text = $"长崎令: {japanPurity} | {barterState}";

        // Shinpai Quota
        int shinpaiQuota = policy != null ? policy.AnnualShinpaiQuota : (yr >= 1715 ? 30 : (yr >= 1688 ? 70 : 100));
        int ratioPct = policy != null ? policy.CopperFirstOfficialRatioPct : 60;
        _shinpaiQuotaLabel.Text = $"岁限信牌: {shinpaiQuota}艘 | 官搭先铜后帑: {ratioPct}%";

        // Minting alloy / private melt
        if (policy != null && policy.QianlongTinBpsOverride >= 0)
        {
            int tinPct = policy.QianlongTinBpsOverride / 100;
            int meltWedgePct = policy.QianlongPrivateMeltWedgeBpsOverride >= 0 ? policy.QianlongPrivateMeltWedgeBpsOverride / 100 : 12;
            _mintPolicyLabel.Text = $"铸钱配比: 乾隆青钱 (加锡{tinPct}% / 私销门槛{meltWedgePct}%)";
        }
        else
        {
            _mintPolicyLabel.Text = "铸钱配比: 标准紫铜黄钱";
        }
    }
}
