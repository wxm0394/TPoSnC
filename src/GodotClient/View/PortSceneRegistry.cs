using Godot;
using System.Collections.Generic;

namespace SilverCopper.GodotClient.View;

/// <summary>
/// Data-driven registry of all 3D port scenes. Each entry is a pure
/// <see cref="PortSceneDefinition"/> (palette, spawn, models, teleports,
/// interactables) so a new port can be added without writing scene-building
/// code. Pure presentation data — never holds economic state (ARCHITECTURE.md §9).
/// </summary>
public static class PortSceneRegistry
{
    /// <summary>All registered port scenes, keyed by CoreSim port id.</summary>
    public static IReadOnlyDictionary<string, PortSceneDefinition> All { get; } = BuildAll();

    /// <summary>Returns the scene for a port id, or null if not registered.</summary>
    public static PortSceneDefinition? Find(string portId)
        => All.TryGetValue(portId, out var def) ? def : null;

    private static Dictionary<string, PortSceneDefinition> BuildAll()
    {
        var map = new Dictionary<string, PortSceneDefinition>
        {
            ["nagasaki"] = Nagasaki(),
            ["ningbo_zhapu"] = NingboZhapu(),
            ["manila"] = Manila(),
            ["canton_macau"] = CantonMacau(),
            ["kyakhta"] = Kyakhta(),
            ["ryukyu_annam"] = RyukyuAnnam(),
        };
        return map;
    }

    // ------------------------------------------------------------------
    // 长崎唐馆与出岛 (Nagasaki / Dejima)
    // ------------------------------------------------------------------
    private static PortSceneDefinition Nagasaki() => new()
    {
        PortId = "nagasaki",
        DisplayName = "长崎唐馆与出岛",
        HintText = "WASD 移动 · 左键拖拽视角 · [E] 键交互 3D 物体 · 走到码头/船边传送",
        SkyTop = new Color(0.55f, 0.68f, 0.75f),
        SkyHorizon = new Color(0.85f, 0.82f, 0.72f),
        GroundColor = new Color(0.45f, 0.36f, 0.26f),
        WaterColor = new Color(0.15f, 0.30f, 0.38f),
        SpawnPosition = new Vector3(0, 1.0f, 4.0f),
        SpawnRotationDeg = Vector3.Zero,
        Models = new List<ModelPlacement>
        {
            new() { Folder = "japanese_building", Position = new Vector3(-6, 0, 2), RotationDeg = new Vector3(0, 20, 0), Scale = 1.0f },
            new() { Folder = "torii_gate", Position = new Vector3(4, 0, -3), RotationDeg = new Vector3(0, -30, 0), Scale = 1.0f },
            new() { Folder = "chinese_junk_ship", Position = new Vector3(20, 0, -2.5f), RotationDeg = new Vector3(0, 90, 0), Scale = 1.0f },
            new() { Folder = "japanese_chest", Position = new Vector3(0.5f, 0, 1.8f), RotationDeg = new Vector3(0, 0, 0), Scale = 1.0f },
            new() { Folder = "lowpoly_crate", Position = new Vector3(-1.5f, 0, 2.0f), RotationDeg = new Vector3(0, 15, 0), Scale = 1.0f },
            new() { Folder = "lowpoly_crate", Position = new Vector3(-2.2f, 0, 2.6f), RotationDeg = new Vector3(0, 40, 0), Scale = 0.9f },
            new() { Folder = "silver_ingot", Position = new Vector3(0.9f, 0, 2.2f), RotationDeg = new Vector3(0, 0, 0), Scale = 0.8f },
        },
        Teleports = new List<TeleportPlacement>
        {
            new() { Label = "码头", Position = new Vector3(8, 0.5f, 2), TargetPosition = new Vector3(20, 1, 0), TargetRotationDeg = new Vector3(0, 180, 0) },
            new() { Label = "唐馆", Position = new Vector3(16, 0.5f, 0), TargetPosition = new Vector3(0, 1, 4), TargetRotationDeg = new Vector3(0, 0, 0) },
            new() { Label = "出海", Position = new Vector3(20, 0.5f, -1.5f), TargetPosition = Vector3.Zero, TargetRotationDeg = Vector3.Zero, EmitOnActivate = true },
        },
        Interactables = new List<InteractablePlacement>
        {
            new() { Kind = "Warehouse", TargetId = "nagasaki_warehouse", Label = "唐馆财箱", Position = new Vector3(0.5f, 0.5f, 1.8f) },
            new() { Kind = "Warehouse", TargetId = "nagasaki_warehouse", Label = "货箱堆", Position = new Vector3(-1.5f, 0.5f, 2.0f) },
            new() { Kind = "Ship", TargetId = "nagasaki_ship", Label = "信牌商船", Position = new Vector3(20, 1.0f, -2.5f) },
        },
    };

