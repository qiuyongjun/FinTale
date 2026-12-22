using System;
using System.Collections.Generic;
using FinTale.Fishing;
using Godot;

namespace FinTale.Gameplay;

/// <summary>
/// 场景配置（Godot Resource，存放在 data/scene_&lt;id&gt;.tres）：
/// 背景、前置解锁场景，以及按近岸/中距离/远水分组的图鉴格（鱼种 Id 与相对权重）。
/// 同一鱼种在不同场景可属于不同力度段并拥有不同权重。
/// </summary>
[GlobalClass]
public partial class SceneDefinition : Resource
{
    [Export] public string Id { get; set; } = "";
    [Export] public string DisplayName { get; set; } = "";
    [Export] public string BackgroundPath { get; set; } = "";
    /// <summary>前置场景 Id；为空表示初始开放（河流）。</summary>
    [Export] public string PrerequisiteScene { get; set; } = "";

    [ExportGroup("近岸")]
    [Export] public string[] NearFishIds { get; set; } = Array.Empty<string>();
    [Export] public int[] NearWeights { get; set; } = Array.Empty<int>();

    [ExportGroup("中距离")]
    [Export] public string[] MiddleFishIds { get; set; } = Array.Empty<string>();
    [Export] public int[] MiddleWeights { get; set; } = Array.Empty<int>();

    [ExportGroup("远水")]
    [Export] public string[] FarFishIds { get; set; } = Array.Empty<string>();
    [Export] public int[] FarWeights { get; set; } = Array.Empty<int>();

    /// <summary>转为纯 C# 场景清单；校验数组长度、权重、空 Id 与同场景重复鱼种。</summary>
    public SceneCatalog ToScene()
    {
        if (string.IsNullOrWhiteSpace(Id))
            throw new InvalidOperationException("SceneDefinition 缺少 Id");

        var slots = new List<SceneSlot>();
        var seen = new HashSet<string>();
        AddZone(slots, seen, FishZone.Near, NearFishIds, NearWeights);
        AddZone(slots, seen, FishZone.Middle, MiddleFishIds, MiddleWeights);
        AddZone(slots, seen, FishZone.Far, FarFishIds, FarWeights);
        if (slots.Count == 0)
            throw new InvalidOperationException($"SceneDefinition {Id} 没有任何图鉴格");

        return new SceneCatalog
        {
            Id = Id,
            DisplayName = DisplayName,
            BackgroundPath = BackgroundPath ?? "",
            PrerequisiteScene = PrerequisiteScene ?? "",
            Slots = slots,
        };
    }

    private void AddZone(List<SceneSlot> slots, HashSet<string> seen, FishZone zone, string[]? ids, int[]? weights)
    {
        ids ??= Array.Empty<string>();
        weights ??= Array.Empty<int>();
        if (ids.Length != weights.Length)
            throw new InvalidOperationException(
                $"SceneDefinition {Id} 的{CastZones.Label(zone)}数组长度不一致：鱼种 {ids.Length} 个，权重 {weights.Length} 个");
        for (int i = 0; i < ids.Length; i++)
        {
            string fishId = ids[i]?.Trim() ?? "";
            if (string.IsNullOrEmpty(fishId))
                throw new InvalidOperationException($"SceneDefinition {Id} 的{CastZones.Label(zone)}第 {i + 1} 项缺少鱼种 Id");
            if (weights[i] <= 0)
                throw new InvalidOperationException($"SceneDefinition {Id} 的鱼种 {fishId} 权重无效：{weights[i]}");
            if (!seen.Add(fishId))
                throw new InvalidOperationException($"SceneDefinition {Id} 中鱼种重复：{fishId}");
            slots.Add(new SceneSlot(fishId, zone, weights[i]));
        }
    }
}
