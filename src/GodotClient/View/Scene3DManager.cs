using Godot;
using System;
using System.Collections.Generic;

namespace SilverCopper.GodotClient.View;

/// <summary>
/// Hosts a walkable 3D port scene described by a <see cref="PortSceneDefinition"/>
/// from <see cref="PortSceneRegistry"/>. Pure presentation — it never reads or
/// writes economic state (ARCHITECTURE.md §9). All historical/economic thresholds
/// come precomputed via <see cref="Bridge.WorldPresentationDto"/>.
/// </summary>
public partial class Scene3DManager : Node3D
{
    private const string DefaultPortId = "nagasaki";
    private const string ModelChineseJunkShip = "chinese_junk_ship";
    private const string ModelSilverIngot = "silver_ingot";
    private const string ChineseFontPath = "res://Resources/ChineseFont.tres";

    private const float ShipDraftMaxSink = 0.85f;
    private const float ShipDraftLerpRate = 2.5f;
    private const float FurnaceDurationSeconds = 6.0f;
    private const float IntelToastDurationSeconds = 5.0f;

    private static readonly Vector3 DefaultShipBasePos = new(20f, 0f, -2.5f);
    private static readonly Vector3 DefaultShipBaseRot = new(0f, 90f, 0f);

    private static readonly Dictionary<string, HashSet<string>> PortLocationIds = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ningbo_zhapu"] = new(StringComparer.OrdinalIgnoreCase) { "ningbo_zhapu", "wh_ningbo", "wh_ningbo_zhapu", "customs_ningbo", "ningbo_warehouse" },
        ["nagasaki"] = new(StringComparer.OrdinalIgnoreCase) { "nagasaki", "wh_nagasaki", "nagasaki_warehouse" },
        ["manila"] = new(StringComparer.OrdinalIgnoreCase) { "manila", "wh_manila", "manila_warehouse" },
        ["canton_macau"] = new(StringComparer.OrdinalIgnoreCase) { "canton_macau", "wh_canton", "wh_canton_macau", "wh_macau", "canton_warehouse" },
        ["kyakhta"] = new(StringComparer.OrdinalIgnoreCase) { "kyakhta", "wh_kyakhta", "kyakhta_warehouse" },
        ["ryukyu_annam"] = new(StringComparer.OrdinalIgnoreCase) { "ryukyu_annam", "wh_ryukyu", "wh_ryukyu_annam", "wh_annam", "ryukyu_warehouse" },
    };

    /// <summary>Emitted when the player reaches the ship and "sails" back to the 2D sea chart.</summary>
    [Signal] public delegate void ReturnToSeaChartEventHandler();

    /// <summary>Emitted when the player interacts with a 3D object (crate, chest, ship).</summary>
    [Signal] public delegate void InteractedEventHandler(string kind, string targetId);

    /// <summary>CoreSim port id to build (e.g. "nagasaki"). Defaults to "nagasaki".</summary>
    [Export] public string PortId = DefaultPortId;

    private PortSceneDefinition _def = null!;
    private PlayerController3D _player = null!;

    // ---- Resource caches (reused across port switches, never re-loaded per loop) ----
    private Font? _cachedFont;
    private bool _fontChecked;
    private readonly Dictionary<string, PackedScene?> _sceneCache = new(StringComparer.OrdinalIgnoreCase);
    private StandardMaterial3D? _silverMatBright;
    private StandardMaterial3D? _silverMatDim;
    private StandardMaterial3D? _silverMatDebased;

    // ---- Live-world linkage state (reset cleanly on every LoadPort) ----
    private float _time;
    private float _swayAmplitude = 1.0f;
    private float _targetShipY;
    private float _currentShipY;
    private Vector3 _shipBasePos = DefaultShipBasePos;
    private Vector3 _shipBaseRot = DefaultShipBaseRot;

    private Node3D? _shipModel;
    private Node3D? _silverIngotModel;
    private Node3D? _cargoContainer;
    private MeshInstance3D? _copperIngotStack;
    private MeshInstance3D? _silverIngotStack;
    private MeshInstance3D? _coinsStack;
    private readonly List<Node3D> _crateGroup = new();

    private int _lastPurityTier = -1;
    private string _lastPurityLabel = "";
    private Label3D? _silverPurityLabel;
    private OmniLight3D? _silverCandleLight;

    private long _lastTotalAuditLoss = -1;
    private float _furnaceTimer;
    private bool _hasLocalCopperMetal;
    private CpuParticles3D? _meltSmoke;
    private OmniLight3D? _meltLight;
    private MeshInstance3D? _furnaceCoal;

    private Node3D? _tojinFence;
    private readonly List<Node3D> _bgShips = new();
    private Label3D? _quotaBadge;

    private readonly Dictionary<string, long> _lastPortDeliveredTicks = new(StringComparer.OrdinalIgnoreCase);
    private readonly Queue<string> _intelToastQueue = new();
    private float _intelToastTimer;
    private Label3D? _intelFogLabel;

    private DirectionalLight3D? _sunLight;
    private DirectionalLight3D? _fillLight;
    private WorldEnvironment? _worldEnv;
    private StandardMaterial3D? _groundMaterial;
    private StandardMaterial3D? _dockMaterial;
    private Node3D? _lanternsContainer;
    private CpuParticles3D? _rainParticles;

    /// <summary>True while the private melt furnace is burning (fire-loss delta active).</summary>
    public bool IsFurnaceActive => _furnaceTimer > 0f;

    public PlayerController3D Player => _player;

    public override void _Ready()
    {
        PortId = NormalizePortId(PortId);
        EnsureSharedSilverMaterials();
        BuildPortScene();
    }

    public void LoadPort(string portId)
    {
        PortId = NormalizePortId(portId);
        ResetLiveWorldState();

        // Detach old children immediately so new nodes/Camera3D do not collide on the same frame.
        foreach (var child in GetChildren())
        {
            RemoveChild(child);
            child.QueueFree();
        }

        BuildPortScene();
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _time += dt;

        // ---- Ship draft + wave sway (frame-rate-independent exponential smoothing) ----
        if (_shipModel != null && GodotObject.IsInstanceValid(_shipModel) && _shipModel.Visible)
        {
            float alpha = 1f - Mathf.Exp(-ShipDraftLerpRate * dt);
            _currentShipY = Mathf.Lerp(_currentShipY, _targetShipY, alpha);
            float bobbingY = Mathf.Sin(_time * 2.0f) * 0.08f * _swayAmplitude;
            float pitch = Mathf.Sin(_time * 1.5f) * 1.5f * _swayAmplitude;
            float roll = Mathf.Cos(_time * 1.2f) * 2.0f * _swayAmplitude;
            _shipModel.Position = new Vector3(_shipBasePos.X, _currentShipY + bobbingY, _shipBasePos.Z);
            _shipModel.RotationDegrees = _shipBaseRot + new Vector3(pitch, 0, roll);
        }

        // ---- Private melt furnace fire flicker + countdown ----
        if (_furnaceTimer > 0f)
        {
            _furnaceTimer = MathF.Max(0f, _furnaceTimer - dt);
            SyncFurnaceVisuals(flicker: true);
        }

        // ---- Transient distant-sail intel toast queue (only updates Label3D.Text on change) ----
        if (_intelToastTimer > 0f)
        {
            _intelToastTimer = MathF.Max(0f, _intelToastTimer - dt);
            if (_intelToastTimer <= 0f)
            {
                AdvanceIntelToastQueue();
            }
        }
    }

    /// <summary>
    /// Maps the read-only world snapshot onto the live 3D scene. Never rebuilds the
    /// scene tree — only mutates existing nodes / materials / particles in place.
    /// </summary>
    public void ApplySnapshot(Bridge.WorldSnapshotDto? snapshot)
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
    // State reset & scene bootstrap
    // ------------------------------------------------------------------

    private void ResetLiveWorldState()
    {
        _time = 0f;
        _swayAmplitude = 1.0f;
        _targetShipY = 0f;
        _currentShipY = 0f;
        _shipBasePos = DefaultShipBasePos;
        _shipBaseRot = DefaultShipBaseRot;

        _shipModel = null;
        _silverIngotModel = null;
        _cargoContainer = null;
        _copperIngotStack = null;
        _silverIngotStack = null;
        _coinsStack = null;
        _crateGroup.Clear();

        _lastPurityTier = -1;
        _lastPurityLabel = "";
        _silverPurityLabel = null;
        _silverCandleLight = null;

        _lastTotalAuditLoss = -1;
        _furnaceTimer = 0f;
        _hasLocalCopperMetal = false;
        _meltSmoke = null;
        _meltLight = null;
        _furnaceCoal = null;

        _tojinFence = null;
        _bgShips.Clear();
        _quotaBadge = null;

        _lastPortDeliveredTicks.Clear();
        _intelToastQueue.Clear();
        _intelToastTimer = 0f;
        _intelFogLabel = null;

        _sunLight = null;
        _fillLight = null;
        _worldEnv = null;
        _groundMaterial = null;
        _dockMaterial = null;
        _lanternsContainer = null;
        _rainParticles = null;
    }

    private void BuildPortScene()
    {
        _def = PortSceneRegistry.Find(PortId)
            ?? PortSceneRegistry.Find(DefaultPortId)
            ?? new PortSceneDefinition { PortId = DefaultPortId, DisplayName = "长崎" };

        BuildEnvironment();
        BuildGround();
        BuildModels();
        BuildPlayer();
        BuildTeleportPoints();
        BuildInteractables();
        BuildHint();
        BuildLiveWorldNodes();
    }

    private bool IsNagasakiPort() => string.Equals(PortId, DefaultPortId, StringComparison.OrdinalIgnoreCase);

    private static string NormalizePortId(string? portId)
        => string.IsNullOrWhiteSpace(portId) ? DefaultPortId : portId.Trim().ToLowerInvariant();

    // ------------------------------------------------------------------
    // Live-world update passes (all in-place, zero tree rebuilds)
    // ------------------------------------------------------------------

    private void ApplyShipDraft(Bridge.WorldSnapshotDto snapshot)
    {
        if (_shipModel == null || !GodotObject.IsInstanceValid(_shipModel))
        {
            return;
        }

        Bridge.ShipDto? ship = null;
        if (snapshot.Ships != null)
        {
            foreach (var s in snapshot.Ships)
            {
                if (s != null && string.Equals(s.CurrentPortId, PortId, StringComparison.OrdinalIgnoreCase))
                {
                    ship = s;
                    break;
                }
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
        _targetShipY = _shipBasePos.Y - fill * ShipDraftMaxSink;
    }

    private void ApplyCargoStacks(Bridge.WorldSnapshotDto snapshot)
    {
        if (_cargoContainer == null || !GodotObject.IsInstanceValid(_cargoContainer))
        {
            return;
        }

        long copperQty = 0;
        long silverWeightMg = 0;
        long coinQty = 0;
        long goodsQty = 0;

        if (snapshot.Stacks != null)
        {
            foreach (var stack in snapshot.Stacks)
            {
                if (stack == null || !BelongsToPort(stack.LocationId))
                {
                    continue;
                }
                switch (stack.GoodId)
                {
                    case "copper_ingot":
                        copperQty += stack.Quantity;
                        break;
                    case "raw_silk":
                    case "provisions":
                    case "live_pigs":
                        goodsQty += stack.Quantity;
                        break;
                }
            }
        }

        if (snapshot.Lots != null)
        {
            foreach (var lot in snapshot.Lots)
            {
                if (lot == null || !BelongsToPort(lot.LocationId))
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
        }

        _hasLocalCopperMetal = copperQty > 0 || coinQty > 0;

        // Base BoxMesh height is 1.0m so Scale.Y = h sits flush on y = 0 at Position.Y = h * 0.5f.
        UpdateCargoColumn(_copperIngotStack, copperQty > 0, Mathf.Clamp(0.35f + copperQty / 4000f, 0.35f, 1.6f), -3.0f, 1.5f);
        UpdateCargoColumn(_silverIngotStack, silverWeightMg > 0, Mathf.Clamp(0.35f + silverWeightMg / 2_000_000f, 0.35f, 1.6f), -2.0f, 1.5f);
        UpdateCargoColumn(_coinsStack, coinQty > 0, Mathf.Clamp(0.35f + coinQty / 500f, 0.35f, 1.6f), -1.0f, 1.5f);

        int crateCount = Mathf.Clamp((int)(goodsQty / 200f), 0, _crateGroup.Count);
        for (int i = 0; i < _crateGroup.Count; i++)
        {
            if (GodotObject.IsInstanceValid(_crateGroup[i]))
            {
                _crateGroup[i].Visible = i < crateCount;
            }
        }
    }

    private static void UpdateCargoColumn(MeshInstance3D? node, bool visible, float worldHeight, float x, float z)
    {
        if (node == null || !GodotObject.IsInstanceValid(node))
        {
            return;
        }
        node.Visible = visible;
        if (visible)
        {
            node.Scale = new Vector3(1f, worldHeight, 1f);
            node.Position = new Vector3(x, worldHeight * 0.5f, z);
        }
    }

    private bool BelongsToPort(string? locationId)
    {
        if (string.IsNullOrEmpty(locationId))
        {
            return false;
        }
        if (PortLocationIds.TryGetValue(PortId, out var allowed))
        {
            return allowed.Contains(locationId);
        }
        return string.Equals(locationId, PortId, StringComparison.OrdinalIgnoreCase);
    }

    private void ApplySilverPurity(Bridge.WorldSnapshotDto snapshot)
    {
        int purityBps = 9350;
        string purityLabel = "库平纹银 93.5%";
        if (snapshot.Presentation?.Ports != null
            && snapshot.Presentation.Ports.TryGetValue(PortId, out var portView))
        {
            purityBps = portView.DisplaySilverPurityBps;
            purityLabel = portView.DisplaySilverLabel;
        }

        // Always update the assay table label even in ports without a silver_ingot glTF model.
        if (_silverPurityLabel != null && GodotObject.IsInstanceValid(_silverPurityLabel) && _lastPurityLabel != purityLabel)
        {
            _lastPurityLabel = purityLabel;
            _silverPurityLabel.Text = purityLabel;
        }
        if (_silverCandleLight != null && GodotObject.IsInstanceValid(_silverCandleLight))
        {
            _silverCandleLight.Visible = true;
        }

        if (_silverIngotModel == null || !GodotObject.IsInstanceValid(_silverIngotModel))
        {
            return;
        }

        // Map to 3 cached material tiers (0: bright >=8000, 1: dim 6000..7999, 2: debased <6000).
        int tier = purityBps >= 8000 ? 0 : (purityBps >= 6000 ? 1 : 2);
        if (tier != _lastPurityTier)
        {
            _lastPurityTier = tier;
            EnsureSharedSilverMaterials();
            var mat = tier switch
            {
                0 => _silverMatBright!,
                1 => _silverMatDim!,
                _ => _silverMatDebased!,
            };
            SetMaterialOverrideRecursive(_silverIngotModel, mat);
        }
    }

    private void ApplyMeltFurnace(Bridge.WorldSnapshotDto snapshot)
    {
        long currentLoss = (snapshot.Policy?.CumulativeMeltFireLossMg ?? 0)
            + (snapshot.Policy?.CumulativeMintLossMg ?? 0);
        if (_lastTotalAuditLoss >= 0 && currentLoss > _lastTotalAuditLoss && _hasLocalCopperMetal)
        {
            _furnaceTimer = FurnaceDurationSeconds;
            SyncFurnaceVisuals(flicker: false);
        }
        _lastTotalAuditLoss = currentLoss;
    }

    private void SyncFurnaceVisuals(bool flicker)
    {
        bool active = _furnaceTimer > 0f;
        if (_meltSmoke != null && GodotObject.IsInstanceValid(_meltSmoke))
        {
            _meltSmoke.Emitting = active;
        }
        if (_meltLight != null && GodotObject.IsInstanceValid(_meltLight))
        {
            _meltLight.Visible = active;
            if (active)
            {
                _meltLight.LightEnergy = flicker ? 1.8f + (float)GD.RandRange(-0.4, 0.4) : 1.8f;
            }
        }
        if (_furnaceCoal != null && GodotObject.IsInstanceValid(_furnaceCoal)
            && _furnaceCoal.MaterialOverride is StandardMaterial3D coalMat)
        {
            coalMat.EmissionEnergyMultiplier = active
                ? (flicker ? 1.5f + (float)GD.RandRange(-0.3, 0.3) : 1.5f)
                : 0.0f;
        }
    }

    private void ApplyTojinFence(Bridge.WorldSnapshotDto snapshot)
    {
        if (_tojinFence == null || !GodotObject.IsInstanceValid(_tojinFence) || !IsNagasakiPort())
        {
            return;
        }

        bool strictLockdown = snapshot.Presentation?.Ports != null
            && snapshot.Presentation.Ports.TryGetValue(PortId, out var portView)
            && portView.IsNagasakiLockdown;

        Color fenceColor = strictLockdown
            ? new Color(0.30f, 0.16f, 0.10f)
            : new Color(0.42f, 0.30f, 0.18f);

        foreach (var child in _tojinFence.GetChildren())
        {
            if (child is MeshInstance3D mi && mi.MaterialOverride is StandardMaterial3D mat)
            {
                mat.AlbedoColor = fenceColor;
            }
        }
    }

    private void ApplyBackgroundShips(Bridge.WorldSnapshotDto snapshot)
    {
        int visibleCount = 1;
        bool showShinpaiQuota = IsNagasakiPort();
        if (snapshot.Presentation?.Ports != null
            && snapshot.Presentation.Ports.TryGetValue(PortId, out var portView))
        {
            visibleCount = portView.ExpectedHarborShipCount;
            showShinpaiQuota = portView.ShowShinpaiQuota;
        }

        for (int i = 0; i < _bgShips.Count; i++)
        {
            if (GodotObject.IsInstanceValid(_bgShips[i]))
            {
                _bgShips[i].Visible = i < visibleCount;
            }
        }

        if (_quotaBadge != null && GodotObject.IsInstanceValid(_quotaBadge))
        {
            _quotaBadge.Visible = showShinpaiQuota;
            if (showShinpaiQuota)
            {
                int quota = snapshot.Policy?.AnnualShinpaiQuota ?? 30;
                string text = $"信牌配额 {visibleCount}/{quota}";
                if (_quotaBadge.Text != text)
                {
                    _quotaBadge.Text = text;
                }
            }
        }
    }

    private void ApplyIntelFog(Bridge.WorldSnapshotDto snapshot)
    {
        if (_intelFogLabel == null || !GodotObject.IsInstanceValid(_intelFogLabel) || snapshot.Prices == null)
        {
            return;
        }

        List<string>? newlyArrivedNames = null;
        foreach (var price in snapshot.Prices)
        {
            if (price == null || price.IsLive || string.IsNullOrEmpty(price.PortId))
            {
                continue;
            }
            if (_lastPortDeliveredTicks.TryGetValue(price.PortId, out long lastTick) && price.DeliveredTick > lastTick)
            {
                newlyArrivedNames ??= new List<string>();
                string displayName = snapshot.Presentation?.Ports != null
                    && snapshot.Presentation.Ports.TryGetValue(price.PortId, out var pv)
                    ? pv.DisplayName
                    : (PortSceneRegistry.Find(price.PortId)?.DisplayName ?? price.PortId);
                if (!newlyArrivedNames.Contains(displayName))
                {
                    newlyArrivedNames.Add(displayName);
                }
            }
            _lastPortDeliveredTicks[price.PortId] = price.DeliveredTick;
        }

        if (newlyArrivedNames != null && newlyArrivedNames.Count > 0)
        {
            string message = $"远帆抵港：{string.Join("、", newlyArrivedNames)}行情情报已更新";
            _intelToastQueue.Enqueue(message);
            if (_intelToastTimer <= 0f)
            {
                AdvanceIntelToastQueue();
            }
        }
    }

    private void AdvanceIntelToastQueue()
    {
        if (_intelFogLabel == null || !GodotObject.IsInstanceValid(_intelFogLabel))
        {
            return;
        }

        if (_intelToastQueue.Count > 0)
        {
            string next = _intelToastQueue.Dequeue();
            if (_intelFogLabel.Text != next)
            {
                _intelFogLabel.Text = next;
            }
            _intelFogLabel.Visible = true;
            _intelToastTimer = IntelToastDurationSeconds;
        }
        else
        {
            _intelFogLabel.Visible = false;
            _intelToastTimer = 0f;
        }
    }

    private void ApplyEnvironment(Bridge.WorldSnapshotDto snapshot)
    {
        var season = snapshot.Presentation?.MonsoonSeason ?? Bridge.MonsoonSeasonDto.ClosedDetention;
        bool summerMonsoon = season == Bridge.MonsoonSeasonDto.SummerSouthwest;
        bool winterMonsoon = season == Bridge.MonsoonSeasonDto.WinterNortheast;
        bool detention = season == Bridge.MonsoonSeasonDto.ClosedDetention;
        bool crisis = snapshot.Presentation?.IsCrisisActive ?? false;

        _swayAmplitude = crisis ? 1.5f : (detention ? 1.2f : 1.0f);

        if (_sunLight != null && GodotObject.IsInstanceValid(_sunLight))
        {
            if (crisis)
            {
                _sunLight.LightEnergy = 0.55f;
                _sunLight.LightColor = new Color(0.85f, 0.55f, 0.35f);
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
                _sunLight.LightColor = new Color(0.60f, 0.62f, 0.66f);
            }
        }
        if (_fillLight != null && GodotObject.IsInstanceValid(_fillLight))
        {
            _fillLight.LightEnergy = summerMonsoon ? 0.4f : (crisis ? 0.2f : 0.25f);
        }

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
                sky.SkyTopColor = new Color(0.30f, 0.32f, 0.35f);
                sky.SkyHorizonColor = new Color(0.50f, 0.52f, 0.55f);
            }
        }

        // Winter monsoon gets light sea fog (0.008f); detention/crisis gets dense fog.
        if (_worldEnv?.Environment != null)
        {
            bool foggy = detention || crisis || winterMonsoon;
            _worldEnv.Environment.FogEnabled = foggy;
            _worldEnv.Environment.FogDensity = crisis ? 0.022f : (detention ? 0.018f : 0.008f);
        }

        bool wet = detention || crisis;
        if (_groundMaterial != null)
        {
            _groundMaterial.Roughness = wet ? 0.3f : 0.9f;
        }
        if (_dockMaterial != null)
        {
            _dockMaterial.Roughness = wet ? 0.28f : 0.8f;
        }
        if (_rainParticles != null && GodotObject.IsInstanceValid(_rainParticles))
        {
            _rainParticles.Emitting = wet;
        }
        if (_lanternsContainer != null && GodotObject.IsInstanceValid(_lanternsContainer))
        {
            _lanternsContainer.Visible = wet;
        }
    }

    // ------------------------------------------------------------------
    // Modular scene construction
    // ------------------------------------------------------------------

    private void BuildEnvironment()
    {
        var env = new WorldEnvironment
        {
            Name = "WorldEnv",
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
        var ground = new StaticBody3D { Name = "Ground" };
        ground.AddChild(new CollisionShape3D
        {
            Shape = new BoxShape3D { Size = new Vector3(60, 1, 40) },
            Position = new Vector3(10, -0.5f, 0),
        });
        AddChild(ground);

        _groundMaterial = new StandardMaterial3D
        {
            AlbedoColor = _def.GroundColor,
            Roughness = 0.9f,
        };
        var groundMesh = new MeshInstance3D
        {
            Name = "GroundMesh",
            Mesh = new PlaneMesh { Size = new Vector2(60, 40) },
            Position = new Vector3(10, 0, 0),
            MaterialOverride = _groundMaterial,
        };
        AddChild(groundMesh);

        _dockMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.55f, 0.45f, 0.32f),
            Roughness = 0.8f,
        };
        AddChild(new MeshInstance3D
        {
            Name = "Dock",
            Mesh = new PlaneMesh { Size = new Vector2(16, 8) },
            Position = new Vector3(0, 0.01f, 2),
            MaterialOverride = _dockMaterial,
        });

        AddChild(new MeshInstance3D
        {
            Name = "Ocean",
            Mesh = new PlaneMesh { Size = new Vector2(30, 30) },
            Position = new Vector3(20, 0.01f, 0),
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = _def.WaterColor,
                Metallic = 0.1f,
                Roughness = 0.2f,
            },
        });
    }

    private void BuildModels()
    {
        for (int i = 0; i < _def.Models.Count; i++)
        {
            var m = _def.Models[i];
            var instance = AddModelReturn(m.Folder, m.Position, m.RotationDeg, m.Scale, $"Model_{i}_{m.Folder}");
            if (instance == null)
            {
                continue;
            }
            if (_shipModel == null && string.Equals(m.Folder, ModelChineseJunkShip, StringComparison.OrdinalIgnoreCase))
            {
                _shipModel = instance;
                _shipBasePos = instance.Position;
                _shipBaseRot = instance.RotationDegrees;
                _currentShipY = _shipBasePos.Y;
                _targetShipY = _shipBasePos.Y;
            }
            else if (_silverIngotModel == null && string.Equals(m.Folder, ModelSilverIngot, StringComparison.OrdinalIgnoreCase))
            {
                _silverIngotModel = instance;
            }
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
        for (int i = 0; i < _def.Teleports.Count; i++)
        {
            var t = _def.Teleports[i];
            var tp = new TeleportPoint3D
            {
                Name = $"Teleport_{i}",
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
        for (int i = 0; i < _def.Interactables.Count; i++)
        {
            var item = _def.Interactables[i];
            var interactable = new Interactable3D
            {
                Name = $"Interact_{i}",
                Kind = item.Kind,
                TargetId = item.TargetId,
                Label = item.Label,
                Position = item.Position,
            };
            interactable.Interacted += (k, t) => EmitSignal(SignalName.Interacted, k, t);
            AddChild(interactable);
        }
    }

    private void BuildHint()
    {
        AddChild(new Label3D
        {
            Name = "ControlHint",
            Text = _def.HintText,
            Position = new Vector3(0, 3.2f, 4),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 48,
            Modulate = new Color(0.95f, 0.92f, 0.85f),
            OutlineSize = 8,
            OutlineModulate = new Color(0.1f, 0.1f, 0.1f),
            Font = GetChineseFont(),
        });
    }

    private void BuildLiveWorldNodes()
    {
        BuildCargoPools();
        BuildAssayTable();
        BuildMeltFurnace();
        BuildTojinFence();
        BuildBackgroundShips();
        BuildIntelToast();
        BuildWeatherAndLanterns();
    }

    private void BuildCargoPools()
    {
        _cargoContainer = new Node3D { Name = "CargoContainer" };
        AddChild(_cargoContainer);

        var copperMat = new StandardMaterial3D { AlbedoColor = new Color(0.72f, 0.45f, 0.28f), Metallic = 0.6f, Roughness = 0.4f };
        var silverMat = new StandardMaterial3D { AlbedoColor = new Color(0.90f, 0.90f, 0.95f), Metallic = 0.9f, Roughness = 0.2f };
        var coinMat = new StandardMaterial3D { AlbedoColor = new Color(0.85f, 0.75f, 0.40f), Metallic = 0.7f, Roughness = 0.35f };
        var crateMat = new StandardMaterial3D { AlbedoColor = new Color(0.50f, 0.36f, 0.22f), Roughness = 0.85f };

        // Unit-height (1.0m) BoxMeshes ensure Scale.Y = h and Position.Y = h * 0.5f sit flush on y = 0.
        _copperIngotStack = CreateCargoColumn("CopperIngotStack", new Vector3(-3.0f, 0.5f, 1.5f), copperMat);
        _silverIngotStack = CreateCargoColumn("SilverIngotStack", new Vector3(-2.0f, 0.5f, 1.5f), silverMat);
        _coinsStack = CreateCargoColumn("CoinsStack", new Vector3(-1.0f, 0.5f, 1.5f), coinMat);

        _crateGroup.Clear();
        for (int i = 0; i < 5; i++)
        {
            var crate = new MeshInstance3D
            {
                Name = $"Crate_{i}",
                Mesh = new BoxMesh { Size = new Vector3(0.5f, 0.5f, 0.5f) },
                Position = new Vector3(0.5f + i * 0.6f, 0.25f, 1.5f),
                MaterialOverride = crateMat,
                Visible = false,
            };
            _cargoContainer.AddChild(crate);
            _crateGroup.Add(crate);
        }
    }

    private MeshInstance3D CreateCargoColumn(string name, Vector3 pos, StandardMaterial3D mat)
    {
        var column = new MeshInstance3D
        {
            Name = name,
            Mesh = new BoxMesh { Size = new Vector3(0.8f, 1.0f, 0.8f) },
            Position = pos,
            MaterialOverride = mat,
            Visible = false,
        };
        _cargoContainer!.AddChild(column);
        return column;
    }

    private void BuildAssayTable()
    {
        AddChild(new MeshInstance3D
        {
            Name = "AssayTable",
            Mesh = new BoxMesh { Size = new Vector3(1.2f, 0.8f, 0.7f) },
            Position = new Vector3(-6.5f, 0.4f, 1.5f),
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.45f, 0.33f, 0.2f),
                Roughness = 0.8f,
            },
        });

        _silverCandleLight = new OmniLight3D
        {
            Name = "SilverCandle",
            Position = new Vector3(-6.5f, 0.9f, 1.5f),
            LightColor = new Color(1.0f, 0.8f, 0.5f),
            LightEnergy = 0.8f,
            OmniRange = 2.5f,
        };
        AddChild(_silverCandleLight);

        _silverPurityLabel = new Label3D
        {
            Name = "SilverPurityLabel",
            Text = "",
            Position = new Vector3(-6.5f, 1.3f, 1.5f),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 36,
            Modulate = new Color(0.95f, 0.92f, 0.85f),
            OutlineSize = 6,
            OutlineModulate = new Color(0.1f, 0.1f, 0.1f),
            Font = GetChineseFont(),
        };
        AddChild(_silverPurityLabel);
    }

    private void BuildMeltFurnace()
    {
        AddChild(new MeshInstance3D
        {
            Name = "MeltStove",
            Mesh = new BoxMesh { Size = new Vector3(1.0f, 0.6f, 0.8f) },
            Position = new Vector3(-5.5f, 0.3f, 2.5f),
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.45f, 0.45f, 0.48f),
                Roughness = 0.9f,
            },
        });

        _furnaceCoal = new MeshInstance3D
        {
            Name = "MeltCoal",
            Mesh = new SphereMesh { Radius = 0.12f, Height = 0.24f },
            Position = new Vector3(-5.5f, 0.65f, 2.5f),
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.9f, 0.3f, 0.1f),
                EmissionEnabled = true,
                Emission = new Color(1.0f, 0.4f, 0.1f),
                EmissionEnergyMultiplier = 0.0f,
            },
        };
        AddChild(_furnaceCoal);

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
    }

    private void BuildTojinFence()
    {
        _tojinFence = new Node3D { Name = "TojinFence" };
        if (IsNagasakiPort())
        {
            var woodMat = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.42f, 0.30f, 0.18f),
                Roughness = 0.8f,
            };

            // Fence posts along x=8, leaving a walkable gate gap at z = 1.2..2.8.
            for (int i = 0; i < 11; i++)
            {
                float z = -5.0f + i * 1.0f;
                if (z > 1.2f && z < 2.8f)
                {
                    continue;
                }
                _tojinFence.AddChild(new MeshInstance3D
                {
                    Name = $"FencePost_{i}",
                    Mesh = new BoxMesh { Size = new Vector3(0.15f, 1.6f, 0.15f) },
                    Position = new Vector3(8.0f, 0.8f, z),
                    MaterialOverride = woodMat,
                });
            }

            // Split each horizontal rail into two segments around the gate gap (z = 1.2..2.8).
            for (int rail = 0; rail < 2; rail++)
            {
                float y = 0.5f + rail * 0.6f;
                _tojinFence.AddChild(new MeshInstance3D
                {
                    Name = $"FenceRailSouth_{rail}",
                    Mesh = new BoxMesh { Size = new Vector3(0.1f, 0.1f, 6.2f) },
                    Position = new Vector3(8.0f, y, -1.9f),
                    MaterialOverride = woodMat,
                });
                _tojinFence.AddChild(new MeshInstance3D
                {
                    Name = $"FenceRailNorth_{rail}",
                    Mesh = new BoxMesh { Size = new Vector3(0.1f, 0.1f, 2.2f) },
                    Position = new Vector3(8.0f, y, 3.9f),
                    MaterialOverride = woodMat,
                });
            }

            // Gate lintel and "唐人屋敷" sign above the open passage.
            _tojinFence.AddChild(new MeshInstance3D
            {
                Name = "FenceLintel",
                Mesh = new BoxMesh { Size = new Vector3(0.15f, 0.15f, 1.6f) },
                Position = new Vector3(8.0f, 1.7f, 2.0f),
                MaterialOverride = woodMat,
            });
            _tojinFence.AddChild(new Label3D
            {
                Name = "TojinSign",
                Text = "唐人屋敷",
                Position = new Vector3(8.0f, 2.3f, 2.0f),
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                FontSize = 40,
                Modulate = new Color(0.95f, 0.9f, 0.8f),
                OutlineSize = 6,
                OutlineModulate = new Color(0.1f, 0.1f, 0.1f),
                Font = GetChineseFont(),
            });
        }
        AddChild(_tojinFence);
    }

    private void BuildBackgroundShips()
    {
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
            var bgShip = AddModelReturn(ModelChineseJunkShip, bgShipPositions[i], new Vector3(0, 90, 0), 0.35f, $"BgShip_{i}");
            if (bgShip != null)
            {
                bgShip.Visible = false;
                _bgShips.Add(bgShip);
            }
        }

        _quotaBadge = new Label3D
        {
            Name = "QuotaBadge",
            Text = "",
            Position = new Vector3(0, 2.6f, 4),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 36,
            Modulate = new Color(0.95f, 0.9f, 0.8f),
            OutlineSize = 6,
            OutlineModulate = new Color(0.1f, 0.1f, 0.1f),
            Font = GetChineseFont(),
            Visible = IsNagasakiPort(),
        };
        AddChild(_quotaBadge);
    }

    private void BuildIntelToast()
    {
        _intelFogLabel = new Label3D
        {
            Name = "IntelFog",
            Text = "",
            Position = new Vector3(32, 4, -10),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 40,
            Modulate = new Color(0.85f, 0.85f, 0.9f, 0.9f),
            OutlineSize = 6,
            OutlineModulate = new Color(0.1f, 0.1f, 0.1f),
            Font = GetChineseFont(),
            Visible = false,
        };
        AddChild(_intelFogLabel);
    }

    private void BuildWeatherAndLanterns()
    {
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
            _lanternsContainer.AddChild(new OmniLight3D
            {
                Name = $"Lantern_{i}",
                Position = lanternPositions[i],
                LightColor = new Color(1.0f, 0.55f, 0.2f),
                LightEnergy = 1.6f,
                OmniRange = 5.0f,
            });
            _lanternsContainer.AddChild(new MeshInstance3D
            {
                Name = $"LanternSphere_{i}",
                Mesh = new SphereMesh { Radius = 0.18f, Height = 0.36f },
                Position = lanternPositions[i],
                MaterialOverride = lanternMat,
            });
        }
        _lanternsContainer.Visible = false;
        AddChild(_lanternsContainer);
    }

    // ------------------------------------------------------------------
    // Helpers & resource caches
    // ------------------------------------------------------------------

    private Font? GetChineseFont()
    {
        if (!_fontChecked)
        {
            _fontChecked = true;
            _cachedFont = ResourceLoader.Exists(ChineseFontPath)
                ? GD.Load<Font>(ChineseFontPath)
                : null;
        }
        return _cachedFont;
    }

    private void EnsureSharedSilverMaterials()
    {
        _silverMatBright ??= new StandardMaterial3D
        {
            AlbedoColor = new Color(0.95f, 0.95f, 0.98f),
            Metallic = 0.95f,
            Roughness = 0.15f,
        };
        _silverMatDim ??= new StandardMaterial3D
        {
            AlbedoColor = new Color(0.70f, 0.70f, 0.75f),
            Metallic = 0.70f,
            Roughness = 0.35f,
        };
        _silverMatDebased ??= new StandardMaterial3D
        {
            AlbedoColor = new Color(0.65f, 0.45f, 0.35f),
            Metallic = 0.40f,
            Roughness = 0.55f,
        };
    }

    private PackedScene? LoadCachedScene(string folder)
    {
        if (_sceneCache.TryGetValue(folder, out var cached))
        {
            return cached;
        }

        var path = $"res://Assets/3D/{folder}/scene.gltf";
        if (!ResourceLoader.Exists(path))
        {
            GD.PushWarning($"Scene3DManager: model not found at {path}");
            _sceneCache[folder] = null;
            return null;
        }

        var scene = GD.Load<PackedScene>(path);
        if (scene is null)
        {
            GD.PushWarning($"Scene3DManager: failed to load {path}");
        }
        _sceneCache[folder] = scene;
        return scene;
    }

    private Node3D? AddModelReturn(string folder, Vector3 position, Vector3 rotationDeg, float scale, string? nodeName = null)
    {
        var scene = LoadCachedScene(folder);
        if (scene is null)
        {
            return null;
        }

        var instance = scene.Instantiate<Node3D>();
        instance.Name = string.IsNullOrEmpty(nodeName) ? folder : nodeName;
        instance.Position = position;
        instance.RotationDegrees = rotationDeg;
        instance.Scale = Vector3.One * scale;
        AddChild(instance);
        return instance;
    }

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
}
