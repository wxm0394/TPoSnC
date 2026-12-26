using Godot;
using System.Linq;
using SilverCopper.GodotClient.Bridge;

namespace SilverCopper.GodotClient.View;

/// <summary>
/// Bottom tab: 市易交易 (port market & 代物替 barter). Issues
/// PlaceCurrencyOrder / PlaceBarterOrder through the SimulationBridge.
/// Consumes only Bridge DTOs (WorldSnapshotDto Lots/Stacks/Prices) and never
/// references CoreSim types.
/// </summary>
public partial class PortTradePanel : VBoxContainer
{
    private SimulationBridge _bridge = null!;
    private WorldSnapshotDto? _snapshot;

    // Currency-order section
    private Label _currencyStatus = null!;
    private GridContainer _currencyGrid = null!;

    // Barter section
    private Label _barterStatus = null!;
    private GridContainer _barterGrid = null!;

    // Xuan paper / ink-wash palette (mirrors TokanStowage)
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

        // ---- 市易交易 (currency orders) ----
        var title = new Label { Text = "市易交易 · 宁波/乍浦 现银买卖" };
        title.AddThemeColorOverride("font_color", InkPrimary);
        AddChild(title);

        var hint = new Label { Text = "买：以银批作押金挂单；卖：以货堆作押金挂单。成交后按市价交割。" };
        hint.AddThemeColorOverride("font_color", InkSecondary);
        AddChild(hint);

        _currencyStatus = new Label { Text = "" };
        _currencyStatus.AddThemeColorOverride("font_color", InkSecondary);
        AddChild(_currencyStatus);

        _currencyGrid = new GridContainer { Columns = 2 };
        AddChild(_currencyGrid);

        // ---- 长崎代物替 (barter) ----
        var barterTitle = new Label { Text = "长崎代物替 · 以货易货（银仅作计价，不交割）" };
        barterTitle.AddThemeColorOverride("font_color", InkPrimary);
        AddChild(barterTitle);

        var barterHint = new Label { Text = "以丝绸换铜/海参，按银两计价，双方均不转移白银。" };
        barterHint.AddThemeColorOverride("font_color", InkSecondary);
        AddChild(barterHint);

        _barterStatus = new Label { Text = "" };
        _barterStatus.AddThemeColorOverride("font_color", InkSecondary);
        AddChild(_barterStatus);

        _barterGrid = new GridContainer { Columns = 2 };
        AddChild(_barterGrid);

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

        ClearGrid(_currencyGrid);
        ClearGrid(_barterGrid);

        // ---- Currency orders: quick presets for Ningbo/Zhapu ----
        // Buy live pigs / provisions, escrowing a silver lot from the Ningbo warehouse.
        var silverLot = _snapshot.Lots
            .Where(l => l.LocationId == "wh_ningbo" && l.SilverPurityBps >= l.CopperPurityBps)
            .OrderByDescending(l => l.WeightMg)
            .FirstOrDefault();
        if (silverLot is not null)
        {
            AddCurrencyBuyButton("宁波买生猪", "ningbo_zhapu", "live_pigs", silverLot, 10, 120);
            AddCurrencyBuyButton("宁波买口粮", "ningbo_zhapu", "provisions", silverLot, 20, 60);
        }
        else
        {
            AddDisabledNote("宁波仓库无银批，无法挂买单（先经唐馆配载装入银两）。");
        }

        // Sell copper ingot at Ningbo/Zhapu, escrowing a copper stack.
        var copperStack = _snapshot.Stacks
            .Where(s => s.LocationId == "wh_ningbo" && s.GoodId == "copper_ingot")
            .OrderByDescending(s => s.Quantity)
            .FirstOrDefault();
        if (copperStack is not null)
        {
            AddCurrencySellButton("宁波卖铜锭", "ningbo_zhapu", "copper_ingot", copperStack, 100, 200);
        }
        else
        {
            AddDisabledNote("宁波仓库无铜锭货堆，无法挂卖单。");
        }