    // ------------------------------------------------------------------
    // 宁波乍浦港 (Ningbo / Zhapu)
    // ------------------------------------------------------------------
    private static PortSceneDefinition NingboZhapu() => new()
    {
        PortId = "ningbo_zhapu",
        DisplayName = "宁波乍浦港",
        HintText = "WASD 移动 · 左键拖拽视角 · [E] 键交互 3D 物体 · 走到码头/船边传送",
        SkyTop = new Color(0.50f, 0.62f, 0.70f),
        SkyHorizon = new Color(0.80f, 0.78f, 0.70f),
        GroundColor = new Color(0.40f, 0.34f, 0.24f),
        WaterColor = new Color(0.20f, 0.35f, 0.40f),
        SpawnPosition = new Vector3(0, 1.0f, 4.0f),
        SpawnRotationDeg = Vector3.Zero,
        Models = new List<ModelPlacement>
        {
            new() { Folder = "chinese_junk_ship", Position = new Vector3(20, 0, -2.5f), RotationDeg = new Vector3(0, 90, 0), Scale = 1.0f },
            new() { Folder = "lowpoly_crate", Position = new Vector3(-1.5f, 0, 2.0f), RotationDeg = new Vector3(0, 15, 0), Scale = 1.0f },
            new() { Folder = "lowpoly_crate", Position = new Vector3(-2.2f, 0, 2.6f), RotationDeg = new Vector3(0, 40, 0), Scale = 0.9f },
            new() { Folder = "japanese_chest", Position = new Vector3(0.5f, 0, 1.8f), RotationDeg = new Vector3(0, 0, 0), Scale = 1.0f },
            new() { Folder = "silver_ingot", Position = new Vector3(0.9f, 0, 2.2f), RotationDeg = new Vector3(0, 0, 0), Scale = 0.8f },
            new() { Folder = "coins_pack", Position = new Vector3(1.4f, 0, 2.6f), RotationDeg = new Vector3(0, 0, 0), Scale = 0.8f },
        },
        Teleports = new List<TeleportPlacement>
        {
            new() { Label = "码头", Position = new Vector3(8, 0.5f, 2), TargetPosition = new Vector3(20, 1, 0), TargetRotationDeg = new Vector3(0, 180, 0) },
            new() { Label = "货栈", Position = new Vector3(16, 0.5f, 0), TargetPosition = new Vector3(0, 1, 4), TargetRotationDeg = new Vector3(0, 0, 0) },
            new() { Label = "出海", Position = new Vector3(20, 0.5f, -1.5f), TargetPosition = Vector3.Zero, TargetRotationDeg = Vector3.Zero, EmitOnActivate = true },
        },
        Interactables = new List<InteractablePlacement>
        {
            new() { Kind = "Warehouse", TargetId = "ningbo_warehouse", Label = "浙海关财箱", Position = new Vector3(0.5f, 0.5f, 1.8f) },
            new() { Kind = "Warehouse", TargetId = "ningbo_warehouse", Label = "粮棉货箱", Position = new Vector3(-1.5f, 0.5f, 2.0f) },
            new() { Kind = "Ship", TargetId = "ningbo_ship", Label = "乍浦商船", Position = new Vector3(20, 1.0f, -2.5f) },
        },
    };

