using Godot;
using System.Collections.Generic;
using System.Linq;
using SilverCopper.GodotClient.Bridge;

namespace SilverCopper.GodotClient.View;

/// <summary>
/// Left panel: ink-wash sea chart with 6 global resonance seal nodes, dynamic monsoon
/// streamlines, moving ship, intel-fog price panel, and vermilion crisis banners.
/// Consumes only Bridge DTOs.
/// </summary>
public partial class MacroFlowMap : Control
{
    private SimulationBridge _bridge = null!;
    private WorldSnapshotDto? _snapshot;

    // Xuan paper & ink-wash palette
    private static readonly Color PaperBg = new(0.953f, 0.918f, 0.847f);        // #F3EAD8
    private static readonly Color PaperDark = new(0.922f, 0.878f, 0.784f);      // #EBE0C8
    private static readonly Color InkBorder = new(0.227f, 0.196f, 0.173f);      // #3A322C
    private static readonly Color InkPrimary = new(0.137f, 0.118f, 0.102f);     // #231E1A
    private static readonly Color InkSecondary = new(0.400f, 0.357f, 0.314f);   // #665B50
    private static readonly Color Vermilion = new(0.651f, 0.204f, 0.161f);      // #A63429
    private static readonly Color CopperGreen = new(0.176f, 0.416f, 0.369f);    // #2D6A5E
    private static readonly Color OceanNavy = new(0.149f, 0.263f, 0.369f);      // #26435E
    private static readonly Color SilverGrey = new(0.478f, 0.510f, 0.533f);     // #7A8288
    private static readonly Color GridInk = new(0.82f, 0.76f, 0.66f, 0.55f);

    // Port positions (normalized 0-1, will be scaled to control rect)
    // 6-node layout: Ningbo center-left, Nagasaki right, Manila top-right,
    // Canton bottom-left, Kyakhta far-left, Ryukyu bottom-right
    private static readonly Dictionary<string, Vector2> PortPositions = new()
    {
        ["ningbo_zhapu"]  = new(0.22f, 0.50f),
        ["nagasaki"]      = new(0.82f, 0.35f),
        ["manila"]        = new(0.78f, 0.75f),
        ["canton_macau"]  = new(0.30f, 0.82f),
        ["kyakhta"]       = new(0.08f, 0.25f),
        ["ryukyu_annam"]  = new(0.55f, 0.88f),
    };

    // Port display names (Chinese)
    private static readonly Dictionary<string, string> PortNames = new()
    {
        ["ningbo_zhapu"]  = "宁波/乍浦",
        ["nagasaki"]      = "长崎",
        ["manila"]        = "马尼拉",
        ["canton_macau"]  = "广州/澳门",
        ["kyakhta"]       = "恰克图",
        ["ryukyu_annam"]  = "琉球/安南",
    };

    // Ship visual state
    private Vector2 _shipVisualPos = new(0.22f, 0.50f);

    public override void _Ready()
    {
        _bridge = GetNode<SimulationBridge>("/root/SimulationBridge");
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
        UpdateShipVisual(snapshot);
        QueueRedraw();
    }

    private void UpdateShipVisual(WorldSnapshotDto snapshot)
    {
        var ship = snapshot.Ships.FirstOrDefault(s => s.Name == "ShinpaiShip");
        if (ship is null) return;

        if (ship.IsSailing && ship.EdgeFrom is not null && ship.EdgeTo is not null)
        {
            Vector2 from = GetPortPos(ship.EdgeFrom);
            Vector2 to = GetPortPos(ship.EdgeTo);
            float t = (float)ship.DaysAtSea / System.Math.Max(1, ship.TravelDays);
            _shipVisualPos = from.Lerp(to, t);
        }
        else if (PortPositions.TryGetValue(ship.CurrentPortId, out var pos))
        {
            _shipVisualPos = pos;
        }
    }

