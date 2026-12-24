using System;
using System.Collections.Generic;
using System.Linq;

namespace FinTale.Fishing;

public sealed record BaitGuide(string Id, string Name, string Location, string Conditions, string Status, bool CanUse);

public enum PickStatus
{
    Ok,
    /// <summary>当前条件下没有可钓的鱼（例如场景或力度段无鱼、时段/天气过滤后为空）。</summary>
    NoCandidate,
    /// <summary>配置错误：场景不存在、引用无效鱼种或权重无效，需要记录并取消本竿。</summary>
    ConfigError,
}

public sealed record PickResult(
    PickStatus Status,
    FishSpecies? Fish,
    FishZone Zone,
    bool UsedGuarantee,
    string? Error,
    string? GuaranteeHint = null,
    string BaitUsed = "")
{
    public bool Success => Status == PickStatus.Ok && Fish != null;
}

/// <summary>
/// 按场景与力度段选鱼（纯 C#）：筛选时刻/天气/当地前置，按稳定顺序累加整数权重抽取，
/// 并按场景+力度段维护“连续 4 条本段重复渔获后只抽可钓新条目”的保底。
/// Draw 本身不修改状态；只有成功钓获后调用 RecordCatch 才点亮图鉴格并更新保底计数，
/// 松手抽取会消耗随机数，收杆、漏鱼和跑鱼不会消耗保底机会。
/// </summary>
public sealed class FishPoolPicker
{
    private readonly FishCatalog _catalog;
    private readonly Random _rng;
    private readonly Dictionary<string, HashSet<string>> _litByScene = new();
    private readonly Dictionary<(string SceneId, FishZone Zone), int> _duplicates = new();
    private static readonly IReadOnlySet<string> EmptySet = new HashSet<string>();

    public FishPoolPicker(FishCatalog catalog, int seed)
    {
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _rng = new Random(seed);
    }

    public FishCatalog Catalog => _catalog;

    /// <summary>当前场景+力度段的连续重复计数（0–4）。</summary>
    public int DuplicateCount(string sceneId, FishZone zone) =>
        _duplicates.TryGetValue((sceneId, zone), out int count) ? count : 0;

    /// <summary>当地图鉴是否已点亮该鱼种（只认本场景成功钓获）。</summary>
    public bool IsLit(string sceneId, string fishId) =>
        _litByScene.TryGetValue(sceneId, out HashSet<string>? lit) && lit.Contains(fishId);

    public IReadOnlySet<string> LocalCaught(string sceneId) =>
        _litByScene.TryGetValue(sceneId, out HashSet<string>? lit) ? lit : EmptySet;

    /// <summary>预览下一竿，复用实际候选池，不推进随机序列或保底计数。</summary>
    public BaitGuide DescribeBait(string id, string sceneId, FishingCondition condition)
    {
        if (id == Tackle.Universal)
            return new(id, "通用鱼饵", "全部钓场 · 任意距离", "全天 · 天气不限", "当前可用", true);
        if (!_catalog.TryGetSpecies(id, out var fish) || !Tackle.Supports(fish))
            return new(id, "未知鱼饵", "", "", "无对应鱼种", false);

        string name = fish.DisplayName + "专用饵";
        var locations = _catalog.Scenes.SelectMany(scene => scene.Slots
            .Where(slot => slot.FishId == id).Select(slot => (Scene: scene, slot.Zone))).ToList();
        var local = locations.Find(entry => entry.Scene.Id == sceneId);
        bool here = local.Scene != null;
        string location = here ? $"{local.Scene!.DisplayName} · {CastZones.Label(local.Zone)}"
            : string.Join(" / ", locations.Select(entry => $"{entry.Scene.DisplayName} · {CastZones.Label(entry.Zone)}"));
        string conditions = FishAvailability.Describe(fish, condition);
        var check = FishAvailability.Check(fish, condition, LocalCaught(sceneId));
        var reasons = new List<string>();
        if (!here)
            reasons.Add("请切换钓场");
        else if (!check.PrerequisiteMet)
            reasons.Add("先钓到" + _catalog.GetSpecies(fish.RequiresCatch).DisplayName);
        if (!check.TimeMet)
            reasons.Add("时段不符");
        if (!check.WeatherMet)
            reasons.Add(fish.Weather == FishingWeather.Rain ? "需雨天" : "需晴天");
        if (reasons.Count != 0)
            return new(id, name, location, conditions, string.Join(" · ", reasons), false);

        if (!TryBuildPool(sceneId, local.Zone, condition, out var pool, out _, out _, out _))
            return new(id, name, location, conditions, "暂不可钓", false);
        if (!pool.Exists(entry => entry.Species.Id == id))
            return new(id, name, location, conditions, "保底优先，本竿只出新鱼", false);
        if (pool.Count == 1)
            return new(id, name, location, conditions, "当前只出目标鱼，无需用饵", false);
        return new(id, name, location, conditions, "当前可钓", true);
    }

