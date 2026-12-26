using Godot;
using System.Collections.Generic;
using System.Linq;
using SilverCopper.GodotClient.Bridge;

namespace SilverCopper.GodotClient.View;

/// <summary>
/// Right panel: dual-Y-axis line chart of the copper price ruler (mg/文) and the
/// Nagasaki copper stock, via _Draw, plus a scrolling event log. The chart
/// renderer is behind the IPriceChartRenderer interface so a future tau-plot
/// addon can replace it. Consumes only Bridge DTOs.
/// </summary>
public partial class PriceChart : VBoxContainer
{
    private SimulationBridge _bridge = null!;
    private WorldSnapshotDto? _snapshot;

    private ChartCanvas _chart = null!;
    private RichTextLabel _eventLog = null!;

    public override void _Ready()
    {
        _bridge = GetNode<SimulationBridge>("/root/SimulationBridge");

        // Title row with the CSV export button in the corner.
        var titleRow = new HBoxContainer();
        AddChild(titleRow);

        var title = new Label { Text = "铜价走势 (mg/文) · 长崎铜存" };
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        titleRow.AddChild(title);

        var exportButton = new Button { Text = "导出行情账册 (CSV)" };
        exportButton.Pressed += OnExportCsv;
        titleRow.AddChild(exportButton);

        _chart = new ChartCanvas();
        _chart.CustomMinimumSize = new Vector2(0, 220);
        _chart.SizeFlagsVertical = SizeFlags.ExpandFill;
        AddChild(_chart);

        var logTitle = new Label { Text = "事件日志" };
        AddChild(logTitle);

        _eventLog = new RichTextLabel
        {
            BbcodeEnabled = true,
            ScrollFollowing = true,
            CustomMinimumSize = new Vector2(0, 200),
        };
        _eventLog.SizeFlagsVertical = SizeFlags.ExpandFill;
        AddChild(_eventLog);

        _bridge.SnapshotReady += OnSnapshot;

        // The autoload pushed the opening snapshot before this scene's _Ready.
        if (_bridge.LatestSnapshot is not null)
        {
            OnSnapshot(_bridge.LatestSnapshot);
        }
    }

    private void OnExportCsv()
    {
        string path = _bridge.ExportQuarterlyCsv();
        _eventLog.AppendText($"[行情账册] 已导出至: {path}\n");
    }

    private void OnSnapshot(WorldSnapshotDto snapshot)
    {
        _snapshot = snapshot;
        int year = snapshot.Clock.Year;

        // Feed the chart with the live Ningbo copper ruler.
        var ningboLive = snapshot.Prices.FirstOrDefault(p => p.PortId == "ningbo_zhapu" && p.IsLive);
        if (ningboLive is not null)
        {
            _chart.Push(ningboLive, year);
        }

        // Feed the chart with the Nagasaki copper stock (live when present).
        var nagasakiLive = snapshot.Prices.FirstOrDefault(p => p.PortId == "nagasaki" && p.IsLive);
        if (nagasakiLive is not null)
        {
            _chart.PushStock(nagasakiLive);
        }

        // Append new event log lines.
        foreach (var evt in snapshot.Events)
        {
            _eventLog.AppendText($"[{evt.Tick}] {evt.Text}\n");
        }

        // Cap the log to the last 200 lines.
        var text = _eventLog.Text;
        int newlineCount = text.Count(c => c == '\n');
        if (newlineCount > 200)
        {
            int idx = text.IndexOf('\n');
            for (int i = 0; i < newlineCount - 200 && idx >= 0; i++)
            {
                idx = text.IndexOf('\n', idx + 1);
            }
            if (idx >= 0)
            {
                _eventLog.Text = text[(idx + 1)..];
            }
        }
    }

    /// <summary>
    /// The concrete dual-Y-axis chart. Draws the Ningbo copper price ruler and the
    /// Nagasaki copper stock, a crosshair + tooltip, and vermilion dashed vertical
    /// markers for historical crises (1684, 1695, 1711, 1715, 1740).
    /// </summary>
    private partial class ChartCanvas : Control, IPriceChartRenderer
    {
        private readonly List<PricePointDto> _series = new();     // Ningbo copper price
        private readonly List<PricePointDto> _stockSeries = new(); // Nagasaki copper stock
        private readonly List<int> _years = new();                // parallel to _series