    private static Vector2 GetPortPos(string portId)
    {
        return PortPositions.TryGetValue(portId, out var pos) ? pos : new Vector2(0.5f, 0.5f);
    }

    public override void _Draw()
    {
        if (_snapshot is null) return;

        var rect = GetRect();
        float w = rect.Size.X;
        float h = rect.Size.Y;

        // 1. Ink-wash sea chart background & rhumb grid
        DrawSeaChartBackground(rect);

        // 2. Dynamic monsoon streamlines (SW in summer, NE in winter)
        DrawMonsoonStreamlines(rect);

        // 3. Draw routes
        DrawRoutes(rect);

        // 4. Draw 6-port seal nodes
        foreach (var kvp in PortPositions)
        {
            DrawPort(kvp.Value * new Vector2(w, h), PortNames[kvp.Key], kvp.Key);
        }

        // 5. Draw ship token
        DrawShipToken(rect);

        // 6. Draw intel-fog price panel
        DrawPricePanel(rect);

        // 7. Draw crisis banners in vermilion seal frame style
        DrawCrisisBanners(rect);
    }

    private void DrawSeaChartBackground(Rect2 rect)
    {
        // Xuan paper base
        DrawRect(rect, PaperBg);

        // Subtle ink-wash ocean contour bands (horizontal wave lines)
        for (int i = 1; i < 8; i++)
        {
            float y = rect.Size.Y * i / 8f;
            DrawLine(new Vector2(0, y), new Vector2(rect.Size.X, y), new Color(0.82f, 0.76f, 0.66f, 0.35f), 1f);
        }

        // Rhumb lines radiating from Ningbo (center-left) like a portolan chart
        Vector2 origin = GetPortPos("ningbo_zhapu") * rect.Size;
        float maxR = rect.Size.Length();
        for (int deg = 0; deg < 360; deg += 30)
        {
            float rad = Mathf.DegToRad(deg);
            Vector2 dir = new(Mathf.Cos(rad), Mathf.Sin(rad));
            DrawLine(origin, origin + dir * maxR, GridInk, 1f);
        }

        // Compass rose ring around Ningbo
        DrawArc(origin, 42f, 0, Mathf.Tau, 48, new Color(0.4f, 0.357f, 0.314f, 0.25f), 1.5f);

        // Ink border frame
        DrawRect(rect, InkBorder, false, 2f);
    }

    private void DrawMonsoonStreamlines(Rect2 rect)
    {
        if (_snapshot is null) return;

        int month = _snapshot.Clock.Month;
        bool isSummerMonsoon = month >= 4 && month <= 9; // SW monsoon: flows SW -> NE
        Color streamColor = isSummerMonsoon
            ? new Color(CopperGreen.R, CopperGreen.G, CopperGreen.B, 0.45f)
            : new Color(OceanNavy.R, OceanNavy.G, OceanNavy.B, 0.45f);

        // Draw 5 curved streamlines across the sea chart
        float w = rect.Size.X;
        float h = rect.Size.Y;
        for (int i = 0; i < 5; i++)
        {
            float offset = (i - 2) * 0.12f;
            Vector2 start, end;
            if (isSummerMonsoon)
            {
                // SW -> NE (from lower-left towards upper-right / Nagasaki)
                start = new Vector2(0.08f + offset * 0.4f, 0.88f - i * 0.08f) * new Vector2(w, h);
                end = new Vector2(0.88f + offset * 0.2f, 0.18f + i * 0.08f) * new Vector2(w, h);
            }
            else
            {
                // NE -> SW (from upper-right / Nagasaki towards lower-left)
                start = new Vector2(0.88f + offset * 0.2f, 0.18f + i * 0.08f) * new Vector2(w, h);
                end = new Vector2(0.08f + offset * 0.4f, 0.88f - i * 0.08f) * new Vector2(w, h);
            }

            Vector2 mid = (start + end) * 0.5f + new Vector2(0, -18f);
            DrawPolyline(new[] { start, mid, end }, streamColor, 1.5f, true);

            // Arrowhead at end
            Vector2 dir = (end - mid).Normalized();
            Vector2 perp = new(-dir.Y, dir.X);
            Vector2 tip = end;
            Vector2 left = tip - dir * 10f + perp * 5f;
            Vector2 right = tip - dir * 10f - perp * 5f;
            DrawLine(tip, left, streamColor, 1.5f);
            DrawLine(tip, right, streamColor, 1.5f);
        }

        // Monsoon label in corner
        string monsoonLabel = isSummerMonsoon ? "夏季西南季风 → 长崎" : "冬季东北季风 → 宁波/广州";
        DrawString(GetThemeDefaultFont(), new Vector2(12, 22), monsoonLabel, HorizontalAlignment.Left, -1, 13, streamColor);
    }

