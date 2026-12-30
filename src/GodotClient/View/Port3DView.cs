using Godot;

namespace SilverCopper.GodotClient.View;

/// <summary>
/// 3D diorama of the Nagasaki / Ningbo port and the Tokan (唐馆) warehouse.
/// Hosts a walkable Scene3DManager world (port + harbor areas connected by
/// teleport points) inside a SubViewport embedded in the 2D UI.
/// Pure presentation: it never reads or writes economic data — the authoritative
/// world stays in CoreSim (ARCHITECTURE.md §9).
/// </summary>
public partial class Port3DView : SubViewportContainer
{
    /// <summary>Emitted when the player "sails" from the 3D world back to the 2D sea chart.</summary>
    [Signal] public delegate void ReturnToSeaChartEventHandler();

    /// <summary>Emitted when the player interacts with a 3D object to open a 2D panel.</summary>
    [Signal] public delegate void OpenPanelEventHandler(string kind, string targetId);

    /// <summary>Emitted when the player toggles 3D viewport expansion.</summary>
    [Signal] public delegate void ToggleExpandEventHandler(bool expanded);

    private SubViewport _viewport = null!;
    private Scene3DManager _world = null!;
    private Bridge.SimulationBridge? _bridge;

    private bool _dragging;
    private Vector2 _lastMouse;
    private string _currentPortId = "nagasaki";
    private string? _lastShipPortId;
    private bool _isExpanded;

    private OptionButton _portOption = null!;
    private Button _expandButton = null!;
    private Label _statusLabel = null!;

    private static readonly (string Id, string Name)[] Ports = new[]
    {
        ("nagasaki", "长崎出岛 (Nagasaki)"),
        ("ningbo_zhapu", "宁波乍浦 (Ningbo-Zhapu)"),
        ("manila", "马尼拉 (Manila)"),
        ("canton_macau", "广州澳门 (Canton-Macau)"),
        ("kyakhta", "恰克图 (Kyakhta)"),
        ("ryukyu_annam", "琉球安南 (Ryukyu-Annam)"),
    };

