using Godot;

namespace SilverCopper.GodotClient.View;

/// <summary>
/// Root scene: assembles the top TimeControlBar and the main panels
/// (MacroFlowMap left, TokanStowage center, PriceChart right, CampaignPanel bottom, EndgameScroll bottom).
/// </summary>
public partial class Main : Control
{
    private Addons.DialogueManager.DialogueView? _dialogueView;
    private TabContainer _bottomTabs = null!;
    private PortTradePanel _tradePanel = null!;
    private bool _hasTriggeredNagasakiDialogue;

    public override void _Ready()
    {
        // Bind the CJK-capable SystemFont theme (Microsoft YaHei + fallbacks) to the root.
        Theme = GD.Load<Theme>("res://Resources/UITheme.tres");

        // Full-rect root.
        SetAnchorsPreset(LayoutPreset.FullRect);

        var root = new VBoxContainer();
        root.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(root);

        // Top control bar.
        var topBar = new TimeControlBar();
        topBar.CustomMinimumSize = new Vector2(0, 44);
        root.AddChild(topBar);

        // Bilateral Policy Mirror Panel
        var policyPanel = new PolicyMirrorPanel();
        policyPanel.CustomMinimumSize = new Vector2(0, 50);
        root.AddChild(policyPanel);

        // Main three-panel body.
        var body = new HBoxContainer();
        body.SizeFlagsVertical = SizeFlags.ExpandFill;
        root.AddChild(body);

        var map = new MacroFlowMap();
        map.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        map.SizeFlagsStretchRatio = 1.2f;
        body.AddChild(map);

        var stowage = new TokanStowage();
        stowage.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        stowage.SizeFlagsStretchRatio = 1.4f;
        body.AddChild(stowage);

        var chart = new PriceChart();
        chart.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        chart.SizeFlagsStretchRatio = 1.0f;
        body.AddChild(chart);

        // Bottom panels: Campaign and Endgame (in a tab container)
        _bottomTabs = new TabContainer();
        _bottomTabs.SizeFlagsVertical = SizeFlags.ShrinkEnd;
        _bottomTabs.CustomMinimumSize = new Vector2(0, 300);
        root.AddChild(_bottomTabs);

        var campaignPanel = new CampaignPanel();
        campaignPanel.Name = "商贾生涯";
        _bottomTabs.AddChild(campaignPanel);

        _tradePanel = new PortTradePanel();
        _tradePanel.Name = "市易交易";
        _bottomTabs.AddChild(_tradePanel);

        var endgameScroll = new EndgameScroll();
        endgameScroll.Name = "终局长卷";
        _bottomTabs.AddChild(endgameScroll);

        // 3D port / Tokan diorama (pure presentation, ARCHITECTURE.md §9).
        var port3D = new Port3DView();
        port3D.Name = "港口 3D 场景";
        port3D.CustomMinimumSize = new Vector2(0, 300);
        port3D.ReturnToSeaChart += OnPortReturnToSeaChart;
        port3D.OpenPanel += OnPortOpenPanel;
        port3D.ToggleExpand += (expanded) =>
        {
            _bottomTabs.CustomMinimumSize = expanded ? new Vector2(0, 600) : new Vector2(0, 300);
        };
        _bottomTabs.AddChild(port3D);

        // Dialogue System overlay
        _dialogueView = new Addons.DialogueManager.DialogueView();
        _dialogueView.Name = "DialogueView";
        AddChild(_dialogueView);
    }

    /// <summary>
    /// Called when the player "sails" from the 3D port world: switch the bottom
    /// tab to the trade panel so the player can engage in trade/sailing.
    /// </summary>
    private void OnPortReturnToSeaChart()
    {
        _bottomTabs.CurrentTab = _bottomTabs.GetTabIdxFromControl(_tradePanel);
    }

    /// <summary>
    /// Called when the player interacts with a 3D object (crate/ship): switch to the 2D trade panel.
    /// </summary>
    private void OnPortOpenPanel(string kind, string targetId)
    {
        if (kind == "Warehouse")
        {
            _bottomTabs.CurrentTab = _bottomTabs.GetTabIdxFromControl(_tradePanel);
        }
        else if (kind == "Ship")
        {
            _bottomTabs.CurrentTab = _bottomTabs.GetTabIdxFromControl(_tradePanel);
        }
        else if (kind == "Trade")
        {
            _bottomTabs.CurrentTab = _bottomTabs.GetTabIdxFromControl(_tradePanel);
        }
        else
        {
            _bottomTabs.CurrentTab = _bottomTabs.GetTabIdxFromControl(_tradePanel);
        }

        if (!_hasTriggeredNagasakiDialogue && targetId.StartsWith("nagasaki", System.StringComparison.OrdinalIgnoreCase))
        {
            _hasTriggeredNagasakiDialogue = true;
            TriggerDialogue("res://addons/godot_dialogue_manager/nagasaki_first_arrival.dialogue");
        }
    }

    /// <summary>
    /// Loads and triggers a dialogue from a Godot resource path (e.g. res://addons/godot_dialogue_manager/shotoku_shinrei_1715.dialogue).
    /// </summary>
    public void TriggerDialogue(string dialogueResPath)
    {
        if (_dialogueView == null) return;

        if (Godot.FileAccess.FileExists(dialogueResPath))
        {
            using var file = Godot.FileAccess.Open(dialogueResPath, Godot.FileAccess.ModeFlags.Read);
            string content = file.GetAsText();
            _dialogueView.StartDialogue(content);
        }
    }
}
