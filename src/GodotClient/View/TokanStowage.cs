using Godot;
using System.Linq;
using SilverCopper.GodotClient.Bridge;

namespace SilverCopper.GodotClient.View;

/// <summary>
/// Center panel: ship hold vs warehouse lot/stack grid, with TransferLot.
/// Consumes only Bridge DTOs and dispatches commands through SimulationBridge.
/// </summary>
public partial class TokanStowage : VBoxContainer
{
    private SimulationBridge _bridge = null!;
    private WorldSnapshotDto? _snapshot;

    private Label _title = null!;
    private Label _shipHoldInfo = null!;
    private ProgressBar _slotBar = null!;
    private ProgressBar _massBar = null!;
    private Label _nagasakiWarning = null!;
    private GridContainer _shipGrid = null!;
    private GridContainer _warehouseGrid = null!;
    private Label _warehouseLabel = null!;
    private Label _status = null!;

    // Xuan paper / ink-wash palette
    private static readonly Color PaperBg = new(0.953f, 0.918f, 0.847f);
    private static readonly Color PaperDark = new(0.922f, 0.878f, 0.784f);
    private static readonly Color InkBorder = new(0.227f, 0.196f, 0.173f);
    private static readonly Color InkPrimary = new(0.137f, 0.118f, 0.102f);
    private static readonly Color InkSecondary = new(0.4f, 0.357f, 0.314f);
    private static readonly Color Vermilion = new(0.651f, 0.204f, 0.161f);
    private static readonly Color CopperGreen = new(0.176f, 0.416f, 0.369f);
    private static readonly Color OceanNavy = new(0.149f, 0.263f, 0.369f);
    private static readonly Color SilverGrey = new(0.478f, 0.510f, 0.533f);
    private static readonly Color Amber = new(0.788f, 0.612f, 0.322f);

    public override void _Ready()
    {
        _bridge = GetNode<SimulationBridge>("/root/SimulationBridge");

        _title = new Label { Text = "唐馆配载" };
        _title.AddThemeColorOverride("font_color", InkPrimary);
        AddChild(_title);

        // Ship hold capacity info
        _shipHoldInfo = new Label { Text = "" };
        _shipHoldInfo.AddThemeColorOverride("font_color", InkSecondary);
        AddChild(_shipHoldInfo);

        // Slot load bar
        var slotLabel = new Label { Text = "格位占用" };
        slotLabel.AddThemeColorOverride("font_color", InkSecondary);
        AddChild(slotLabel);
        _slotBar = new ProgressBar { MinValue = 0, MaxValue = 100, CustomMinimumSize = new Vector2(0, 20) };
        AddChild(_slotBar);

        // Mass load bar (waterline)
        var massLabel = new Label { Text = "载水线 (载重占用)" };
        massLabel.AddThemeColorOverride("font_color", InkSecondary);
        AddChild(massLabel);
        _massBar = new ProgressBar { MinValue = 0, MaxValue = 100, CustomMinimumSize = new Vector2(0, 20) };
        AddChild(_massBar);

        // Nagasaki warning
        _nagasakiWarning = new Label { Text = "" };
        _nagasakiWarning.AddThemeColorOverride("font_color", Vermilion);
        AddChild(_nagasakiWarning);

        var shipLabel = new Label { Text = "船舱 (ShinpaiShip)" };
        shipLabel.AddThemeColorOverride("font_color", InkPrimary);
        AddChild(shipLabel);
        _shipGrid = new GridContainer { Columns = 2 };
        AddChild(_shipGrid);

        _warehouseLabel = new Label { Text = "宁波仓库" };
        _warehouseLabel.AddThemeColorOverride("font_color", InkPrimary);
        AddChild(_warehouseLabel);
        _warehouseGrid = new GridContainer { Columns = 2 };
        AddChild(_warehouseGrid);

        _status = new Label { Text = "" };
        _status.AddThemeColorOverride("font_color", InkSecondary);
        AddChild(_status);

        _bridge.SnapshotReady += OnSnapshot;

        // The autoload pushed the opening snapshot before this scene's _Ready.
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

        ClearGrid(_shipGrid);
        ClearGrid(_warehouseGrid);

        // Ship hold capacity display
        var ship = _snapshot.Ships.FirstOrDefault();
        if (ship is not null)
        {
            int slotPct = ship.GridSlots > 0
                ? (int)(ship.OccupiedSlots * 100L / ship.GridSlots)
                : 0;
            long massPct = ship.MaxCargoMassMg > 0
                ? (int)(ship.CurrentCargoMassMg * 100L / ship.MaxCargoMassMg)
                : 0;

            _shipHoldInfo.Text = $"船舱：{ship.Name} @ {ship.CurrentPortId}  格位 {ship.OccupiedSlots}/{ship.GridSlots}  载重 {ship.CurrentCargoMassMg}/{ship.MaxCargoMassMg} mg";
            _slotBar.Value = slotPct;
            _massBar.Value = massPct;

            // Nagasaki warning: check if ship is heading to Nagasaki and lacks pigs/provisions
            bool headingToNagasaki = ship.IsSailing
                && (ship.EdgeTo == "nagasaki" || ship.EdgeTo == "长崎");
            bool hasPigs = _snapshot.Stacks.Any(s => s.LocationId == "hold_ship" && s.GoodId == "live_pigs");
            bool hasProvisions = _snapshot.Stacks.Any(s => s.LocationId == "hold_ship" && s.GoodId == "provisions");

            if (headingToNagasaki && (!hasPigs || !hasProvisions))
            {
                var missing = new System.Collections.Generic.List<string>();
                if (!hasPigs) missing.Add("活猪");
                if (!hasProvisions) missing.Add("口粮");
                _nagasakiWarning.Text = $"⚠ 驶往长崎：船舱缺少{string.Join("/", missing)}，若遇闭风滞留唐馆，每日将按国内5倍物价消耗白银！";
            }
            else
            {
                _nagasakiWarning.Text = "";
            }
        }

        string currentPortId = ship?.CurrentPortId ?? "ningbo";
        string warehouseId = currentPortId == "nagasaki" ? "wh_nagasaki" : "wh_ningbo";
        _warehouseLabel.Text = currentPortId == "nagasaki" ? "长崎唐馆仓库" : "宁波仓库";

        // Lots in ship hold
        foreach (var lot in _snapshot.Lots.Where(l => l.LocationId == "hold_ship"))
        {
            AddLotCard(_shipGrid, lot, isInShip: true, warehouseId);
        }
        // Stacks in ship hold
        foreach (var stack in _snapshot.Stacks.Where(s => s.LocationId == "hold_ship"))
        {
            AddStackCard(_shipGrid, stack, isInShip: true, warehouseId);
        }

        // Lots in warehouse
        foreach (var lot in _snapshot.Lots.Where(l => l.LocationId == warehouseId))
        {
            AddLotCard(_warehouseGrid, lot, isInShip: false, warehouseId);
        }
        // Stacks in warehouse
        foreach (var stack in _snapshot.Stacks.Where(s => s.LocationId == warehouseId))
        {
            AddStackCard(_warehouseGrid, stack, isInShip: false, warehouseId);
        }

        _status.Text = "点击批次/货物卡片上的「装入船舱 / 卸至仓库」按钮即可一键双向配载。";
    }