    // ------------------------------------------------------------------
    // 马尼拉港 (Manila / Intramuros)
    // ------------------------------------------------------------------
    private static PortSceneDefinition Manila() => new()
    {
        PortId = "manila",
        DisplayName = "马尼拉港",
        HintText = "WASD 移动 · 左键拖拽视角 · [E] 键交互 3D 物体 · 走到码头/船边传送",
        SkyTop = new Color(0.30f, 0.55f, 0.70f),
        SkyHorizon = new Color(0.85f, 0.80f, 0.70f),
        GroundColor = new Color(0.55f, 0.45f, 0.30f),
        WaterColor = new Color(0.20f, 0.40f, 0.50f),
        SpawnPosition = new Vector3(0, 1.0f, 4.0f),
        SpawnRotationDeg = Vector3.Zero,
        Models = new List<ModelPlacement>
        {
            new() { Folder = "chinese_junk_ship", Position = new Vector3(20, 0, -2.5f), RotationDeg = new Vector3(0, 90, 0), Scale = 1.0f },
            new() { Folder = "lowpoly_crate", Position = new Vector3(-1.5f, 0, 2.0f), RotationDeg = new Vector3(0, 15, 0), Scale = 1.0f },
            new() { Folder = "lowpoly_crate", Position = new Vector3(-2.2f, 0, 2.6f), RotationDeg = new Vector3(0, 40, 0), Scale = 0.9f },
            new() { Folder = "japanese_chest", Position = new Vector3(0.5f, 0, 1.8f), RotationDeg = new Vector3(0, 0, 0), Scale = 1.0f },
            new() { Folder = "silver_ingot", Position = new Vector3(0.9f, 0, 2.2f), RotationDeg = new Vector3(0, 0, 0), Scale = 0.8f },
            new() { Folder = "flintlock_pistol", Position = new Vector3(1.4f, 0, 2.6f), RotationDeg = new Vector3(0, 0, 0), Scale = 0.8f },
        },
        Teleports = new List<TeleportPlacement>
        {
            new() { Label = "码头", Position = new Vector3(8, 0.5f, 2), TargetPosition = new Vector3(20, 1, 0), TargetRotationDeg = new Vector3(0, 180, 0) },
            new() { Label = "商馆", Position = new Vector3(16, 0.5f, 0), TargetPosition = new Vector3(0, 1, 4), TargetRotationDeg = new Vector3(0, 0, 0) },
            new() { Label = "出海", Position = new Vector3(20, 0.5f, -1.5f), TargetPosition = Vector3.Zero, TargetRotationDeg = Vector3.Zero, EmitOnActivate = true },
        },
        Interactables = new List<InteractablePlacement>
        {
            new() { Kind = "Warehouse", TargetId = "manila_warehouse", Label = "大帆船银箱", Position = new Vector3(0.5f, 0.5f, 1.8f) },
            new() { Kind = "Warehouse", TargetId = "manila_warehouse", Label = "香料货箱", Position = new Vector3(-1.5f, 0.5f, 2.0f) },
            new() { Kind = "Ship", TargetId = "manila_ship", Label = "马尼拉大帆船", Position = new Vector3(20, 1.0f, -2.5f) },
        },
    };

