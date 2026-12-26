using Godot;
using System;
using System.Collections.Generic;

namespace SilverCopper.GodotClient.View;

/// <summary>
/// Data-driven description of one 3D port scene. Pure presentation data — it
/// never holds economic state (ARCHITECTURE.md §9). A scene is fully described
/// by its palette, player spawn, model placements and teleport points, so new
/// ports can be added without writing new C# scene-building code.
/// </summary>
public sealed class PortSceneDefinition
{
    /// <summary>CoreSim port id (e.g. "nagasaki", "ningbo_zhapu").</summary>
    public string PortId { get; init; } = "";

    /// <summary>Human-readable display name (Chinese).</summary>
    public string DisplayName { get; init; } = "";

    /// <summary>On-screen control hint for this scene.</summary>
    public string HintText { get; init; } = "";

    // Environment palette.
    public Color SkyTop { get; init; } = new(0.55f, 0.68f, 0.75f);
    public Color SkyHorizon { get; init; } = new(0.85f, 0.82f, 0.72f);
    public Color GroundColor { get; init; } = new(0.45f, 0.36f, 0.26f);
    public Color WaterColor { get; init; } = new(0.15f, 0.30f, 0.38f);

    // Player spawn.
    public Vector3 SpawnPosition { get; init; } = new(0, 1.0f, 4.0f);
    public Vector3 SpawnRotationDeg { get; init; } = Vector3.Zero;

    // Models to place.
    public IReadOnlyList<ModelPlacement> Models { get; init; } = Array.Empty<ModelPlacement>();

    // Teleport points.
    public IReadOnlyList<TeleportPlacement> Teleports { get; init; } = Array.Empty<TeleportPlacement>();

    // Interactive points.
    public IReadOnlyList<InteractablePlacement> Interactables { get; init; } = Array.Empty<InteractablePlacement>();
}

/// <summary>A single interaction point placement in a port scene.</summary>
public sealed class InteractablePlacement
{
    public string Kind { get; init; } = "Warehouse";
    public string TargetId { get; init; } = "";
    public string Label { get; init; } = "交互";
    public Vector3 Position { get; init; }
}

/// <summary>A single glTF model placement in a port scene.</summary>
public sealed class ModelPlacement
{
    /// <summary>Asset folder under res://Assets/3D/ (e.g. "japanese_building").</summary>
    public string Folder { get; init; } = "";

    public Vector3 Position { get; init; }
    public Vector3 RotationDeg { get; init; }
    public float Scale { get; init; } = 1.0f;
}

/// <summary>A single teleport point placement in a port scene.</summary>
public sealed class TeleportPlacement
{
    public string Label { get; init; } = "传送";
    public Vector3 Position { get; init; }
    public Vector3 TargetPosition { get; init; }
    public Vector3 TargetRotationDeg { get; init; }

    /// <summary>When true, entering emits Activated instead of moving the player (e.g. "sail").</summary>
    public bool EmitOnActivate { get; init; }
}
