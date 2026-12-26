using Godot;

namespace SilverCopper.GodotClient.View;

/// <summary>
/// Hosts a walkable 3D port scene described by a <see cref="PortSceneDefinition"/>
/// from <see cref="PortSceneRegistry"/>. Pure presentation — it never reads or
/// writes economic state (ARCHITECTURE.md §9). The scene is fully data-driven:
/// palette, spawn, models, teleports and interactables all come from the registry.
/// </summary>
public partial class Scene3DManager : Node3D
{
    /// <summary>Emitted when the player reaches the ship and "sails" back to the 2D sea chart.</summary>
    [Signal] public delegate void ReturnToSeaChartEventHandler();

    /// <summary>Emitted when the player interacts with a 3D object (crate, chest, ship).</summary>
    [Signal] public delegate void InteractedEventHandler(string kind, string targetId);

    /// <summary>CoreSim port id to build (e.g. "nagasaki"). Defaults to "nagasaki".</summary>
    [Export] public string PortId = "nagasaki";

    private PortSceneDefinition _def = null!;
    private PlayerController3D _player = null!;

    public PlayerController3D Player => _player;

    public override void _Ready()
    {
        _def = PortSceneRegistry.Find(PortId) ?? PortSceneRegistry.Find("nagasaki")!;

        BuildEnvironment();
        BuildGround();
        BuildModels();
        BuildPlayer();
        BuildTeleportPoints();
        BuildInteractables();
        BuildHint();
    }