        // ---- Barter: Nagasaki 代物替 ----
        var silkStack = _snapshot.Stacks
            .Where(s => s.LocationId == "hold_ship" && s.GoodId == "raw_silk")
            .OrderByDescending(s => s.Quantity)
            .FirstOrDefault();
        if (silkStack is not null)
        {
            AddBarterButton("长崎·生丝换铜", "nagasaki", silkStack, "copper_ingot", 50, 300);
            AddBarterButton("长崎·生丝换海参", "nagasaki", silkStack, "sea_cucumber", 20, 400);
        }
        else
        {
            AddDisabledNote("船舱无生丝货堆，无法在长崎代物替。");
        }
    }

    private void AddCurrencyBuyButton(string label, string portId, string goodId, LotDto escrowLot, long qty, long pricePerUnit)
    {
        var button = new Button
        {
            Text = $"{label}（押银批#{escrowLot.LotId}，买{qty}，每单位{pricePerUnit}文）",
            CustomMinimumSize = new Vector2(0, 30),
        };
        button.AddThemeColorOverride("font_color", InkPrimary);
        long lotId = escrowLot.LotId;
        button.Pressed += () => PlaceCurrencyOrder(portId, isBuy: true, lotId, 0, goodId, qty, pricePerUnit);
        _currencyGrid.AddChild(button);
    }

    private void AddCurrencySellButton(string label, string portId, string goodId, GoodStackDto escrowStack, long qty, long pricePerUnit)
    {
        var button = new Button
        {
            Text = $"{label}（押货堆#{escrowStack.StackId}，卖{qty}，每单位{pricePerUnit}文）",
            CustomMinimumSize = new Vector2(0, 30),
        };
        button.AddThemeColorOverride("font_color", InkPrimary);
        long stackId = escrowStack.StackId;
        button.Pressed += () => PlaceCurrencyOrder(portId, isBuy: false, 0, stackId, goodId, qty, pricePerUnit);
        _currencyGrid.AddChild(button);
    }

    private void AddBarterButton(string label, string portId, GoodStackDto escrowStack, string wantsGoodId, long wantsQty, long numerairePerUnit)
    {
        var button = new Button
        {
            Text = $"{label}（押货堆#{escrowStack.StackId}，换{wantsQty}，每单位{numerairePerUnit}两计价）",
            CustomMinimumSize = new Vector2(0, 30),
        };
        button.AddThemeColorOverride("font_color", InkPrimary);
        long stackId = escrowStack.StackId;
        button.Pressed += () => PlaceBarterOrder(portId, isBuy: true, stackId, wantsGoodId, wantsQty, numerairePerUnit);
        _barterGrid.AddChild(button);
    }

    private void AddDisabledNote(string text)
    {
        var note = new Label { Text = text };
        note.AddThemeColorOverride("font_color", InkSecondary);
        note.CustomMinimumSize = new Vector2(0, 30);
        _currencyGrid.AddChild(note);
    }

    private void PlaceCurrencyOrder(string portId, bool isBuy, long escrowLotId, long escrowStackId, string goodId, long qty, long pricePerUnit)
    {
        string? err = _bridge.EnqueuePlaceCurrencyOrder(portId, isBuy, escrowLotId, escrowStackId, goodId, qty, pricePerUnit);
        _currencyStatus.Text = err is null
            ? $"已入队{(isBuy ? "买" : "卖")}单：{goodId} x{qty} @ {portId}"
            : $"挂单失败：{err}";
    }

    private void PlaceBarterOrder(string portId, bool isBuy, long escrowStackId, string wantsGoodId, long wantsQty, long numerairePerUnit)
    {
        string? err = _bridge.EnqueuePlaceBarterOrder(portId, isBuy, escrowStackId, wantsGoodId, wantsQty, numerairePerUnit);
        _barterStatus.Text = err is null
            ? $"已入队代物替单：换{wantsGoodId} x{wantsQty} @ {portId}（银仅计价）"
            : $"代物替失败：{err}";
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