    // ------------------------------------------------------------------
    // 广州十三行 (Canton / Macau)
    // ------------------------------------------------------------------
    private static PortSceneDefinition CantonMacau() => new()
    {
        PortId = "canton_macau",
        DisplayName = "广州十三行",
        HintText = "WASD 移动 · 左键拖拽视角 · [E] 键交互 3D 物体 · 走到码头/船边传送",
        SkyTop = new Color(0.60f, 0.55f, 0.50f),
        SkyHorizon = new Color(0.90f, 0.75f, 0.60f),
        GroundColor = new Color(0.50f, 0.40f, 0.28f),
        WaterColor = new Color(0.30f, 0.35f, 0.30f),
        SpawnPosition = new Vector3(0, 1.0f, 4.0f),
        SpawnRotationDeg = Vector3.Zero,
        Models = new List<ModelPlacement>
        {
            new() { Folder = "chinese_junk_ship", Position = new Vector3(20, 0, -2.5f), RotationDeg = new Vector3(0, 90, 0), Scale = 1.0f },
            new() { Folder = "lowpoly_crate", Position = new Vector3(-1.5f, 0, 2.0f), RotationDeg = new Vector3(0, 15, 0), Scale = 1.0f },
            new() { Folder = "lowpoly_crate", Position = new Vector3(-2.2f, 0, 2.6f), RotationDeg = new Vector3(0, 40, 0), Scale = 0.9f },
            new() { Folder = "japanese_chest", Position = new Vector3(0.5f, 0, 1.8f), RotationDeg = new Vector3(0, 0, 0), Scale = 1.0f },
            new() { Folder = "cloisonne_vase", Position = new Vector3(0.9f, 0, 2.2f), RotationDeg = new Vector3(0, 0, 0), Scale = 0.8f },
            new() { Folder = "japan_porcelain_vase", Position = new Vector3(1.4f, 0, 2.6f), RotationDeg = new Vector3(0, 0, 0), Scale = 0.8f },
        },
        Teleports = new List<TeleportPlacement>
        {
            new() { Label = "码头", Position = new Vector3(8, 0.5f, 2), TargetPosition = new Vector3(20, 1, 0), TargetRotationDeg = new Vector3(0, 180, 0) },
            new() { Label = "十三行", Position = new Vector3(16, 0.5f, 0), TargetPosition = new Vector3(0, 1, 4), TargetRotationDeg = new Vector3(0, 0, 0) },
            new() { Label = "出海", Position = new Vector3(20, 0.5f, -1.5f), TargetPosition = Vector3.Zero, TargetRotationDeg = Vector3.Zero, EmitOnActivate = true },
        },
        Interactables = new List<InteractablePlacement>
        {
            new() { Kind = "Warehouse", TargetId = "canton_warehouse", Label = "十三行财箱", Position = new Vector3(0.5f, 0.5f, 1.8f) },
            new() { Kind = "Warehouse", TargetId = "canton_warehouse", Label = "瓷器货箱", Position = new Vector3(-1.5f, 0.5f, 2.0f) },
            new() { Kind = "Ship", TargetId = "canton_ship", Label = "珠江红头船", Position = new Vector3(20, 1.0f, -2.5f) },
        },
    };

    // ------------------------------------------------------------------
    // 恰克图贸易市集 (Kyakhta)
    // ------------------------------------------------------------------
    private static PortSceneDefinition Kyakhta() => new()
    {
        PortId = "kyakhta",
        DisplayName = "恰克图贸易市集",
        HintText = "WASD 移动 · 左键拖拽视角 · [E] 键交互 3D 物体 · 走到关卡/车队传送",
        SkyTop = new Color(0.55f, 0.60f, 0.65f),
        SkyHorizon = new Color(0.80f, 0.80f, 0.78f),
        GroundColor = new Color(0.55f, 0.50f, 0.45f),
        WaterColor = new Color(0.30f, 0.35f, 0.40f),
        SpawnPosition = new Vector3(0, 1.0f, 4.0f),
        SpawnRotationDeg = Vector3.Zero,
        Models = new List<ModelPlacement>
        {
            new() { Folder = "lowpoly_crate", Position = new Vector3(-1.5f, 0, 2.0f), RotationDeg = new Vector3(0, 15, 0), Scale = 1.0f },
            new() { Folder = "lowpoly_crate", Position = new Vector3(-2.2f, 0, 2.6f), RotationDeg = new Vector3(0, 40, 0), Scale = 0.9f },
            new() { Folder = "japanese_chest", Position = new Vector3(0.5f, 0, 1.8f), RotationDeg = new Vector3(0, 0, 0), Scale = 1.0f },
            new() { Folder = "silver_ingot", Position = new Vector3(0.9f, 0, 2.2f), RotationDeg = new Vector3(0, 0, 0), Scale = 0.8f },
            new() { Folder = "ingots_pack", Position = new Vector3(1.4f, 0, 2.6f), RotationDeg = new Vector3(0, 0, 0), Scale = 0.8f },
            new() { Folder = "coins_pack", Position = new Vector3(2.0f, 0, 3.0f), RotationDeg = new Vector3(0, 0, 0), Scale = 0.8f },
        },
        Teleports = new List<TeleportPlacement>
        {
            new() { Label = "关卡", Position = new Vector3(8, 0.5f, 2), TargetPosition = new Vector3(20, 1, 0), TargetRotationDeg = new Vector3(0, 180, 0) },
            new() { Label = "买卖城", Position = new Vector3(16, 0.5f, 0), TargetPosition = new Vector3(0, 1, 4), TargetRotationDeg = new Vector3(0, 0, 0) },
            new() { Label = "出关", Position = new Vector3(20, 0.5f, -1.5f), TargetPosition = Vector3.Zero, TargetRotationDeg = Vector3.Zero, EmitOnActivate = true },
        },
        Interactables = new List<InteractablePlacement>
        {
            new() { Kind = "Warehouse", TargetId = "kyakhta_warehouse", Label = "茶箱堆", Position = new Vector3(-1.5f, 0.5f, 2.0f) },
            new() { Kind = "Warehouse", TargetId = "kyakhta_warehouse", Label = "银锭库", Position = new Vector3(0.9f, 0.5f, 2.2f) },
            new() { Kind = "Ship", TargetId = "kyakhta_caravan", Label = "茶马车队", Position = new Vector3(20, 1.0f, -2.5f) },
        },
    };