    /// <summary>正式抽取：消耗自身随机序列；条件使用松手时的快照。</summary>
    public PickResult Draw(CastSnapshot snapshot) => Draw(snapshot.SceneId, snapshot.Zone, snapshot.Condition, snapshot.Bait);

    public PickResult Draw(string sceneId, FishZone zone, FishingCondition condition, string bait = "")
    {
        if (!TryBuildPool(sceneId, zone, condition, out List<(FishSpecies Species, int Weight)> candidates,
                out bool guaranteed, out string? guaranteeHint, out PickResult? failure))
            return failure!;
        string used = ApplyBait(candidates, bait);
        int total = candidates.Sum(c => c.Weight);
        return Select(zone, candidates, guaranteed, _rng.Next(total), guaranteeHint) with { BaitUsed = used };
    }

    /// <summary>指定 0 到候选权重和-1 的随机点数，便于验证权重边界。</summary>
    public PickResult DrawWithRoll(CastSnapshot snapshot, int roll) =>
        DrawWithRoll(snapshot.SceneId, snapshot.Zone, snapshot.Condition, roll, snapshot.Bait);

    public PickResult DrawWithRoll(string sceneId, FishZone zone, FishingCondition condition, int roll, string bait = "")
    {
        if (!TryBuildPool(sceneId, zone, condition, out List<(FishSpecies Species, int Weight)> candidates,
                out bool guaranteed, out string? guaranteeHint, out PickResult? failure))
            return failure!;
        string used = ApplyBait(candidates, bait);
        int total = candidates.Sum(c => c.Weight);
        if (roll < 0 || roll >= total)
            throw new ArgumentOutOfRangeException(nameof(roll), roll, $"随机点数必须在 0–{total - 1} 范围内");
        return Select(zone, candidates, guaranteed, roll, guaranteeHint) with { BaitUsed = used };
    }

    /// <summary>
    /// 成功钓获后更新当地图鉴与保底：首次点亮本段条目重置该段重复计数，
    /// 重复渔获则累加并停在 4。返回是否为本地新鱼。
    /// </summary>
    public bool RecordCatch(string sceneId, FishZone zone, string fishId)
    {
        SceneCatalog scene = _catalog.GetScene(sceneId);
        bool inZone = scene.Slots.Any(slot => slot.Zone == zone && slot.FishId == fishId);
        if (!inZone)
            throw new InvalidOperationException($"场景 {sceneId} 的{CastZones.Label(zone)}分区中没有鱼种：{fishId}");

        if (!_litByScene.TryGetValue(sceneId, out HashSet<string>? lit))
        {
            lit = new HashSet<string>();
            _litByScene[sceneId] = lit;
        }

        bool isNew = lit.Add(fishId);
        if (isNew)
            _duplicates[(sceneId, zone)] = 0;
        else
            _duplicates[(sceneId, zone)] = Math.Min(FishingRules.DuplicateLimit, DuplicateCount(sceneId, zone) + 1);
        return isNew;
    }

    /// <summary>读档恢复：只点亮图鉴格，不改变重复计数（配合 RestoreDuplicateCount 使用）。</summary>
    public void MarkLit(string sceneId, string fishId)
    {
        SceneCatalog scene = _catalog.GetScene(sceneId);
        if (!scene.Slots.Any(slot => slot.FishId == fishId))
            throw new InvalidOperationException($"场景 {sceneId} 中没有鱼种：{fishId}");
        if (!_litByScene.TryGetValue(sceneId, out HashSet<string>? lit))
        {
            lit = new HashSet<string>();
            _litByScene[sceneId] = lit;
        }
        lit.Add(fishId);
    }

    /// <summary>读档恢复指定场景+力度段的连续重复计数。</summary>
    public void RestoreDuplicateCount(string sceneId, FishZone zone, int count)
    {
        _catalog.GetScene(sceneId);
        _duplicates[(sceneId, zone)] = Math.Clamp(count, 0, FishingRules.DuplicateLimit);
    }

    /// <summary>保底和环境筛选优先，专用饵无法改变结果时不消耗。</summary>
    private static string ApplyBait(List<(FishSpecies Species, int Weight)> pool, string bait)
    {
        if (string.IsNullOrEmpty(bait))
            return "";
        bool universal = bait == Tackle.Universal;
        if (!universal && (pool.Count < 2 || !pool.Exists(c => c.Species.Id == bait && Tackle.Supports(c.Species))))
            return "";

        // 总权重过大时保留原抽取，避免倍增后超出随机数范围。
        int multiplier = universal ? 2 : 3;
        if (pool.Sum(c => (long)c.Weight) > int.MaxValue / multiplier)
            return "";
        for (int index = 0; index < pool.Count; index++)
        {
            var (fish, weight) = pool[index];
            if (universal ? !fish.IsDirect : fish.Id == bait)
                pool[index] = (fish, weight * multiplier);
        }
        return bait;
    }

