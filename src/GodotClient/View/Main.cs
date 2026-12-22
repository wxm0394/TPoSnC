using Godot;

namespace SilverCopper.GodotClient.View;

/// <summary>
/// Root scene: assembles the top TimeControlBar and the main panels
/// (MacroFlowMap left, TokanStowage center, PriceChart right, CampaignPanel bottom, EndgameScroll bottom).
/// </summary>
public partial class Main : Control
{
    private Addons.DialogueManager.DialogueView? _dialogueView;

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
        var bottomTabs = new TabContainer();
        bottomTabs.SizeFlagsVertical = SizeFlags.ShrinkEnd;
        bottomTabs.CustomMinimumSize = new Vector2(0, 300);
        root.AddChild(bottomTabs);

        var campaignPanel = new CampaignPanel();
        campaignPanel.Name = "商贾生涯";
        bottomTabs.AddChild(campaignPanel);

        var tradePanel = new PortTradePanel();
        tradePanel.Name = "市易交易";
        bottomTabs.AddChild(tradePanel);

        var endgameScroll = new EndgameScroll();
        endgameScroll.Name = "终局长卷";
        bottomTabs.AddChild(endgameScroll);

        // Dialogue System overlay
        _dialogueView = new Addons.DialogueManager.DialogueView();
        _dialogueView.Name = "DialogueView";
        AddChild(_dialogueView);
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