    // ------------------------------------------------------------------
    // 琉球那霸港 (Ryukyu / Annam)
    // ------------------------------------------------------------------
    private static PortSceneDefinition RyukyuAnnam() => new()
    {
        PortId = "ryukyu_annam",
        DisplayName = "琉球那霸港",
        HintText = "WASD 移动 · 左键拖拽视角 · [E] 键交互 3D 物体 · 走到码头/船边传送",
        SkyTop = new Color(0.40f, 0.60f, 0.75f),
        SkyHorizon = new Color(0.85f, 0.85f, 0.80f),
        GroundColor = new Color(0.50f, 0.45f, 0.35f),
        WaterColor = new Color(0.20f, 0.45f, 0.55f),
        SpawnPosition = new Vector3(0, 1.0f, 4.0f),
        SpawnRotationDeg = Vector3.Zero,
        Models = new List<ModelPlacement>
        {
            new() { Folder = "torii_gate", Position = new Vector3(4, 0, -3), RotationDeg = new Vector3(0, -30, 0), Scale = 1.0f },
            new() { Folder = "chinese_junk_ship", Position = new Vector3(20, 0, -2.5f), RotationDeg = new Vector3(0, 90, 0), Scale = 1.0f },
            new() { Folder = "lowpoly_crate", Position = new Vector3(-1.5f, 0, 2.0f), RotationDeg = new Vector3(0, 15, 0), Scale = 1.0f },
            new() { Folder = "lowpoly_crate", Position = new Vector3(-2.2f, 0, 2.6f), RotationDeg = new Vector3(0, 40, 0), Scale = 0.9f },
            new() { Folder = "japanese_chest", Position = new Vector3(0.5f, 0, 1.8f), RotationDeg = new Vector3(0, 0, 0), Scale = 1.0f },
            new() { Folder = "japan_porcelain_vase", Position = new Vector3(0.9f, 0, 2.2f), RotationDeg = new Vector3(0, 0, 0), Scale = 0.8f },
            new() { Folder = "cloisonne_vase", Position = new Vector3(1.4f, 0, 2.6f), RotationDeg = new Vector3(0, 0, 0), Scale = 0.8f },
        },
        Teleports = new List<TeleportPlacement>
        {
            new() { Label = "码头", Position = new Vector3(8, 0.5f, 2), TargetPosition = new Vector3(20, 1, 0), TargetRotationDeg = new Vector3(0, 180, 0) },
            new() { Label = "首里", Position = new Vector3(16, 0.5f, 0), TargetPosition = new Vector3(0, 1, 4), TargetRotationDeg = new Vector3(0, 0, 0) },
            new() { Label = "出海", Position = new Vector3(20, 0.5f, -1.5f), TargetPosition = Vector3.Zero, TargetRotationDeg = Vector3.Zero, EmitOnActivate = true },
        },
        Interactables = new List<InteractablePlacement>
        {
            new() { Kind = "Warehouse", TargetId = "ryukyu_warehouse", Label = "进贡财箱", Position = new Vector3(0.5f, 0.5f, 1.8f) },
            new() { Kind = "Warehouse", TargetId = "ryukyu_warehouse", Label = "中转货箱", Position = new Vector3(-1.5f, 0.5f, 2.0f) },
            new() { Kind = "Ship", TargetId = "ryukyu_ship", Label = "进贡船", Position = new Vector3(20, 1.0f, -2.5f) },
        },
    };
}