    private bool TryBuildPool(
        string sceneId,
        FishZone zone,
        FishingCondition condition,
        out List<(FishSpecies Species, int Weight)> candidates,
        out bool guaranteed,
        out string? guaranteeHint,
        out PickResult? failure)
    {
        candidates = new List<(FishSpecies, int)>();
        guaranteed = false;
        guaranteeHint = null;
        failure = null;

        if (!_catalog.TryGetScene(sceneId, out SceneCatalog scene))
        {
            failure = new PickResult(PickStatus.ConfigError, null, zone, false, $"场景不存在：{sceneId}");
            return false;
        }

        IReadOnlySet<string> caught = LocalCaught(sceneId);
        long totalWeight = 0;
        foreach (SceneSlot slot in scene.SlotsFor(zone))
        {
            // 不能跳过坏条目重分配概率，累计值还必须能传给 Random.Next。
            if (slot.Weight <= 0 || (totalWeight += slot.Weight) > int.MaxValue)
            {
                failure = new PickResult(PickStatus.ConfigError, null, zone, false,
                    $"场景 {sceneId} 的鱼种 {slot.FishId} 权重无效或总和过大：{slot.Weight}");
                return false;
            }
            if (!_catalog.TryGetSpecies(slot.FishId, out FishSpecies species))
            {
                failure = new PickResult(PickStatus.ConfigError, null, zone, false,
                    $"场景 {sceneId} 引用了不存在的鱼种：{slot.FishId}");
                return false;
            }
            if (FishAvailability.Check(species, condition, caught).IsAvailable)
                candidates.Add((species, slot.Weight));
        }

        if (candidates.Count == 0)
        {
            failure = new PickResult(PickStatus.NoCandidate, null, zone, false, "当前条件下没有可钓的鱼，请换个力度");
            return false;
        }

        if (DuplicateCount(sceneId, zone) >= FishingRules.DuplicateLimit)
        {
            var newCandidates = new List<(FishSpecies Species, int Weight)>();
            foreach ((FishSpecies species, int weight) in candidates)
            {
                if (!caught.Contains(species.Id))
                    newCandidates.Add((species, weight));
            }
            if (newCandidates.Count > 0)
            {
                candidates = newCandidates;
                guaranteed = true;
            }
            else
            {
                // 保底机会保留：提示本段尚未点亮鱼种的下一可钓条件（时段/天气/前置）。
                guaranteeHint = BuildGuaranteeHint(scene, zone, condition, caught);
            }
        }
        return true;
    }

    /// <summary>保底机会已就绪但本段没有可钓新鱼时，列出未收集鱼的完整可钓条件（鱼名 · 天气 时段）。</summary>
    private string? BuildGuaranteeHint(SceneCatalog scene, FishZone zone, FishingCondition condition, IReadOnlySet<string> caught)
    {
        var hints = new List<string>();
        foreach (SceneSlot slot in scene.SlotsFor(zone))
        {
            if (caught.Contains(slot.FishId) || !_catalog.TryGetSpecies(slot.FishId, out FishSpecies species))
                continue;
            AvailabilityCheck check = FishAvailability.Check(species, condition, caught);
            if (check.IsAvailable)
                continue;
            var parts = new List<string> { species.DisplayName };
            if (!check.PrerequisiteMet)
            {
                string parent = _catalog.TryGetSpecies(species.RequiresCatch, out FishSpecies parentSpecies)
                    ? parentSpecies.DisplayName
                    : species.RequiresCatch;
                parts.Add($"需先钓到{parent}");
            }
            var availability = new List<string>();
            if (condition.UseWeather && species.Weather != FishingWeather.Any)
                availability.Add(species.Weather == FishingWeather.Rain ? "雨天" : "晴天");
            if (condition.UseTime && species.Windows.Count > 0)
                availability.Add(string.Join("、", species.Windows.Select(FishAvailability.FormatWindow)));
            if (availability.Count > 0)
                parts.Add(string.Join(" ", availability));
            string hint = string.Join(" · ", parts);
            if (!hints.Contains(hint))
                hints.Add(hint);
            if (hints.Count >= 2)
                break;
        }
        return hints.Count > 0 ? string.Join("，", hints) : null;
    }

    private static PickResult Select(FishZone zone, List<(FishSpecies Species, int Weight)> candidates, bool guaranteed, int roll, string? guaranteeHint)
    {
        int remaining = roll;
        foreach ((FishSpecies species, int weight) in candidates)
        {
            if (remaining < weight)
                return new PickResult(PickStatus.Ok, species, zone, guaranteed, null, guaranteeHint);
            remaining -= weight;
        }
        throw new InvalidOperationException("权重抽取越界");
    }
}
