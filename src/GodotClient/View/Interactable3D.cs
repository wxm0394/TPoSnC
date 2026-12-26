using Godot;

namespace SilverCopper.GodotClient.View;

/// <summary>
/// A clickable 3D interaction point attached to a model (crate, chest, ship).
/// When the player's camera ray hits it and the player presses E, it emits
/// Interacted so the view layer can open the matching 2D panel.
/// Pure presentation — it never reads or writes economic state (ARCHITECTURE.md §9).
/// </summary>
public partial class Interactable3D : Area3D
{
    [Signal] public delegate void InteractedEventHandler(string kind, string targetId);

    /// <summary>Interaction category: "Warehouse", "Ship" or "Trade".</summary>
    [Export] public string Kind = "Warehouse";

    /// <summary>Entity id the interaction maps to (e.g. warehouse id, ship id).</summary>
    [Export] public string TargetId = "";

    /// <summary>On-screen label shown when the player looks at it.</summary>
    [Export] public string Label = "交互";

    public override void _Ready()
    {
        var shape = new CollisionShape3D
        {
            Shape = new BoxShape3D { Size = new Vector3(1.6f, 1.6f, 1.6f) },
        };
        AddChild(shape);

        var font = ResourceLoader.Exists("res://Resources/ChineseFont.tres")
            ? GD.Load<Font>("res://Resources/ChineseFont.tres")
            : null;

        var label3D = new Label3D
        {
            Name = "HintLabel",
            Text = $"[E] {Label}",
            Position = new Vector3(0, 1.2f, 0),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 32,
            Modulate = new Color(0.95f, 0.9f, 0.5f),
            OutlineSize = 6,
            OutlineModulate = new Color(0.1f, 0.1f, 0.1f),
            Font = font,
        };
        AddChild(label3D);
    }

    /// <summary>Called by the player controller when the camera ray hits this point.</summary>
    public void Interact()
    {
        EmitSignal(SignalName.Interacted, Kind, TargetId);
    }
}