    /// <summary>Builds a color-coded stowage card for a currency lot with a 1-click dual-way transfer button.</summary>
    private void AddLotCard(GridContainer grid, LotDto lot, bool isInShip, string warehouseId)
    {
        // Color-code by dominant metal: copper lots green, silver lots grey.
        Color accent = lot.CopperPurityBps >= lot.SilverPurityBps ? CopperGreen : SilverGrey;
        string purity = $"银{lot.SilverPurityBps / 100.0:0.0}% 铜{lot.CopperPurityBps / 100.0:0.0}%";
        string text = $"#{lot.LotId} {lot.CurrencyName} {lot.WeightMg}mg {purity} 面额{lot.NominalCount}{lot.NominalUnit}";

        var card = MakeCard(text, accent);
        grid.AddChild(card);

        // 1-click dual-way transfer button
        var button = new Button
        {
            Text = isInShip ? "卸至仓库" : "装入船舱",
            CustomMinimumSize = new Vector2(0, 28),
        };
        button.AddThemeColorOverride("font_color", InkPrimary);
        long lotId = lot.LotId;
        string target = isInShip ? warehouseId : "hold_ship";
        button.Pressed += () => TransferLot(lotId, target);
        grid.AddChild(button);
    }

    /// <summary>Builds a color-coded stowage card for a good stack with a 1-click dual-way transfer button.</summary>
    private void AddStackCard(GridContainer grid, GoodStackDto stack, bool isInShip, string warehouseId)
    {
        Color accent = GoodAccent(stack.GoodId);
        string text = $"#{stack.StackId} {stack.GoodName} x{stack.Quantity} (质{stack.QualityBps / 100.0:0.0}%)";

        var card = MakeCard(text, accent);
        grid.AddChild(card);

        var button = new Button
        {
            Text = isInShip ? "卸至仓库" : "装入船舱",
            CustomMinimumSize = new Vector2(0, 28),
        };
        button.AddThemeColorOverride("font_color", InkPrimary);
        long stackId = stack.StackId;
        string target = isInShip ? warehouseId : "hold_ship";
        button.Pressed += () => TransferStack(stackId, target);
        grid.AddChild(button);
    }

    private static PanelContainer MakeCard(string text, Color accent)
    {
        var card = new PanelContainer
        {
            CustomMinimumSize = new Vector2(320, 0),
            TooltipText = text,
        };
        card.AddThemeStyleboxOverride("panel", MakeStyleBox(accent));
        var label = new Label { Text = text };
        label.AddThemeColorOverride("font_color", InkPrimary);
        card.AddChild(label);
        return card;
    }

    private static StyleBoxFlat MakeStyleBox(Color accent)
    {
        var sb = new StyleBoxFlat
        {
            BgColor = PaperDark,
            BorderColor = InkBorder,
            BorderWidthLeft = 4,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 4,
            CornerRadiusTopRight = 4,
            CornerRadiusBottomLeft = 4,
            CornerRadiusBottomRight = 4,
        };
        // Left accent bar via a thin colored border on the left edge.
        sb.BorderColor = accent;
        return sb;
    }

    private static Color GoodAccent(string goodId) => goodId switch
    {
        "raw_silk" => Vermilion,
        "live_pigs" => new Color(0.35f, 0.55f, 0.30f),
        "sea_cucumber" => OceanNavy,
        "provisions" => Amber,
        _ => InkSecondary,
    };

    private void TransferLot(long lotId, string targetLocationId)
    {
        string? err = _bridge.EnqueueTransferLot(lotId, targetLocationId);
        if (err is not null)
        {
            _status.Text = $"转移失败：{err}";
        }
        else
        {
            _status.Text = $"已入队转移批次 #{lotId} → {targetLocationId}";
        }
    }

    private void TransferStack(long stackId, string targetLocationId)
    {
        string? err = _bridge.EnqueueTransferStack(stackId, targetLocationId);
        if (err is not null)
        {
            _status.Text = $"转移失败：{err}";
        }
        else
        {
            _status.Text = $"已入队转移货物 #{stackId} → {targetLocationId}";
        }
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