        private Vector2 _hover = new(-1, -1);
        private bool _hoverActive;

        // Historical crisis years and their labels (vertical vermilion markers).
        private static readonly int[] CrisisYears = { 1684, 1695, 1711, 1715, 1740 };
        private static readonly string[] CrisisNames = { "1684 展海减重", "1695 元禄改铸", "1711 四宝银", "1715 正德新例", "1740 乾隆青钱" };

        // Xuan paper / ink-wash palette.
        private static readonly Color PaperBg = new(0.953f, 0.918f, 0.847f);
        private static readonly Color PaperDark = new(0.922f, 0.878f, 0.784f);
        private static readonly Color InkBorder = new(0.227f, 0.196f, 0.173f);
        private static readonly Color InkPrimary = new(0.137f, 0.118f, 0.102f);
        private static readonly Color InkSecondary = new(0.4f, 0.357f, 0.314f);
        private static readonly Color Vermilion = new(0.651f, 0.204f, 0.161f);
        private static readonly Color CopperGreen = new(0.176f, 0.416f, 0.369f);
        private static readonly Color OceanNavy = new(0.149f, 0.263f, 0.369f);
        private static readonly Color SilverGrey = new(0.478f, 0.510f, 0.533f);

        public void Push(PricePointDto point) => Push(point, 0);

        public void Push(PricePointDto point, int year)
        {
            _series.Add(point);
            _years.Add(year);
        }

        public void PushStock(PricePointDto point) => _stockSeries.Add(point);

        public void Reset()
        {
            _series.Clear();
            _stockSeries.Clear();
            _years.Clear();
        }

        public IReadOnlyList<PricePointDto> Series => _series;

        public override void _Ready()
        {
            SetProcess(true);
            MouseFilter = MouseFilterEnum.Stop;
        }

        public override void _Process(double delta)
        {
            var m = GetLocalMousePosition();
            bool inside = GetRect().HasPoint(m);
            if (inside != _hoverActive || (inside && m != _hover))
            {
                _hover = m;
                _hoverActive = inside;
                QueueRedraw();
            }
        }

        public override void _Draw()
        {
            if (_series.Count < 2) return;

            var rect = GetRect();
            float w = rect.Size.X;
            float h = rect.Size.Y;

            // Xuan paper background.
            DrawRect(rect, PaperBg);

            // Compute Y ranges for the two series.
            long min = _series.Min(p => p.CopperMgPerWen);
            long max = _series.Max(p => p.CopperMgPerWen);
            if (max - min < 1) max = min + 1;

            long sMin = _stockSeries.Count > 0 ? _stockSeries.Min(p => p.CopperMgPerWen) : 0;
            long sMax = _stockSeries.Count > 0 ? _stockSeries.Max(p => p.CopperMgPerWen) : 1;
            if (sMax - sMin < 1) sMax = sMin + 1;

            float pad = 8f;
            float plotW = w - 2 * pad;
            float plotH = h - 2 * pad;

            // Grid lines and Y-axis labels (copper price, left axis).
            for (int i = 0; i <= 4; i++)
            {
                float y = pad + plotH * i / 4f;
                DrawLine(new Vector2(pad, y), new Vector2(w - pad, y), new Color(0.55f, 0.5f, 0.42f), 1);
                long val = max - (max - min) * i / 4;
                DrawString(GetThemeDefaultFont(), new Vector2(2, y + 4), val.ToString(), HorizontalAlignment.Left, -1, 10, InkSecondary);
            }

            // Build the Ningbo copper price polyline.
            var points = new List<Vector2>(_series.Count);
            for (int i = 0; i < _series.Count; i++)
            {
                float x = pad + plotW * i / (float)(_series.Count - 1);
                float t = (float)(_series[i].CopperMgPerWen - min) / (max - min);
                float y = pad + plotH * (1f - t);
                points.Add(new Vector2(x, y));
            }

            // Build the Nagasaki copper stock polyline (right axis).
            var stockPoints = new List<Vector2>(_stockSeries.Count);
            for (int i = 0; i < _stockSeries.Count; i++)
            {
                float x = pad + plotW * i / (float)(_series.Count - 1);
                float t = (float)(_stockSeries[i].CopperMgPerWen - sMin) / (sMax - sMin);
                float y = pad + plotH * (1f - t);
                stockPoints.Add(new Vector2(x, y));
            }

            // Draw the Ningbo copper price line (copper green).
            for (int i = 1; i < points.Count; i++)
            {
                DrawLine(points[i - 1], points[i], CopperGreen, 2);
            }

            // Draw the Nagasaki copper stock line (ocean navy, dashed).
            for (int i = 1; i < stockPoints.Count; i++)
            {
                DrawDashedLine(stockPoints[i - 1], stockPoints[i], OceanNavy, 2, 6);
            }

            // Draw the latest point markers.
            if (points.Count > 0)
            {
                DrawCircle(points[^1], 4, CopperGreen);
            }
            if (stockPoints.Count > 0)
            {
                DrawCircle(stockPoints[^1], 4, OceanNavy);
            }

            // Draw historical crisis vertical markers (vermilion dashed).
            foreach (int crisisYear in CrisisYears)
            {
                int idx = FirstIndexAtOrAfterYear(crisisYear);
                if (idx < 0) continue;
                float x = pad + plotW * idx / (float)(_series.Count - 1);
                DrawDashedLine(new Vector2(x, pad), new Vector2(x, pad + plotH), Vermilion, 1, 5);
            }

            // Draw crisis year labels along the bottom.
            for (int c = 0; c < CrisisYears.Length; c++)
            {
                int idx = FirstIndexAtOrAfterYear(CrisisYears[c]);
                if (idx < 0) continue;
                float x = pad + plotW * idx / (float)(_series.Count - 1);
                DrawString(GetThemeDefaultFont(), new Vector2(x - 20, h - 2), CrisisNames[c], HorizontalAlignment.Left, -1, 9, Vermilion);
            }

            // Crosshair + tooltip at the hover position.
            if (_hoverActive)
            {
                DrawCrosshairAndTooltip(pad, plotW, plotH, points, stockPoints);
            }
        }