    private void DrawRoutes(Rect2 rect)
    {
        if (_snapshot is null) return;

        float w = rect.Size.X;
        float h = rect.Size.Y;

        foreach (var route in _snapshot.Routes)
        {
            Vector2 from = GetPortPos(route.From) * new Vector2(w, h);
            Vector2 to = GetPortPos(route.To) * new Vector2(w, h);

            Color routeColor = route.IsOpenThisMonth
                ? new Color(CopperGreen.R, CopperGreen.G, CopperGreen.B, 0.85f)
                : new Color(Vermilion.R, Vermilion.G, Vermilion.B, 0.55f);
            float thickness = route.RequiresShinpai ? 2.5f : 1.5f;

            if (route.IsOpenThisMonth)
            {
                DrawLine(from, to, routeColor, thickness);
            }
            else
            {
                DrawDashedLine(from, to, routeColor, thickness, 6f);
            }

            // Route label
            Vector2 mid = (from + to) * 0.5f;
            string label = $"{route.Id} ({route.TravelDays}d)";
            if (route.RequiresShinpai) label += " [信牌]";
            DrawString(GetThemeDefaultFont(), mid - new Vector2(60, -10), label, HorizontalAlignment.Center, -1, 11, routeColor);
        }
    }

    private void DrawPort(Vector2 pos, string name, string portId)
    {
        if (_snapshot is null) return;

        var price = _snapshot.Prices.FirstOrDefault(p => p.PortId == portId);
        bool isLive = price is not null && price.IsLive;

        // Seal node color: copper green for live price, silver grey for delayed
        Color sealColor = isLive ? CopperGreen : SilverGrey;

        // Outer seal ring
        DrawCircle(pos, 18f, PaperDark);
        DrawArc(pos, 18f, 0, Mathf.Tau, 32, sealColor, 3f);

        // Inner seal fill
        DrawCircle(pos, 12f, new Color(sealColor.R, sealColor.G, sealColor.B, 0.85f));

        // Port name
        DrawString(GetThemeDefaultFont(), pos + new Vector2(-40, 34), name, HorizontalAlignment.Center, 40, 13, InkPrimary);

        // Price / delay text
        if (price is not null)
        {
            if (isLive)
            {
                string priceText = $"{price.CopperMgPerWen} mg/文";
                DrawString(GetThemeDefaultFont(), pos + new Vector2(-40, 48), priceText, HorizontalAlignment.Center, 40, 11, CopperGreen);
            }
            else
            {
                long lagDays = price.DeliveredTick > 0 ? _snapshot.Clock.Tick - price.DeliveredTick : -1;
                string lagText = lagDays >= 0 ? $"滞后 {lagDays} 日" : "无情报";
                DrawString(GetThemeDefaultFont(), pos + new Vector2(-40, 48), lagText, HorizontalAlignment.Center, 40, 11, SilverGrey);
            }
        }
    }