    private void BuildEnvironment()
    {
        var env = new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Sky,
                AmbientLightSource = Godot.Environment.AmbientSource.Sky,
                AmbientLightColor = new Color(0.75f, 0.78f, 0.8f),
                AmbientLightEnergy = 0.6f,
                Sky = new Sky
                {
                    SkyMaterial = new ProceduralSkyMaterial
                    {
                        SkyTopColor = _def.SkyTop,
                        SkyHorizonColor = _def.SkyHorizon,
                        GroundBottomColor = new Color(0.2f, 0.25f, 0.22f),
                        GroundHorizonColor = new Color(0.5f, 0.5f, 0.45f),
                    }
                }
            }
        };
        AddChild(env);

        var sun = new DirectionalLight3D
        {
            Name = "Sun",
            RotationDegrees = new Vector3(-45, -30, 0),
            LightEnergy = 1.1f,
            ShadowEnabled = true,
        };
        AddChild(sun);

        var fill = new DirectionalLight3D
        {
            Name = "Fill",
            RotationDegrees = new Vector3(-20, 120, 0),
            LightEnergy = 0.35f,
            LightColor = new Color(0.7f, 0.8f, 0.9f),
        };
        AddChild(fill);
    }

    private void BuildGround()
    {
        // Collision ground spanning both areas (top at y=0).
        var ground = new StaticBody3D { Name = "Ground" };
        var col = new CollisionShape3D
        {
            Shape = new BoxShape3D { Size = new Vector3(60, 1, 40) },
            Position = new Vector3(10, -0.5f, 0),
        };
        ground.AddChild(col);
        AddChild(ground);

        // Visual ground plane.
        var groundMesh = new MeshInstance3D
        {
            Name = "GroundMesh",
            Mesh = new PlaneMesh { Size = new Vector2(60, 40) },
            Position = new Vector3(10, 0, 0),
        };
        groundMesh.MaterialOverride = new StandardMaterial3D
        {
            AlbedoColor = _def.GroundColor,
            Roughness = 0.9f,
        };
        AddChild(groundMesh);

        // Dock platform visual (flush with ground).
        var dock = new MeshInstance3D
        {
            Name = "Dock",
            Mesh = new PlaneMesh { Size = new Vector2(16, 8) },
            Position = new Vector3(0, 0.01f, 2),
        };
        dock.MaterialOverride = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.55f, 0.45f, 0.32f),
            Roughness = 0.8f,
        };
        AddChild(dock);

        // Ocean water plane in the harbor area.
        var water = new MeshInstance3D
        {
            Name = "Ocean",
            Mesh = new PlaneMesh { Size = new Vector2(30, 30) },
            Position = new Vector3(20, 0.01f, 0),
        };
        water.MaterialOverride = new StandardMaterial3D
        {
            AlbedoColor = _def.WaterColor,
            Metallic = 0.1f,
            Roughness = 0.2f,
        };
        AddChild(water);
    }

    private void BuildModels()
    {
        foreach (var m in _def.Models)
        {
            AddModel(m.Folder, m.Position, m.RotationDeg, m.Scale);
        }
    }

    private void BuildPlayer()
    {
        _player = new PlayerController3D
        {
            Name = "Player",
            Position = _def.SpawnPosition,
            RotationDegrees = _def.SpawnRotationDeg,
        };
        AddChild(_player);
    }

    private void BuildTeleportPoints()
    {
        foreach (var t in _def.Teleports)
        {
            var tp = new TeleportPoint3D
            {
                Name = $"Teleport_{t.Label}",
                Label = t.Label,
                TargetPosition = t.TargetPosition,
                TargetRotationDeg = t.TargetRotationDeg,
                EmitOnActivate = t.EmitOnActivate,
                Position = t.Position,
            };
            tp.Bind(_player);
            if (t.EmitOnActivate)
            {
                tp.Activated += () => EmitSignal(SignalName.ReturnToSeaChart);
            }
            AddChild(tp);
        }
    }

    private void BuildInteractables()
    {
        foreach (var i in _def.Interactables)
        {
            AddInteractable(i.Kind, i.TargetId, i.Label, i.Position);
        }
    }

    public void LoadPort(string portId)
    {
        PortId = portId;
        // Detach old children immediately so new nodes/Camera3D do not collide on the same frame
        foreach (var child in GetChildren())
        {
            RemoveChild(child);
            child.QueueFree();
        }

        _def = PortSceneRegistry.Find(PortId) ?? PortSceneRegistry.Find("nagasaki")!;
        BuildEnvironment();
        BuildGround();
        BuildModels();
        BuildPlayer();
        BuildTeleportPoints();
        BuildInteractables();
        BuildHint();
    }

    private void BuildHint()
    {
        var font = ResourceLoader.Exists("res://Resources/ChineseFont.tres")
            ? GD.Load<Font>("res://Resources/ChineseFont.tres")
            : null;

        var hint = new Label3D
        {
            Text = _def.HintText,
            Position = new Vector3(0, 3.2f, 4),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 48,
            Modulate = new Color(0.95f, 0.92f, 0.85f),
            OutlineSize = 8,
            OutlineModulate = new Color(0.1f, 0.1f, 0.1f),
            Font = font,
        };
        AddChild(hint);
    }

    private void AddInteractable(string kind, string targetId, string label, Vector3 position)
    {
        var interactable = new Interactable3D
        {
            Name = $"Interact_{label}",
            Kind = kind,
            TargetId = targetId,
            Label = label,
            Position = position,
        };
        interactable.Interacted += (k, t) => EmitSignal(SignalName.Interacted, k, t);
        AddChild(interactable);
    }

    private void AddModel(string folder, Vector3 position, Vector3 rotationDeg, float scale)
    {
        var path = $"res://Assets/3D/{folder}/scene.gltf";
        if (!ResourceLoader.Exists(path))
        {
            GD.PushWarning($"Scene3DManager: model not found at {path}");
            return;
        }

        var scene = GD.Load<PackedScene>(path);
        if (scene is null)
        {
            GD.PushWarning($"Scene3DManager: failed to load {path}");
            return;
        }

        var instance = scene.Instantiate<Node3D>();
        instance.Name = folder;
        instance.Position = position;
        instance.RotationDegrees = rotationDeg;
        instance.Scale = Vector3.One * scale;
        AddChild(instance);
    }
}