        private void DrawCrosshairAndTooltip(float pad, float plotW, float plotH, List<Vector2> points, List<Vector2> stockPoints)
        {
            float w = GetRect().Size.X;
            float h = GetRect().Size.Y;

            // Snap the crosshair to the nearest series index.
            int idx = (int)Mathf.Round((_hover.X - pad) / plotW * (_series.Count - 1));
            idx = Mathf.Clamp(idx, 0, _series.Count - 1);

            float x = pad + plotW * idx / (float)(_series.Count - 1);
            float y = points[idx].Y;

            // Crosshair lines.
            DrawLine(new Vector2(x, pad), new Vector2(x, pad + plotH), new Color(0.3f, 0.28f, 0.24f), 1);
            DrawLine(new Vector2(pad, y), new Vector2(pad + plotW, y), new Color(0.3f, 0.28f, 0.24f), 1);

            // Highlight the snapped point.
            DrawCircle(points[idx], 4, Vermilion);

            // Tooltip content.
            int year = idx < _years.Count ? _years[idx] : 0;
            long price = _series[idx].CopperMgPerWen;
            long stock = idx < _stockSeries.Count ? _stockSeries[idx].CopperMgPerWen : 0;
            string era = year >= 1662 ? $"康熙{year - 1661}年" : $"{year}年";
            string[] lines =
            {
                $"岁次 {era}",
                $"宁波铜价 {price} mg/文",
                $"长崎铜存 {stock} mg",
            };

            // Tooltip box.
            float boxW = 150f;
            float boxH = 46f;
            float boxX = x + 10f;
            float boxY = y - boxH - 6f;
            if (boxX + boxW > w) boxX = x - boxW - 10f;
            if (boxY < pad) boxY = y + 8f;

            var boxRect = new Rect2(boxX, boxY, boxW, boxH);
            DrawRect(boxRect, PaperDark);
            DrawRect(boxRect, InkBorder, false, 1f);

            for (int i = 0; i < lines.Length; i++)
            {
                DrawString(GetThemeDefaultFont(), new Vector2(boxX + 6, boxY + 14 + i * 14), lines[i], HorizontalAlignment.Left, -1, 11, InkPrimary);
            }
        }

        private int FirstIndexAtOrAfterYear(int year)
        {
            for (int i = 0; i < _years.Count; i++)
            {
                if (_years[i] >= year) return i;
            }
            return -1;
        }
    }
}
