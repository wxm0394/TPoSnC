using Godot;
using System;
using SilverCopper.GodotClient.Bridge;

namespace SilverCopper.GodotClient.Addons.DialogueManager;

public partial class DialogueView : PanelContainer
{
    private Label _speakerLabel = null!;
    private RichTextLabel _bodyLabel = null!;
    private VBoxContainer _optionsBox = null!;
    private DialogueDialogue? _currentDialogue;
    private DialogueNode? _currentNode;
    private SimulationBridge? _bridge;

    public static DialogueView? Instance { get; private set; }

    public override void _Ready()
    {
        Instance = this;
        CustomMinimumSize = new Vector2(650, 260);

        // Xuan paper water-ink styling
        var style = new StyleBoxFlat
        {
            BgColor = Color.FromHtml("#F5F0E6"), // Warm Xuan Paper
            BorderWidthLeft = 3,
            BorderWidthTop = 3,
            BorderWidthRight = 3,
            BorderWidthBottom = 3,
            BorderColor = Color.FromHtml("#3C332B"), // Deep Ink Border
            CornerRadiusTopLeft = 6,
            CornerRadiusTopRight = 6,
            CornerRadiusBottomLeft = 6,
            CornerRadiusBottomRight = 6,
            ContentMarginLeft = 20,
            ContentMarginTop = 16,
            ContentMarginRight = 20,
            ContentMarginBottom = 16
        };
        AddThemeStyleboxOverride("panel", style);

        var vbox = new VBoxContainer();
        vbox.AddThemeConstantOverride("separation", 10);
        AddChild(vbox);

        // Header: Speaker badge
        _speakerLabel = new Label
        {
            Text = "【唐通事】",
            HorizontalAlignment = HorizontalAlignment.Left
        };
        _speakerLabel.AddThemeColorOverride("font_color", Color.FromHtml("#7A1F1D")); // Vermilion seal ink
        _speakerLabel.AddThemeFontSizeOverride("font_size", 18);
        vbox.AddChild(_speakerLabel);

        // Body text
        _bodyLabel = new RichTextLabel
        {
            BbcodeEnabled = true,
            CustomMinimumSize = new Vector2(0, 100),
            FitContent = true
        };
        _bodyLabel.AddThemeColorOverride("default_color", Color.FromHtml("#221E1A")); // Ink black
        _bodyLabel.AddThemeFontSizeOverride("font_size", 15);
        vbox.AddChild(_bodyLabel);

        // Options container
        _optionsBox = new VBoxContainer();
        _optionsBox.AddThemeConstantOverride("separation", 6);
        vbox.AddChild(_optionsBox);

        // Locate SimulationBridge node if available in tree
        _bridge = GetTree().Root.GetNodeOrNull<SimulationBridge>("SimulationBridge");
        
        Visible = false;
    }

    public void StartDialogue(string dialogueText)
    {
        _currentDialogue = DialogueParser.ParseText(dialogueText);
        if (_currentDialogue.Nodes.TryGetValue(_currentDialogue.StartNodeId, out var node))
        {
            DisplayNode(node);
            Visible = true;
        }
    }

    private void DisplayNode(DialogueNode node)
    {
        _currentNode = node;
        _speakerLabel.Text = string.IsNullOrEmpty(node.Speaker) ? "【原典演义】" : $"【{node.Speaker}】";
        _bodyLabel.Text = node.Text;

        foreach (Node child in _optionsBox.GetChildren())
        {
            child.QueueFree();
        }

        if (node.Options.Count > 0)
        {
            foreach (var opt in node.Options)
            {
                var btn = new Button
                {
                    Text = $"◆ {opt.Text}",
                    Alignment = HorizontalAlignment.Left
                };
                
                var btnStyle = new StyleBoxFlat
                {
                    BgColor = Color.FromHtml("#EADFC9"),
                    BorderWidthLeft = 1,
                    BorderWidthTop = 1,
                    BorderWidthRight = 1,
                    BorderWidthBottom = 1,
                    BorderColor = Color.FromHtml("#8C7A6B"),
                    CornerRadiusTopLeft = 4,
                    CornerRadiusTopRight = 4,
                    CornerRadiusBottomLeft = 4,
                    CornerRadiusBottomRight = 4,
                    ContentMarginLeft = 10,
                    ContentMarginTop = 4,
                    ContentMarginRight = 10,
                    ContentMarginBottom = 4
                };
                btn.AddThemeStyleboxOverride("normal", btnStyle);
                btn.AddThemeColorOverride("font_color", Color.FromHtml("#2B2118"));

                var capturedOpt = opt;
                btn.Pressed += () => SelectOption(capturedOpt);
                _optionsBox.AddChild(btn);
            }
        }
        else if (!string.IsNullOrEmpty(node.NextNode) && _currentDialogue != null && _currentDialogue.Nodes.ContainsKey(node.NextNode))
        {
            var btn = new Button
            {
                Text = "▶ 继续",
                Alignment = HorizontalAlignment.Left
            };
            btn.Pressed += () => DisplayNode(_currentDialogue.Nodes[node.NextNode]);
            _optionsBox.AddChild(btn);
        }
        else
        {
            var btn = new Button
            {
                Text = "✖ 离开交涉",
                Alignment = HorizontalAlignment.Left
            };
            btn.Pressed += () => Visible = false;
            _optionsBox.AddChild(btn);
        }
    }

    private void SelectOption(DialogueOption opt)
    {
        // Execute CoreSim command dispatch without holding any local money balance
        if (!string.IsNullOrEmpty(opt.ActionCommand))
        {
            ExecuteCommand(opt.ActionCommand, opt.ActionArg);
        }

        if (!string.IsNullOrEmpty(opt.TargetNode) && _currentDialogue != null && _currentDialogue.Nodes.TryGetValue(opt.TargetNode, out var nextNode))
        {
            DisplayNode(nextNode);
        }
        else
        {
            Visible = false;
        }
    }

    private void ExecuteCommand(string cmd, string arg)
    {
        if (_bridge == null)
        {
            _bridge = GetTree().Root.GetNodeOrNull<SimulationBridge>("SimulationBridge");
        }

        if (_bridge == null) return;

        switch (cmd.ToLowerInvariant())
        {
            case "submit_memorial":
                _bridge.EnqueueSubmitMemorial(arg);
                break;
            case "sail":
                _bridge.EnqueueSail(arg);
                break;
            case "request_shinpai":
                _bridge.EnqueueRequestShinpai();
                break;
        }
    }
}