    public override void _Ready()
    {
        // SubViewportContainer renders a SubViewport into the 2D UI.
        Stretch = true;
        StretchShrink = 1;

        _viewport = new SubViewport
        {
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
            OwnWorld3D = true,
            Size = new Vector2I(800, 500),
        };
        AddChild(_viewport);

        _world = new Scene3DManager { Name = "PortWorld" };
        _viewport.AddChild(_world);

        _world.ReturnToSeaChart += () => EmitSignal(SignalName.ReturnToSeaChart);
        _world.Interacted += (kind, targetId) => EmitSignal(SignalName.OpenPanel, kind, targetId);

        // UI Overlay
        var overlay = new Control { Name = "Overlay" };
        overlay.SetAnchorsPreset(LayoutPreset.FullRect);
        overlay.MouseFilter = MouseFilterEnum.Ignore;
        AddChild(overlay);

        // Top bar controls overlay
        var topBar = new HBoxContainer
        {
            Position = new Vector2(10, 10),
            CustomMinimumSize = new Vector2(600, 32),
        };
        topBar.MouseFilter = MouseFilterEnum.Pass;
        overlay.AddChild(topBar);

        _portOption = new OptionButton();
        foreach (var p in Ports)
        {
            _portOption.AddItem(p.Name);
        }
        _portOption.ItemSelected += (index) =>
        {
            if (index >= 0 && index < Ports.Length)
            {
                LoadPort(Ports[index].Id);
            }
        };
        topBar.AddChild(_portOption);

        _expandButton = new Button { Text = "展开 3D / 还原" };
        _expandButton.Pressed += () =>
        {
            _isExpanded = !_isExpanded;
            EmitSignal(SignalName.ToggleExpand, _isExpanded);
        };
        topBar.AddChild(_expandButton);

        // Status badge overlay label (V1.2 Live World)
        _statusLabel = new Label
        {
            Text = "【3D 实时联动】就绪",
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _statusLabel.AddThemeColorOverride("font_color", new Color(0.95f, 0.90f, 0.75f));
        topBar.AddChild(_statusLabel);

        // Connect bridge if present
        var bridge = GetTree()?.Root?.GetNodeOrNull<Bridge.SimulationBridge>("SimulationBridge");
        if (bridge != null)
        {
            BindBridge(bridge);
        }

        // Center crosshair
        var crosshair = new Label
        {
            Text = "+",
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        crosshair.SetAnchorsPreset(LayoutPreset.Center);
        crosshair.AddThemeColorOverride("font_color", new Color(1, 1, 1, 0.85f));
        overlay.AddChild(crosshair);
    }

    public void BindBridge(Bridge.SimulationBridge bridge)
    {
        _bridge = bridge;
        _bridge.SnapshotReady += OnSnapshot;
        if (_bridge.LatestSnapshot is not null)
        {
            OnSnapshot(_bridge.LatestSnapshot);
        }
    }

    private void OnSnapshot(Bridge.WorldSnapshotDto snapshot)
    {
        // Item 6: track _lastShipPortId so player's manual port selection in dropdown
        // is NOT overridden on every daily tick. Only auto-switch when the ship moves to a new port.
        if (snapshot.Ships.Count > 0)
        {
            var ship = snapshot.Ships[0];
            if (!string.IsNullOrEmpty(ship.CurrentPortId) && ship.CurrentPortId != _lastShipPortId)
            {
                _lastShipPortId = ship.CurrentPortId;
                LoadPort(ship.CurrentPortId);
            }
        }

        // Forward snapshot to 3D manager for live-world linkage (Tasks 2-5)
        _world.ApplySnapshot(snapshot);

        // Item 6: Status bar layout: 吃水 XX% | 炉灶: 燃/熄 | 岁限信牌 XX 艘 | 天气 (+ crisis)
        int draftPct = 30;
        if (snapshot.Ships.Count > 0 && snapshot.Ships[0].MaxCargoMassMg > 0)
        {
            draftPct = (int)Mathf.Clamp(
                (float)snapshot.Ships[0].CurrentCargoMassMg * 100f / snapshot.Ships[0].MaxCargoMassMg,
                0f,
                100f
            );
        }

        string furnaceText = _world.IsFurnaceActive ? "炉灶: 燃" : "炉灶: 熄";
        int quota = snapshot.Policy?.AnnualShinpaiQuota ?? 30;

        int month = snapshot.Clock?.Month ?? 1;
        string weatherText;
        if (month >= 4 && month <= 6)
        {
            weatherText = "4-6月西南季风";
        }
        else if (month >= 9 && month <= 11)
        {
            weatherText = "9-11月东北季风";
        }
        else
        {
            weatherText = "封航避风期";
        }

        string crisisText = snapshot.CrisisBanners != null && snapshot.CrisisBanners.Count > 0
            ? $" | ⚠️ {snapshot.CrisisBanners[0].Name}"
            : "";

        _statusLabel.Text = $"吃水 {draftPct}% | {furnaceText} | 岁限信牌 {quota} 艘 | {weatherText}{crisisText}";
    }

    public void LoadPort(string portId)
    {
        _currentPortId = portId;
        _world.LoadPort(portId);

        for (int i = 0; i < Ports.Length; i++)
        {
            if (Ports[i].Id == portId)
            {
                _portOption.Select(i);
                break;
            }
        }

        if (_bridge?.LatestSnapshot != null)
        {
            _world.ApplySnapshot(_bridge.LatestSnapshot);
        }
    }

    public override void _Process(double delta)
    {
        bool visible = IsVisibleInTree();
        _viewport.RenderTargetUpdateMode = visible
            ? SubViewport.UpdateMode.Always
            : SubViewport.UpdateMode.Disabled;

        if (_world?.Player != null)
        {
            _world.Player.SetInputEnabled(visible);
        }
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton mb)
        {
            if (mb.ButtonIndex == MouseButton.Left)
            {
                _dragging = mb.Pressed;
                _lastMouse = mb.Position;
                AcceptEvent();
            }
        }
        else if (@event is InputEventMouseMotion mm && _dragging)
        {
            _world.Player.AddLookDelta(mm.Relative);
            AcceptEvent();
        }
    }
}
