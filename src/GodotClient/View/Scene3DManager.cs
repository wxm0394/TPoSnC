using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SilverCopper.GodotClient.View;

/// <summary>
/// Hosts a walkable 3D port scene described by a <see cref="PortSceneDefinition"/>
/// from <see cref="PortSceneRegistry"/>. Pure presentation — it never reads or
/// writes economic state (ARCHITECTURE.md §9). The scene is fully data-driven:
/// palette, spawn, models, teleports and interactables all come from the registry.
///
/// V1.2 "Live World" linkage: <see cref="ApplySnapshot"/> maps the read-only
/// <see cref="Bridge.WorldSnapshotDto"/> onto the 3D scene without rebuilding the
/// scene tree — ship draft/sway, physical cargo stacks, silver purity material,
/// private-melt furnace smoke, the Tojin Yashiki fence, background ship quota,
/// distant-sail intel fog, and the dynamic monsoon/crisis environment all update
/// in place on every daily tick.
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

    // ---- Live-world linkage state (V1.2) ----
    private float _time;
    private float _swayAmplitude = 1.0f;
    private float _targetShipY;
    private float _currentShipY;
    private Vector3 _shipBasePos = new(20, 0, -2.5f);
    private Vector3 _shipBaseRot = new(0, 90, 0);
    private Node3D? _shipModel;
    private Node3D? _cargoContainer;
    private CpuParticles3D? _meltSmoke;
    private OmniLight3D? _meltLight;
    private Node3D? _tojinFence;
    private Label3D? _intelFogLabel;
    private DirectionalLight3D? _sunLight;
    private DirectionalLight3D? _fillLight;
    private WorldEnvironment? _worldEnv;
    private MeshInstance3D? _groundMesh;
    private Node3D? _lanternsContainer;
    private StandardMaterial3D? _groundMaterial;

    // ---- Item 1: silver purity cache + assay table ----
    private int _lastPurityBps = -1;
    private StandardMaterial3D? _silverMaterial;
    private Label3D? _silverPurityLabel;
    private OmniLight3D? _silverCandleLight;

    // ---- Item 2: prebuilt cargo node pools (no per-tick rebuild) ----
    private MeshInstance3D? _copperIngotStack;
    private MeshInstance3D? _silverIngotStack;
    private MeshInstance3D? _coinsStack;
    private readonly List<Node3D> _crateGroup = new();

    // ---- Item 3: melt furnace fire-loss delta trigger ----
    private long _lastTotalAuditLoss = -1;
    private float _furnaceTimer;
    private MeshInstance3D? _furnaceCoal;

    // ---- Item 4: background ships + transient intel toast ----
    private readonly List<Node3D> _bgShips = new();
    private readonly Dictionary<string, long> _lastPortDeliveredTicks = new();
    private float _intelToastTimer;
    private string _intelToastText = "";

    // ---- Item 5: rain particles ----
    private CpuParticles3D? _rainParticles;

    /// <summary>True while the private melt furnace is burning (fire-loss delta active).</summary>
    public bool IsFurnaceActive => _furnaceTimer > 0f;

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
        BuildLiveWorldNodes();
    }

    public override void _Process(double delta)
    {
        _time += (float)delta;

        // ---- Ship draft + wave sway (Task 2) ----
        if (_shipModel != null && _shipModel.Visible)
        {
            _currentShipY = Mathf.Lerp(_currentShipY, _targetShipY, (float)delta * 2.5f);
            float bobbingY = Mathf.Sin(_time * 2.0f) * 0.08f * _swayAmplitude;
            float pitch = Mathf.Sin(_time * 1.5f) * 1.5f * _swayAmplitude;
            float roll = Mathf.Cos(_time * 1.2f) * 2.0f * _swayAmplitude;
            _shipModel.Position = new Vector3(_shipBasePos.X, _currentShipY + bobbingY, _shipBasePos.Z);
            _shipModel.RotationDegrees = _shipBaseRot + new Vector3(pitch, 0, roll);
        }

        // ---- Private melt furnace fire flicker + 6s countdown (Item 3) ----
        if (_furnaceTimer > 0f)
        {
            _furnaceTimer -= (float)delta;
            if (_furnaceTimer < 0f) _furnaceTimer = 0f;
        }
        if (_meltSmoke != null) _meltSmoke.Emitting = _furnaceTimer > 0f;
        if (_meltLight != null) _meltLight.Visible = _furnaceTimer > 0f;
        if (_meltLight != null && _furnaceTimer > 0f)
        {
            _meltLight.LightEnergy = 1.8f + (float)GD.RandRange(-0.4, 0.4);
        }
        if (_furnaceCoal != null && _furnaceCoal.MaterialOverride is StandardMaterial3D coalMat)
        {
            coalMat.EmissionEnergyMultiplier = _furnaceTimer > 0f
                ? 1.5f + (float)GD.RandRange(-0.3, 0.3)
                : 0.0f;
        }

        // ---- Transient distant-sail intel toast (Item 4) ----
        if (_intelToastTimer > 0f)
        {
            _intelToastTimer -= (float)delta;
            if (_intelToastTimer < 0f) _intelToastTimer = 0f;
        }
        if (_intelFogLabel != null)
        {
            _intelFogLabel.Visible = _intelToastTimer > 0f;
            if (_intelToastTimer > 0f) _intelFogLabel.Text = _intelToastText;
        }
    }

    /// <summary>
    /// Maps the read-only world snapshot onto the live 3D scene. Never rebuilds the
    /// scene tree — only mutates existing nodes / materials / particles in place.
    /// </summary>
    public void ApplySnapshot(Bridge.WorldSnapshotDto snapshot)
    {
        if (snapshot is null)
        {
            return;
        }

        ApplyShipDraft(snapshot);
        ApplyCargoStacks(snapshot);
        ApplySilverPurity(snapshot);
        ApplyMeltFurnace(snapshot);
        ApplyTojinFence(snapshot);
        ApplyBackgroundShips(snapshot);
        ApplyIntelFog(snapshot);
        ApplyEnvironment(snapshot);
    }

    // ------------------------------------------------------------------
    // Task 2: Ship draft sinking/swaying + physical cargo stacks
    // ------------------------------------------------------------------

    private void ApplyShipDraft(Bridge.WorldSnapshotDto snapshot)
    {
        if (_shipModel == null)
        {
            return;
        }

        // Item 3: hide the docked ship when it is sailing or berthed at another port.
        Bridge.ShipDto? ship = null;
        foreach (var s in snapshot.Ships)
        {
            if (string.Equals(s.CurrentPortId, PortId, StringComparison.OrdinalIgnoreCase))
            {
                ship = s;
                break;
            }
        }

        if (ship == null || ship.IsSailing)
        {
            _shipModel.Visible = false;
            return;
        }

        _shipModel.Visible = true;
        float fill = 0.3f;
        if (ship.MaxCargoMassMg > 0)
        {
            fill = Mathf.Clamp((float)ship.CurrentCargoMassMg / ship.MaxCargoMassMg, 0f, 1f);
        }
        _targetShipY = _shipBasePos.Y - fill * 0.85f;
    }

    private void ApplyCargoStacks(Bridge.WorldSnapshotDto snapshot)
    {
        if (_cargoContainer == null)
        {
            return;
        }

        // Item 2: only mutate prebuilt node pools — never destroy/rebuild per tick.
        long copperQty = 0;
        long silverWeightMg = 0;
        long coinQty = 0;
        long goodsQty = 0;

        foreach (var stack in snapshot.Stacks)
        {
            if (!BelongsToPort(stack.LocationId))
            {
                continue;
            }
            switch (stack.GoodId)
            {
                case "copper_ingot":
                    copperQty += stack.Quantity;
                    break;
                case "copper_cash":
                case "copper_coins":
                case "cash":
                    coinQty += stack.Quantity;
                    break;
                case "raw_silk":
                case "provisions":
                case "live_pigs":
                    goodsQty += stack.Quantity;
                    break;
            }
        }
        foreach (var lot in snapshot.Lots)
        {
            if (!BelongsToPort(lot.LocationId))
            {
                continue;
            }
            if (lot.SilverPurityBps > 0)
            {
                silverWeightMg += lot.WeightMg;
            }
            else if (lot.CopperPurityBps > 0)
            {
                coinQty += lot.NominalCount;
            }
        }

        // Copper ingot stack: visible when copperQty > 0, height scales with quantity.
        if (_copperIngotStack != null)
        {
            bool has = copperQty > 0;
            _copperIngotStack.Visible = has;
            if (has)
            {
                float h = Mathf.Clamp(0.4f + copperQty / 4000f, 0.4f, 1.6f);
                _copperIngotStack.Scale = new Vector3(1f, h, 1f);
                _copperIngotStack.Position = new Vector3(-3.0f, h * 0.5f, 1.5f);
            }
        }

        // Silver ingot stack: visible when silverWeightMg > 0, height scales with weight.
        if (_silverIngotStack != null)
        {
            bool has = silverWeightMg > 0;
            _silverIngotStack.Visible = has;
            if (has)
            {
                float h = Mathf.Clamp(0.4f + silverWeightMg / 2_000_000f, 0.4f, 1.6f);
                _silverIngotStack.Scale = new Vector3(1f, h, 1f);
                _silverIngotStack.Position = new Vector3(-2.0f, h * 0.5f, 1.5f);
            }
        }

        // Coin stack: visible when coinQty > 0, height scales with quantity.
        if (_coinsStack != null)
        {
            bool has = coinQty > 0;
            _coinsStack.Visible = has;
            if (has)
            {
                float h = Mathf.Clamp(0.4f + coinQty / 500f, 0.4f, 1.6f);
                _coinsStack.Scale = new Vector3(1f, h, 1f);
                _coinsStack.Position = new Vector3(-1.0f, h * 0.5f, 1.5f);
            }
        }

        // Crate group: show 0..5 crates based on goods quantity.
        int crateCount = Mathf.Clamp((int)(goodsQty / 200f), 0, _crateGroup.Count);
        for (int i = 0; i < _crateGroup.Count; i++)
        {
            _crateGroup[i].Visible = i < crateCount;
        }
    }

    private bool BelongsToPort(string locationId)
    {
        if (string.IsNullOrEmpty(locationId))
        {
            return false;
        }
        string loc = locationId.ToLowerInvariant();
        return PortId switch
        {
            "ningbo_zhapu" => loc.Contains("ningbo") || loc.Contains("zhapu"),
            "canton_macau" => loc.Contains("canton") || loc.Contains("macau"),
            "ryukyu_annam" => loc.Contains("ryukyu") || loc.Contains("annam"),
            "nagasaki" => loc.Contains("nagasaki"),
            "manila" => loc.Contains("manila"),
            "kyakhta" => loc.Contains("kyakhta"),
            _ => loc.Contains(PortId.ToLowerInvariant()),
        };
    }

    // ------------------------------------------------------------------
    // Task 3: Silver ingot purity material + private melt furnace smoke
    // ------------------------------------------------------------------

    private void ApplySilverPurity(Bridge.WorldSnapshotDto snapshot)
    {
        var ingot = GetNodeOrNull<Node3D>("silver_ingot");
        if (ingot == null)
        {
            return;
        }

        // Item 1: determine purity — Nagasaki uses policy overrides, other ports use
        // the weighted average of this port's silver lots.
        int purityBps;
        string purityLabel;
        if (PortId == "nagasaki")
        {
            if (snapshot.Policy != null && snapshot.Policy.HoeiSilverPurityBpsOverride >= 0)
            {
                purityBps = snapshot.Policy.HoeiSilverPurityBpsOverride;
                purityLabel = $"宝永四宝银 {purityBps / 100}%";
            }
            else if (snapshot.Policy != null && snapshot.Policy.GenrokuChoginSilverPurityBpsOverride >= 0)
            {
                purityBps = snapshot.Policy.GenrokuChoginSilverPurityBpsOverride;
                purityLabel = $"元禄丁银 {purityBps / 100}%";
            }
            else
            {
                purityBps = 8000;
                purityLabel = "庆长丁银 80%";
            }
        }
        else
        {
            long totalWeight = 0;
            long weightedPurity = 0;
            foreach (var lot in snapshot.Lots)
            {
                if (BelongsToPort(lot.LocationId) && lot.SilverPurityBps > 0)
                {
                    totalWeight += lot.WeightMg;
                    weightedPurity += (long)lot.SilverPurityBps * lot.WeightMg;
                }
            }
            if (totalWeight > 0)
            {
                purityBps = (int)(weightedPurity / totalWeight);
                purityLabel = $"白银成色 {purityBps / 100}%";
            }
            else
            {
                purityBps = 9300;
                purityLabel = "库银成色 93%";
            }
        }

        // Item 1: cache the material — only rebuild when the purity tier changes.
        if (purityBps != _lastPurityBps || _silverMaterial == null)
        {
            Color albedo;
            float metallic;
            float roughness;
            if (purityBps >= 8000)
            {
                albedo = new Color(0.95f, 0.95f, 0.98f);
                metallic = 0.95f;
                roughness = 0.15f;
            }
            else if (purityBps >= 6000)
            {
                albedo = new Color(0.70f, 0.70f, 0.75f);
                metallic = 0.70f;
                roughness = 0.35f;
            }
            else
            {
                albedo = new Color(0.65f, 0.45f, 0.35f);
                metallic = 0.40f;
                roughness = 0.55f;
            }

            _silverMaterial = new StandardMaterial3D
            {
                AlbedoColor = albedo,
                Metallic = metallic,
                Roughness = roughness,
            };
            _lastPurityBps = purityBps;

            // Item 1: recursive traversal — glTF MeshInstance3D nodes are nested.
            SetMaterialOverrideRecursive(ingot, _silverMaterial);
        }

        // Item 1: assay table label + warm candle light beside the ingot.
        if (_silverPurityLabel != null)
        {
            _silverPurityLabel.Text = purityLabel;
        }
        if (_silverCandleLight != null)
        {
            _silverCandleLight.Visible = true;
        }
    }

    private void ApplyMeltFurnace(Bridge.WorldSnapshotDto snapshot)
    {
        // Item 3: fire only when the cumulative audit loss strictly grows.
        long currentLoss = (snapshot.Policy?.CumulativeMeltFireLossMg ?? 0)
            + (snapshot.Policy?.CumulativeMintLossMg ?? 0);
        if (_lastTotalAuditLoss >= 0 && currentLoss > _lastTotalAuditLoss)
        {
            _furnaceTimer = 6.0f;
        }
        _lastTotalAuditLoss = currentLoss;
    }

    // ------------------------------------------------------------------
    // Task 4: Tojin Yashiki fence + background ship quota + intel fog
    // ------------------------------------------------------------------

    private void ApplyTojinFence(Bridge.WorldSnapshotDto snapshot)
    {
        if (_tojinFence == null || PortId != "nagasaki")
        {
            return;
        }

        // Item 4: 1715 正德新例 quota == 30 must also trigger the strict lockdown.
        bool strictLockdown = snapshot.Policy != null && snapshot.Policy.AnnualShinpaiQuota <= 30;
        foreach (var child in _tojinFence.GetChildren())
        {
            if (child is MeshInstance3D mi && mi.MaterialOverride is StandardMaterial3D mat)
            {
                // Strict lockdown: darker, redder wood (closed gate).
                mat.AlbedoColor = strictLockdown
                    ? new Color(0.30f, 0.16f, 0.10f)
                    : new Color(0.42f, 0.30f, 0.18f);
            }
        }
    }

    private void ApplyBackgroundShips(Bridge.WorldSnapshotDto snapshot)
    {
        // Item 4: real background ships — visible count reflects the annual shinpai quota.
        int quota = snapshot.Policy?.AnnualShinpaiQuota ?? 30;
        int visibleCount;
        if (quota >= 100) visibleCount = 4;
        else if (quota >= 70) visibleCount = 3;
        else if (quota > 30) visibleCount = 2;
        else visibleCount = 1; // 1715 正德新例 quota == 30

        for (int i = 0; i < _bgShips.Count; i++)
        {
            _bgShips[i].Visible = i < visibleCount;
        }

        var badge = GetNodeOrNull<Label3D>("QuotaBadge");
        if (badge != null)
        {
            badge.Text = $"信牌配额 {visibleCount}/{quota}";
        }
    }

    private void ApplyIntelFog(Bridge.WorldSnapshotDto snapshot)
    {
        if (_intelFogLabel == null)
        {
            return;
        }

        // Item 4: transient distant-sail arrival toast — only when a remote port's
        // DeliveredTick jumps (new intel arrived), never a persistent fog label.
        foreach (var price in snapshot.Prices)
        {
            if (price.IsLive)
            {
                continue;
            }
            if (_lastPortDeliveredTicks.TryGetValue(price.PortId, out long lastTick))
            {
                if (price.DeliveredTick > lastTick)
                {
                    _intelToastText = $"远帆抵港：{price.PortId}行情情报已更新";
                    _intelToastTimer = 5.0f;
                }
            }
            _lastPortDeliveredTicks[price.PortId] = price.DeliveredTick;
        }
    }

    // ------------------------------------------------------------------
    // Task 5: Dynamic monsoon / crisis environment
    // ------------------------------------------------------------------

    private void ApplyEnvironment(Bridge.WorldSnapshotDto snapshot)
    {
        int month = snapshot.Clock?.Month ?? 1;

        // Item 5: lunar-month weather split.
        //   4-6  : summer SW monsoon (bright, clear, no rain, lanterns off)
        //   9-11 : winter NE monsoon (bluish-grey low light, light fog)
        //   other: closed-wind detention (lead-grey, dense fog, rain, wet ground, red lanterns)
        bool summerMonsoon = month >= 4 && month <= 6;
        bool winterMonsoon = month >= 9 && month <= 11;
        bool detention = !summerMonsoon && !winterMonsoon;

        // Item 5: crisis — highest severity >= 0.6.
        double maxSeverity = 0.0;
        if (snapshot.CrisisBanners != null)
        {
            foreach (var c in snapshot.CrisisBanners)
            {
                if (c.Severity > maxSeverity) maxSeverity = c.Severity;
            }
        }
        bool crisis = maxSeverity >= 0.6;

        // Item 5: crisis amplifies ship sway.
        _swayAmplitude = crisis ? 1.5f : 1.0f;

        // Sun / fill light energy.
        if (_sunLight != null)
        {
            if (crisis)
            {
                _sunLight.LightEnergy = 0.55f;
                _sunLight.LightColor = new Color(0.85f, 0.55f, 0.35f); // vermilion dusk
            }
            else if (summerMonsoon)
            {
                _sunLight.LightEnergy = 1.2f;
                _sunLight.LightColor = new Color(1.0f, 0.95f, 0.85f);
            }
            else if (winterMonsoon)
            {
                _sunLight.LightEnergy = 0.8f;
                _sunLight.LightColor = new Color(0.75f, 0.80f, 0.90f);
            }
            else
            {
                _sunLight.LightEnergy = 0.6f;
                _sunLight.LightColor = new Color(0.60f, 0.62f, 0.66f); // lead-grey overcast
            }
        }
        if (_fillLight != null)
        {
            _fillLight.LightEnergy = summerMonsoon ? 0.4f : (crisis ? 0.2f : 0.25f);
        }

        // Sky colors.
        if (_worldEnv?.Environment?.Sky?.SkyMaterial is ProceduralSkyMaterial sky)
        {
            if (crisis)
            {
                sky.SkyTopColor = new Color(0.30f, 0.22f, 0.20f);
                sky.SkyHorizonColor = new Color(0.55f, 0.40f, 0.30f);
            }
            else if (summerMonsoon)
            {
                sky.SkyTopColor = _def.SkyTop;
                sky.SkyHorizonColor = _def.SkyHorizon;
            }
            else if (winterMonsoon)
            {
                sky.SkyTopColor = new Color(0.35f, 0.40f, 0.45f);
                sky.SkyHorizonColor = new Color(0.60f, 0.65f, 0.68f);
            }
            else
            {
                sky.SkyTopColor = new Color(0.30f, 0.32f, 0.35f); // lead-grey overcast
                sky.SkyHorizonColor = new Color(0.50f, 0.52f, 0.55f);
            }
        }

        // Fog density.
        if (_worldEnv?.Environment != null)
        {
            bool foggy = detention || crisis;
            _worldEnv.Environment.FogEnabled = foggy;
            _worldEnv.Environment.FogDensity = crisis ? 0.02f : (detention ? 0.02f : 0.008f);
        }

        // Wet ground during detention / crisis (lower roughness = reflective).
        if (_groundMaterial != null)
        {
            _groundMaterial.Roughness = (detention || crisis) ? 0.3f : 0.9f;
        }

        // Rain particles during detention / crisis.
        if (_rainParticles != null)
        {
            _rainParticles.Emitting = detention || crisis;
        }

        // Red lanterns on during detention / crisis.
        if (_lanternsContainer != null)
        {
            _lanternsContainer.Visible = detention || crisis;
        }
    }

    // ------------------------------------------------------------------
    // Scene construction
    // ------------------------------------------------------------------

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
        _worldEnv = env;

        var sun = new DirectionalLight3D
        {
            Name = "Sun",
            RotationDegrees = new Vector3(-45, -30, 0),
            LightEnergy = 1.1f,
            ShadowEnabled = true,
        };
        AddChild(sun);
        _sunLight = sun;

        var fill = new DirectionalLight3D
        {
            Name = "Fill",
            RotationDegrees = new Vector3(-20, 120, 0),
            LightEnergy = 0.35f,
            LightColor = new Color(0.7f, 0.8f, 0.9f),
        };
        AddChild(fill);
        _fillLight = fill;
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
        var groundMaterial = new StandardMaterial3D
        {
            AlbedoColor = _def.GroundColor,
            Roughness = 0.9f,
        };
        _groundMaterial = groundMaterial;

        var groundMesh = new MeshInstance3D
        {
            Name = "GroundMesh",
            Mesh = new PlaneMesh { Size = new Vector2(60, 40) },
            Position = new Vector3(10, 0, 0),
        };
        groundMesh.MaterialOverride = groundMaterial;
        AddChild(groundMesh);
        _groundMesh = groundMesh;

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

        // Capture the ship model reference for draft/sway.
        _shipModel = GetNodeOrNull<Node3D>("chinese_junk_ship");
        if (_shipModel != null)
        {
            _shipBasePos = _shipModel.Position;
            _shipBaseRot = _shipModel.RotationDegrees;
            _currentShipY = _shipBasePos.Y;
            _targetShipY = _shipBasePos.Y;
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
        _lastPurityBps = -1;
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
        BuildLiveWorldNodes();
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

    // ------------------------------------------------------------------
    // V1.2 live-world nodes (cargo container, furnace, fence, lanterns,
    // intel fog, quota badge). Built once per port load; mutated in place.
    // ------------------------------------------------------------------

    private void BuildLiveWorldNodes()
    {
        // Cargo stack container (Task 2).
        _cargoContainer = new Node3D { Name = "CargoContainer" };
        AddChild(_cargoContainer);

        // ---- Item 2: prebuilt cargo node pools (no per-tick rebuild) ----
        var copperMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.72f, 0.45f, 0.28f),
            Metallic = 0.6f,
            Roughness = 0.4f,
        };
        var silverMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.9f, 0.9f, 0.95f),
            Metallic = 0.9f,
            Roughness = 0.2f,
        };
        var coinMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.85f, 0.75f, 0.4f),
            Metallic = 0.7f,
            Roughness = 0.35f,
        };
        var crateMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.5f, 0.36f, 0.22f),
            Roughness = 0.85f,
        };

        _copperIngotStack = new MeshInstance3D
        {
            Name = "CopperIngotStack",
            Mesh = new BoxMesh { Size = new Vector3(0.8f, 0.4f, 0.8f) },
            Position = new Vector3(-3.0f, 0.2f, 1.5f),
            Visible = false,
        };
        _copperIngotStack.MaterialOverride = copperMat;
        _cargoContainer.AddChild(_copperIngotStack);

        _silverIngotStack = new MeshInstance3D
        {
            Name = "SilverIngotStack",
            Mesh = new BoxMesh { Size = new Vector3(0.8f, 0.4f, 0.8f) },
            Position = new Vector3(-2.0f, 0.2f, 1.5f),
            Visible = false,
        };
        _silverIngotStack.MaterialOverride = silverMat;
        _cargoContainer.AddChild(_silverIngotStack);

        _coinsStack = new MeshInstance3D
        {
            Name = "CoinsStack",
            Mesh = new BoxMesh { Size = new Vector3(0.8f, 0.4f, 0.8f) },
            Position = new Vector3(-1.0f, 0.2f, 1.5f),
            Visible = false,
        };
        _coinsStack.MaterialOverride = coinMat;
        _cargoContainer.AddChild(_coinsStack);

        _crateGroup.Clear();
        for (int i = 0; i < 5; i++)
        {
            var crate = new MeshInstance3D
            {
                Name = $"Crate_{i}",
                Mesh = new BoxMesh { Size = new Vector3(0.5f, 0.5f, 0.5f) },
                Position = new Vector3(0.5f + i * 0.6f, 0.25f, 1.5f),
                Visible = false,
            };
            crate.MaterialOverride = crateMat;
            _cargoContainer.AddChild(crate);
            _crateGroup.Add(crate);
        }

        // ---- Item 1: assay table + candle + purity label beside the silver ingot ----
        var assayTable = new MeshInstance3D
        {
            Name = "AssayTable",
            Mesh = new BoxMesh { Size = new Vector3(1.2f, 0.8f, 0.7f) },
            Position = new Vector3(-6.5f, 0.4f, 1.5f),
        };
        assayTable.MaterialOverride = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.45f, 0.33f, 0.2f),
            Roughness = 0.8f,
        };
        AddChild(assayTable);

        _silverCandleLight = new OmniLight3D
        {
            Name = "SilverCandle",
            Position = new Vector3(-6.5f, 0.9f, 1.5f),
            LightColor = new Color(1.0f, 0.8f, 0.5f),
            LightEnergy = 0.8f,
            OmniRange = 2.5f,
        };
        AddChild(_silverCandleLight);

        var font = ResourceLoader.Exists("res://Resources/ChineseFont.tres")
            ? GD.Load<Font>("res://Resources/ChineseFont.tres")
            : null;
        _silverPurityLabel = new Label3D
        {
            Name = "SilverPurityLabel",
            Text = "庆长丁银 80%",
            Position = new Vector3(-6.5f, 1.3f, 1.5f),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 36,
            Modulate = new Color(0.95f, 0.92f, 0.85f),
            OutlineSize = 6,
            OutlineModulate = new Color(0.1f, 0.1f, 0.1f),
            Font = font,
        };
        AddChild(_silverPurityLabel);

        // ---- Item 3: stone stove + glowing coal for the private melt furnace ----
        var stove = new MeshInstance3D
        {
            Name = "MeltStove",
            Mesh = new BoxMesh { Size = new Vector3(1.0f, 0.6f, 0.8f) },
            Position = new Vector3(-5.5f, 0.3f, 2.5f),
        };
        stove.MaterialOverride = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.45f, 0.45f, 0.48f),
            Roughness = 0.9f,
        };
        AddChild(stove);

        var coalMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.9f, 0.3f, 0.1f),
            EmissionEnabled = true,
            Emission = new Color(1.0f, 0.4f, 0.1f),
            EmissionEnergyMultiplier = 0.0f,
        };
        _furnaceCoal = new MeshInstance3D
        {
            Name = "MeltCoal",
            Mesh = new SphereMesh { Radius = 0.12f, Height = 0.24f },
            Position = new Vector3(-5.5f, 0.65f, 2.5f),
        };
        _furnaceCoal.MaterialOverride = coalMat;
        AddChild(_furnaceCoal);

        // Private melt furnace smoke + fire light (Task 3).
        var smokeMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.32f, 0.30f, 0.30f, 0.55f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            VertexColorUseAsAlbedo = true,
        };
        _meltSmoke = new CpuParticles3D
        {
            Name = "MeltSmoke",
            Position = new Vector3(-5.5f, 0.7f, 2.5f),
            Mesh = new SphereMesh { Radius = 0.16f, Height = 0.32f, Material = smokeMat },
            Emitting = false,
            Amount = 24,
            Lifetime = 2.5f,
            OneShot = false,
            Explosiveness = 0.0f,
            Direction = new Vector3(0, 1, 0),
            Spread = 30.0f,
            Gravity = new Vector3(0, 0.4f, 0),
            InitialVelocityMin = 0.4f,
            InitialVelocityMax = 0.9f,
            ScaleAmountMin = 0.5f,
            ScaleAmountMax = 1.2f,
            Color = new Color(0.32f, 0.30f, 0.30f, 0.55f),
        };
        AddChild(_meltSmoke);

        _meltLight = new OmniLight3D
        {
            Name = "MeltLight",
            Position = new Vector3(-5.5f, 0.8f, 2.5f),
            LightColor = new Color(1.0f, 0.45f, 0.15f),
            LightEnergy = 0.0f,
            OmniRange = 4.0f,
            Visible = false,
        };
        AddChild(_meltLight);

        // Tojin Yashiki wooden fence (Task 4) — only for Nagasaki.
        _tojinFence = new Node3D { Name = "TojinFence" };
        if (PortId == "nagasaki")
        {
            var woodMat = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.42f, 0.30f, 0.18f),
                Roughness = 0.8f,
            };
            // Fence posts along x=8 separating dock from Tojin Yashiki, with a gate gap at z=2.
            for (int i = 0; i < 11; i++)
            {
                float z = -5.0f + i * 1.0f;
                if (z > 1.2f && z < 2.8f)
                {
                    continue; // gate opening
                }
                var post = new MeshInstance3D
                {
                    Name = $"FencePost_{i}",
                    Mesh = new BoxMesh { Size = new Vector3(0.15f, 1.6f, 0.15f) },
                    Position = new Vector3(8.0f, 0.8f, z),
                };
                post.MaterialOverride = woodMat;
                _tojinFence.AddChild(post);
            }
            // Horizontal rails.
            for (int rail = 0; rail < 2; rail++)
            {
                var railMesh = new MeshInstance3D
                {
                    Name = $"FenceRail_{rail}",
                    Mesh = new BoxMesh { Size = new Vector3(0.1f, 0.1f, 10.0f) },
                    Position = new Vector3(8.0f, 0.5f + rail * 0.6f, 0.0f),
                };
                railMesh.MaterialOverride = woodMat;
                _tojinFence.AddChild(railMesh);
            }
            // Item 4: gate lintel frame + "唐人屋敷" sign above the gate opening.
            var lintel = new MeshInstance3D
            {
                Name = "FenceLintel",
                Mesh = new BoxMesh { Size = new Vector3(0.15f, 0.15f, 1.6f) },
                Position = new Vector3(8.0f, 1.7f, 2.0f),
            };
            lintel.MaterialOverride = woodMat;
            _tojinFence.AddChild(lintel);

            var tojinSign = new Label3D
            {
                Name = "TojinSign",
                Text = "唐人屋敷",
                Position = new Vector3(8.0f, 2.3f, 2.0f),
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                FontSize = 40,
                Modulate = new Color(0.95f, 0.9f, 0.8f),
                OutlineSize = 6,
                OutlineModulate = new Color(0.1f, 0.1f, 0.1f),
                Font = font,
            };
            _tojinFence.AddChild(tojinSign);
        }
        AddChild(_tojinFence);

        // ---- Item 4: real background ships in the harbor water ----
        _bgShips.Clear();
        var bgShipPositions = new[]
        {
            new Vector3(28, 0, -12),
            new Vector3(35, 0, -5),
            new Vector3(24, 0, 10),
            new Vector3(38, 0, 8),
        };
        for (int i = 0; i < bgShipPositions.Length; i++)
        {
            var bgShip = AddModelReturn("chinese_junk_ship", bgShipPositions[i], new Vector3(0, 90, 0), 0.35f);
            if (bgShip != null)
            {
                bgShip.Name = $"BgShip_{i}";
                bgShip.Visible = false;
                _bgShips.Add(bgShip);
            }
        }

        // Distant-sail intel fog label (Task 4).
        _intelFogLabel = new Label3D
        {
            Name = "IntelFog",
            Text = "【远航情报雾】遥远港口无实时盘口",
            Position = new Vector3(32, 4, -10),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 40,
            Modulate = new Color(0.85f, 0.85f, 0.9f, 0.8f),
            OutlineSize = 6,
            OutlineModulate = new Color(0.1f, 0.1f, 0.1f),
            Font = font,
            Visible = false,
        };
        AddChild(_intelFogLabel);

        // Quota badge (Task 4).
        var quotaBadge = new Label3D
        {
            Name = "QuotaBadge",
            Text = "信牌配额 -/-",
            Position = new Vector3(0, 2.6f, 4),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 36,
            Modulate = new Color(0.95f, 0.9f, 0.8f),
            OutlineSize = 6,
            OutlineModulate = new Color(0.1f, 0.1f, 0.1f),
            Font = font,
        };
        AddChild(quotaBadge);

        // ---- Item 5: rain particles ----
        var rainMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.70f, 0.78f, 0.92f, 0.55f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            VertexColorUseAsAlbedo = true,
        };
        _rainParticles = new CpuParticles3D
        {
            Name = "Rain",
            Position = new Vector3(10, 8, 0),
            Mesh = new BoxMesh { Size = new Vector3(0.025f, 0.45f, 0.025f), Material = rainMat },
            EmissionShape = CpuParticles3D.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(18f, 0.5f, 14f),
            Emitting = false,
            Amount = 300,
            Lifetime = 1.2f,
            OneShot = false,
            Explosiveness = 0.0f,
            Direction = new Vector3(0, -1, 0),
            Spread = 5.0f,
            Gravity = new Vector3(0, -9.8f, 0),
            InitialVelocityMin = 6.0f,
            InitialVelocityMax = 8.0f,
            ScaleAmountMin = 0.8f,
            ScaleAmountMax = 1.2f,
            Color = new Color(0.70f, 0.78f, 0.92f, 0.55f),
        };
        AddChild(_rainParticles);

        // Lanterns container (Task 5) — warm crisis lighting + physical red spheres.
        _lanternsContainer = new Node3D { Name = "Lanterns" };
        var lanternPositions = new[]
        {
            new Vector3(-6, 2.2f, 2),
            new Vector3(4, 2.2f, -3),
            new Vector3(0, 2.2f, 4),
            new Vector3(8, 2.2f, 2),
        };
        var lanternMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.8f, 0.1f, 0.1f),
            EmissionEnabled = true,
            Emission = new Color(1.0f, 0.2f, 0.1f),
            EmissionEnergyMultiplier = 1.2f,
        };
        for (int i = 0; i < lanternPositions.Length; i++)
        {
            var lantern = new OmniLight3D
            {
                Name = $"Lantern_{i}",
                Position = lanternPositions[i],
                LightColor = new Color(1.0f, 0.55f, 0.2f),
                LightEnergy = 1.6f,
                OmniRange = 5.0f,
            };
            _lanternsContainer.AddChild(lantern);

            // Physical vermilion lantern sphere.
            var lanternSphere = new MeshInstance3D
            {
                Name = $"LanternSphere_{i}",
                Mesh = new SphereMesh { Radius = 0.18f, Height = 0.36f },
                Position = lanternPositions[i],
            };
            lanternSphere.MaterialOverride = lanternMat;
            _lanternsContainer.AddChild(lanternSphere);
        }
        _lanternsContainer.Visible = false;
        AddChild(_lanternsContainer);
    }

    /// <summary>
    /// Recursively assigns a material override to every <see cref="MeshInstance3D"/>
    /// in a node's subtree. glTF models nest their meshes under a root node, so a
    /// single top-level override is not enough — this walks the whole hierarchy.
    /// </summary>
    private static void SetMaterialOverrideRecursive(Node node, Material material)
    {
        if (node is MeshInstance3D mesh)
        {
            mesh.MaterialOverride = material;
        }
        foreach (var child in node.GetChildren())
        {
            SetMaterialOverrideRecursive(child, material);
        }
    }

    /// <summary>
    /// Loads a glTF model and returns the instance (or null if missing), so callers
    /// can keep a reference for live mutation. See <see cref="AddModel"/>.
    /// </summary>
    private Node3D? AddModelReturn(string folder, Vector3 position, Vector3 rotationDeg, float scale)
    {
        var path = $"res://Assets/3D/{folder}/scene.gltf";
        if (!ResourceLoader.Exists(path))
        {
            GD.PushWarning($"Scene3DManager: model not found at {path}");
            return null;
        }
        var scene = GD.Load<PackedScene>(path);
        if (scene is null)
        {
            GD.PushWarning($"Scene3DManager: failed to load {path}");
            return null;
        }
        var instance = scene.Instantiate<Node3D>();
        instance.Name = folder;
        instance.Position = position;
        instance.RotationDegrees = rotationDeg;
        instance.Scale = Vector3.One * scale;
        AddChild(instance);
        return instance;
    }
}
