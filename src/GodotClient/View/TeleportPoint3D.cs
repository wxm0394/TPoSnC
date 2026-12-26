using Godot;

namespace SilverCopper.GodotClient.View;

/// <summary>
/// A 3D teleport point: when the player body enters this Area3D, the player is
/// moved to TargetPosition and re-oriented to TargetRotationDeg. If EmitOnActivate
/// is set, it emits Activated instead of moving the player (used for "sail" points).
/// Pure presentation — it never reads or writes economic state (ARCHITECTURE.md §9).
/// </summary>
public partial class TeleportPoint3D : Area3D
{
    [Signal] public delegate void ActivatedEventHandler();

    [Export] public Vector3 TargetPosition = Vector3.Zero;
    [Export] public Vector3 TargetRotationDeg = Vector3.Zero;
    [Export] public string Label = "传送";
    [Export] public bool EmitOnActivate = false;

    private PlayerController3D? _player;

    public void Bind(PlayerController3D player) => _player = player;

    public override void _Ready()
    {
        var shape = new CollisionShape3D
        {
            Shape = new BoxShape3D { Size = new Vector3(2.5f, 2.5f, 2.5f) },
        };
        AddChild(shape);

        // Ground indicator ring/cylinder
        var ringMesh = new MeshInstance3D
        {
            Name = "GroundRing",
            Mesh = new CylinderMesh { TopRadius = 1.2f, BottomRadius = 1.2f, Height = 0.05f },
            Position = new Vector3(0, 0.02f, 0),
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = EmitOnActivate ? new Color(0.2f, 0.8f, 1.0f, 0.5f) : new Color(0.3f, 1.0f, 0.5f, 0.5f),
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                EmissionEnabled = true,
                Emission = EmitOnActivate ? new Color(0.1f, 0.5f, 0.8f) : new Color(0.2f, 0.7f, 0.3f),
                EmissionEnergyMultiplier = 1.5f,
            }
        };
        AddChild(ringMesh);

        var font = ResourceLoader.Exists("res://Resources/ChineseFont.tres")
            ? GD.Load<Font>("res://Resources/ChineseFont.tres")
            : null;

        var text = EmitOnActivate ? "出海 / 返航" : $"传送：{Label}";
        var label3D = new Label3D
        {
            Name = "TeleportLabel",
            Text = text,
            Position = new Vector3(0, 1.5f, 0),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 36,
            Modulate = EmitOnActivate ? new Color(0.5f, 0.9f, 1.0f) : new Color(0.6f, 1.0f, 0.6f),
            OutlineSize = 6,
            OutlineModulate = new Color(0.1f, 0.1f, 0.1f),
            Font = font,
        };
        AddChild(label3D);

        BodyEntered += OnBodyEntered;
    }

    private void OnBodyEntered(Node3D body)
    {
        if (_player is null || body != _player) return;

        if (EmitOnActivate)
        {
            EmitSignal(SignalName.Activated);
        }
        else
        {
            _player.GlobalPosition = TargetPosition;
            _player.RotationDegrees = TargetRotationDeg;
        }
    }
}
