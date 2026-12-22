using System;
using Godot;
using SilverCopper.GodotClient.Bridge;

namespace SilverCopper.GodotClient.View;

/// <summary>
/// Top control bar: lunar clock, monsoon status, and step controls
/// (pause / +1 day / +1 month / +1 season / save / load).
/// Consumes only Bridge DTOs and dispatches commands through SimulationBridge.
/// </summary>
public partial class TimeControlBar : HBoxContainer
{
    private Label _clockLabel = null!;
    private Label _monsoonLabel = null!;
    private Label _status = null!;
    private Button _pauseButton = null!;
    private Button _dayButton = null!;
    private Button _monthButton = null!;
    private Button _seasonButton = null!;
    private Button _saveButton = null!;
    private Button _loadButton = null!;

    private SimulationBridge _bridge = null!;

    public override void _Ready()
    {
        _bridge = GetNode<SimulationBridge>("/root/SimulationBridge");

        _clockLabel = new Label { CustomMinimumSize = new Vector2(280, 0) };
        _monsoonLabel = new Label { CustomMinimumSize = new Vector2(240, 0) };
        _status = new Label { CustomMinimumSize = new Vector2(320, 0) };

        _pauseButton = MakeButton("暂停", OnPause);
        _dayButton = MakeButton("+1日", OnStepDay);
        _monthButton = MakeButton("+1月", OnStepMonth);
        _seasonButton = MakeButton("+1季", OnStepSeason);
        _saveButton = MakeButton("存档", OnSave);
        _loadButton = MakeButton("读档", OnLoad);

        AddChild(_clockLabel);
        AddChild(_monsoonLabel);
        AddChild(_status);
        AddChild(_pauseButton);
        AddChild(_dayButton);
        AddChild(_monthButton);
        AddChild(_seasonButton);
        AddChild(_saveButton);
        AddChild(_loadButton);

        _bridge.SnapshotReady += OnSnapshot;
        _bridge.CommandRejected += OnCommandRejected;

        // The autoload pushed the opening snapshot before this scene's _Ready,
        // so render it immediately.
        if (_bridge.LatestSnapshot is not null)
        {
            OnSnapshot(_bridge.LatestSnapshot);
        }
    }

    private void OnCommandRejected(string reason)
    {
        _status.Text = $"指令被拒：{reason}";
    }

    private static Button MakeButton(string text, Action onPressed)
    {
        var b = new Button { Text = text };
        b.Pressed += onPressed;
        return b;
    }

    private void OnSnapshot(WorldSnapshotDto snapshot)
    {
        var c = snapshot.Clock;
        string leap = c.IsLeap ? "闰" : "";
        _clockLabel.Text = $"康熙{c.Year}年 {leap}{c.Month}月 {c.Day}日  (tick {c.Tick})";

        // Monsoon status: show whether the Ningbo→Nagasaki route is open this month.
        var route = snapshot.Routes.FirstOrDefault(r => r.From == "ningbo_zhapu" && r.To == "nagasaki");
        _monsoonLabel.Text = route is null
            ? "季风：未知"
            : route.IsOpenThisMonth
                ? $"季风：宁波→长崎 开放 ({c.Month}月)"
                : $"季风：宁波→长崎 闭风 ({c.Month}月)";

        _pauseButton.Text = _bridge.IsRunning ? "暂停" : "运行";
    }

    private void OnPause()
    {
        _bridge.SetRunning(!_bridge.IsRunning);
    }

    private void OnStepDay()
    {
        _bridge.SetRunning(false);
        _bridge.StepOneDay();
    }

    private void OnStepMonth()
    {
        _bridge.SetRunning(false);
        _bridge.StepOneMonth();
    }

    private void OnStepSeason()
    {
        _bridge.SetRunning(false);
        _bridge.StepOneSeason();
    }

    private void OnSave()
    {
        string path = _bridge.SaveWorld("autosave.json");
        GD.Print($"[TimeControlBar] 已存档：{path}");
    }

    private void OnLoad()
    {
        string? err = _bridge.LoadWorld("autosave.json");
        if (err is not null)
        {
            GD.PrintErr($"[TimeControlBar] 读档失败：{err}");
        }
    }
}