    private void DrawShipToken(Rect2 rect)
    {
        Vector2 pos = _shipVisualPos * rect.Size;

        // Vermilion seal ship token
        DrawCircle(pos, 9f, Vermilion);
        DrawArc(pos, 9f, 0, Mathf.Tau, 24, InkBorder, 2f);

        // Small sail triangle
        Vector2[] sail =
        {
            pos + new Vector2(0, -14),
            pos + new Vector2(-6, -4),
            pos + new Vector2(6, -4),
        };
        DrawColoredPolygon(sail, PaperBg);
        DrawPolyline(new[] { sail[0], sail[1], sail[2], sail[0] }, InkBorder, 1.5f);

        DrawString(GetThemeDefaultFont(), pos + new Vector2(-20, -18), "信牌船", HorizontalAlignment.Center, 40, 11, Vermilion);
    }

    private void DrawPricePanel(Rect2 rect)
    {
        if (_snapshot is null) return;

        float panelW = 230;
        float panelH = 170;
        Vector2 panelPos = new(rect.Size.X - panelW - 10, 10);
        Rect2 panelRect = new(panelPos, new Vector2(panelW, panelH));

        // Parchment card background with ink border
        DrawRect(panelRect, new Color(PaperDark.R, PaperDark.G, PaperDark.B, 0.95f));
        DrawRect(panelRect, InkBorder, false, 2f);

        // Title
        DrawString(GetThemeDefaultFont(), panelPos + new Vector2(10, 22), "铜价情报 (mg/文)", HorizontalAlignment.Left, -1, 15, InkPrimary);

        // Price rows
        float y = 44;
        foreach (var price in _snapshot.Prices)
        {
            string portName = PortNames.TryGetValue(price.PortId, out var pn) ? pn : price.PortId;
            string liveMark = price.IsLive ? "●" : "○";
            string age = price.IsLive
                ? "实时"
                : (price.DeliveredTick > 0 ? $"滞后 {_snapshot.Clock.Tick - price.DeliveredTick} 日" : "无情报");

            string line = $"{liveMark} {portName}: {price.CopperMgPerWen} ({age})";
            Color color = price.IsLive ? CopperGreen : SilverGrey;
            DrawString(GetThemeDefaultFont(), panelPos + new Vector2(10, y), line, HorizontalAlignment.Left, -1, 12, color);
            y += 19;
        }

        // Current global ruler
        var ningboPrice = _snapshot.Prices.FirstOrDefault(p => p.PortId == "ningbo_zhapu");
        if (ningboPrice is not null)
        {
            DrawString(GetThemeDefaultFont(), panelPos + new Vector2(10, y + 6), $"天下铜尺: {ningboPrice.CopperMgPerWen} mg/文", HorizontalAlignment.Left, -1, 13, Vermilion);
        }
    }

    private void DrawCrisisBanners(Rect2 rect)
    {
        if (_snapshot is null || _snapshot.CrisisBanners.Count == 0) return;

        float bannerH = 28;
        float y = rect.Size.Y - _snapshot.CrisisBanners.Count * (bannerH + 4) - 10;

        foreach (var banner in _snapshot.CrisisBanners)
        {
            Rect2 bannerRect = new(new Vector2(10, y), new Vector2(rect.Size.X - 20, bannerH));
            Color fillColor = banner.Severity > 0.7f
                ? new Color(0.976f, 0.925f, 0.918f, 0.95f) // light vermilion paper
                : new Color(0.965f, 0.941f, 0.878f, 0.95f); // warm paper

            DrawRect(bannerRect, fillColor);
            DrawRect(bannerRect, Vermilion, false, 2f);

            // Left vermilion seal bar
            DrawRect(new Rect2(bannerRect.Position, new Vector2(6, bannerH)), Vermilion);

            string text = $"⚠ {banner.Name} ({banner.Year}年{banner.Month}月起 {banner.DurationMonths}月)";
            DrawString(GetThemeDefaultFont(), bannerRect.Position + new Vector2(14, 19), text, HorizontalAlignment.Left, -1, 13, InkPrimary);

            y += bannerH + 4;
        }
    }
}
