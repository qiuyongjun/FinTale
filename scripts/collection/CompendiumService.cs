using System;
using System.Collections.Generic;
using System.Linq;
using FinTale.Fishing;
using FinTale.Inventory;

namespace FinTale.Collection;

/// <summary>单场景图鉴进度：已发现格数、总格数与全铱星进度（「其他」类直收物不参与铱星目标）。</summary>
public readonly record struct SceneProgress(
    string SceneId,
    int Discovered,
    int Total,
    bool Completed,
    int IridiumCount,
    int IridiumTotal)
{
    public bool IridiumCompleted => IridiumTotal > 0 && IridiumCount >= IridiumTotal;
}

/// <summary>三场景合计进度：80 格总收集与 74 格铱星进度。</summary>
public readonly record struct CollectionProgress(
    int Discovered,
    int Total,
    int IridiumCount,
    int IridiumTotal)
{
    public bool AllCompleted => Total > 0 && Discovered >= Total;
}

/// <summary>一次成功钓获引起的图鉴变化，用于界面反馈与日志。</summary>
public sealed record CompendiumUpdate(
    bool NewDiscovery,
    bool NewRecord,
    int Count,
    int MaxLengthCm,
    string BestQuality,
    bool SceneCompleted,
    IReadOnlyList<string> NewlyUnlockedScenes,
    bool NewIridiumCompletion,
    bool AllScenesCompleted);

/// <summary>
/// 本地图鉴业务逻辑（纯 C#，不依赖 Godot）：
/// - 每场景每格独立保存累计条数、最大长度、最高品质与已读状态（午夜鲤鱼、鲤鱼、鲶鱼跨场景各占一格）；
/// - 集齐当前场景全部图鉴格后永久解锁下一站，已解锁场景之间不重复累计；
/// - 全铱星进度根据已有纪录计算，直收物不参与；
/// - 记录场景 + 力度段的连续重复保底计数，供抽鱼器恢复；
/// - 旧存档（v1/v2）迁移时只为河流补录鱼篓中已有渔获（按鱼种合并数量、取最高品质，长度待测量），首次进入河流。
/// </summary>
public sealed class CompendiumService
{
    private readonly FishCatalog _catalog;
    private readonly Dictionary<(string SceneId, string FishId), CompendiumRecordData> _records = new();
    private readonly Dictionary<(string SceneId, FishZone Zone), int> _duplicates = new();
    private readonly HashSet<string> _unlocked = new();

    public CompendiumService(FishCatalog catalog)
    {
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        ResetState();
    }

    public FishCatalog Catalog => _catalog;

    /// <summary>上次所在场景；缺失或无效时回到河流（初始场景）。</summary>
    public string LastScene { get; private set; } = "";

    public bool IsUnlocked(string sceneId) => _unlocked.Contains(sceneId);

    public IReadOnlyCollection<string> UnlockedScenes => _unlocked
        .OrderBy(SceneOrder)
        .ThenBy(id => id, StringComparer.Ordinal)
        .ToList();

    /// <summary>初始开放场景（前置场景为空的场景，河流）。</summary>
    public string InitialSceneId()
    {
        IReadOnlyList<SceneCatalog> scenes = OrderedScenes();
        SceneCatalog? initial = scenes.FirstOrDefault(scene => string.IsNullOrEmpty(scene.PrerequisiteScene));
        if (initial != null)
            return initial.Id;
        return _catalog.TryGetScene("river", out _) ? "river" : scenes[0].Id;
    }

    /// <summary>某个场景的进度（发现格数 / 总格数）与全铱星进度。</summary>
    public SceneProgress GetProgress(string sceneId)
    {
        SceneCatalog scene = _catalog.GetScene(sceneId);
        int total = 0;
        int discovered = 0;
        int iridiumTotal = 0;
        int iridiumCount = 0;
        foreach (string fishId in scene.Slots.Select(slot => slot.FishId).Distinct())
        {
            total++;
            bool canReachIridium = _catalog.TryGetSpecies(fishId, out FishSpecies? species)
                && species.QualityRule != QualityRules.NormalOnly;
            if (canReachIridium)
                iridiumTotal++;
            if (_records.TryGetValue((sceneId, fishId), out CompendiumRecordData? record))
            {
                discovered++;
                if (canReachIridium && record.BestQuality == ItemQuality.Iridium)
                    iridiumCount++;
            }
        }
        return new SceneProgress(
            sceneId,
            discovered,
            total,
            total > 0 && discovered >= total,
            iridiumCount,
            iridiumTotal);
    }

    /// <summary>三场景合计进度（总收集和铱星进度）。</summary>
    public CollectionProgress GetOverallProgress()
    {
        int discovered = 0;
        int total = 0;
        int iridiumCount = 0;
        int iridiumTotal = 0;
        foreach (SceneCatalog scene in _catalog.Scenes)
        {
            SceneProgress progress = GetProgress(scene.Id);
            discovered += progress.Discovered;
            total += progress.Total;
            iridiumCount += progress.IridiumCount;
            iridiumTotal += progress.IridiumTotal;
        }
        return new CollectionProgress(discovered, total, iridiumCount, iridiumTotal);
    }

    public bool IsDiscovered(string sceneId, string fishId) => _records.ContainsKey((sceneId, fishId));

    public CompendiumRecordData? GetRecord(string sceneId, string fishId) =>
        _records.TryGetValue((sceneId, fishId), out CompendiumRecordData? record) ? record : null;

    /// <summary>标记一格已读；未发现或本来就已读时返回 false。</summary>
    public bool MarkRead(string sceneId, string fishId)
    {
        if (!_records.TryGetValue((sceneId, fishId), out CompendiumRecordData? record) || record.Read)
            return false;
        record.Read = true;
        return true;
    }

    /// <summary>
    /// 成功钓获后更新本地图鉴格与解锁资格。首次发现会新建纪录并保持“未读”，
    /// 重复钓获累加数量并刷新最大长度/最高品质；仅首次集齐某场景时解锁下一站。
    /// </summary>
    public CompendiumUpdate RecordCatch(string sceneId, string fishId, string quality, int lengthCm)
    {
        SceneCatalog scene = _catalog.GetScene(sceneId);
        if (!scene.Slots.Any(slot => slot.FishId == fishId))
            throw new InvalidOperationException($"场景 {sceneId} 的图鉴中没有鱼种：{fishId}");
        if (lengthCm < 0)
            throw new ArgumentOutOfRangeException(nameof(lengthCm), lengthCm, "鱼的长度不能为负");

        string normalizedQuality = NormalizeQuality(quality);
        var key = (sceneId, fishId);
        SceneProgress before = GetProgress(sceneId);
        bool newDiscovery = !_records.TryGetValue(key, out CompendiumRecordData? record);
        bool improved = false;
        if (newDiscovery)
        {
            record = new CompendiumRecordData
            {
                SceneId = sceneId,
                FishId = fishId,
                Count = 1,
                MaxLengthCm = lengthCm,
                BestQuality = normalizedQuality,
                Read = false,
            };
            _records[key] = record;
        }
        else
        {
            record!.Count = SaturatingAdd(record.Count, 1);
            if (lengthCm > record.MaxLengthCm)
            {
                record.MaxLengthCm = lengthCm;
                improved = true;
            }
            if (ItemQuality.RankOf(normalizedQuality) > ItemQuality.RankOf(record.BestQuality))
            {
                record.BestQuality = normalizedQuality;
                improved = true;
            }
        }

        var newlyUnlocked = new List<string>();
        ReconcileUnlocks(newlyUnlocked);
        SceneProgress progress = GetProgress(sceneId);
        return new CompendiumUpdate(
            newDiscovery,
            improved,
            record!.Count,
            record.MaxLengthCm,
            record.BestQuality,
            progress.Completed,
            newlyUnlocked,
            !before.IridiumCompleted && progress.IridiumCompleted,
            newDiscovery && progress.Completed && GetOverallProgress().AllCompleted);
    }

    /// <summary>记录场景 + 力度段的连续重复计数（读档恢复或钓获后同步），夹取在 0–4。</summary>
    public void SetDuplicateCount(string sceneId, FishZone zone, int count)
    {
        _catalog.GetScene(sceneId);
        int clamped = Math.Clamp(count, 0, FishingRules.DuplicateLimit);
        if (clamped == 0)
            _duplicates.Remove((sceneId, zone));
        else
            _duplicates[(sceneId, zone)] = clamped;
    }

    public int GetDuplicateCount(string sceneId, FishZone zone) =>
        _duplicates.TryGetValue((sceneId, zone), out int count) ? count : 0;

    /// <summary>切换上次所在场景（要求场景存在且已解锁）。</summary>
    public bool TrySetLastScene(string sceneId)
    {
        if (!_catalog.TryGetScene(sceneId, out _) || !IsUnlocked(sceneId))
            return false;
        LastScene = sceneId;
        return true;
    }

    /// <summary>
    /// 用存档数据替换当前图鉴状态；无效或未知条目（含运行时鱼种清单中不存在的鱼种/场景）忽略并返回忽略数量。
    /// 读档后会补齐遗漏的解锁资格，不重复累计纪录；调用方在覆盖原存档前应先备份原文件（由 InventoryStore 处理）。
    /// </summary>
    public int LoadFrom(CompendiumSaveData? data)
    {
        ResetState();
        if (data == null)
            return 0;

        int skipped = 0;
        foreach (CompendiumRecordData entry in data.Records ?? new List<CompendiumRecordData>())
        {
            if (entry == null
                || !_catalog.TryGetScene(entry.SceneId, out SceneCatalog? scene)
                || !scene.Slots.Any(slot => slot.FishId == entry.FishId)
                || entry.Count <= 0
                || entry.MaxLengthCm < 0
                || !ItemQuality.Names.Contains(entry.BestQuality))
            {
                skipped++;
                continue;
            }

            string quality = NormalizeQuality(entry.BestQuality);
            var key = (entry.SceneId, entry.FishId);
            if (_records.TryGetValue(key, out CompendiumRecordData? existing))
            {
                existing.Count = SaturatingAdd(existing.Count, entry.Count);
                existing.MaxLengthCm = Math.Max(existing.MaxLengthCm, entry.MaxLengthCm);
                if (ItemQuality.RankOf(quality) > ItemQuality.RankOf(existing.BestQuality))
                    existing.BestQuality = quality;
                existing.Read |= entry.Read;
            }
            else
            {
                _records[key] = new CompendiumRecordData
                {
                    SceneId = entry.SceneId,
                    FishId = entry.FishId,
                    Count = entry.Count,
                    MaxLengthCm = entry.MaxLengthCm,
                    BestQuality = quality,
                    Read = entry.Read,
                };
            }
        }

        foreach (CompendiumDuplicateData duplicate in data.Duplicates ?? new List<CompendiumDuplicateData>())
        {
            if (duplicate == null
                || !_catalog.TryGetScene(duplicate.SceneId, out _)
                || !TryParseZone(duplicate.Zone, out FishZone zone)
                || duplicate.Count < 0 || duplicate.Count > FishingRules.DuplicateLimit)
            {
                skipped++;
                continue;
            }
            if (duplicate.Count > 0)
            {
                var key = (duplicate.SceneId, zone);
                int existing = _duplicates.TryGetValue(key, out int count) ? count : 0;
                _duplicates[key] = Math.Min(FishingRules.DuplicateLimit, Math.Max(existing, duplicate.Count));
            }
        }

        foreach (string sceneId in data.UnlockedScenes ?? new List<string>())
        {
            if (string.IsNullOrWhiteSpace(sceneId) || !_catalog.TryGetScene(sceneId, out _))
            {
                skipped++;
                continue;
            }
            _unlocked.Add(sceneId);
        }

        ReconcileUnlocks(null);

        // 解锁资格补齐后再校验上次场景：已解锁场景恢复，未解锁场景保持初始场景。
        if (!string.IsNullOrEmpty(data.LastScene))
        {
            if (!_catalog.TryGetScene(data.LastScene, out _))
                skipped++;
            else if (_unlocked.Contains(data.LastScene))
                LastScene = data.LastScene;
        }
        return skipped;
    }

    /// <summary>
    /// 旧档（v1/v2）没有图鉴数据：只为河流补录鱼篓中符合河流清单的鱼，
    /// 按鱼种合并数量、取最高品质，长度记为 0（待测量），已读为 true；其他场景保持空白，首次进入河流。
    /// 返回补录的河流图鉴格数。
    /// </summary>
    public int MigrateFromLegacyInventory(IEnumerable<InventoryItem>? items)
    {
        ResetState();
        if (_catalog.TryGetScene("river", out SceneCatalog? river))
        {
            LastScene = "river";
            var riverFish = new HashSet<string>(river.Slots.Select(slot => slot.FishId));
            var merged = new Dictionary<string, (int Count, string BestQuality)>();
            foreach (InventoryItem? item in items ?? Array.Empty<InventoryItem>())
            {
                if (item == null || item.Count <= 0 || string.IsNullOrWhiteSpace(item.ItemId))
                    continue;
                if (!riverFish.Contains(item.ItemId))
                    continue;
                string quality = NormalizeQuality(item.Quality);
                if (merged.TryGetValue(item.ItemId, out (int Count, string BestQuality) existing))
                {
                    int count = SaturatingAdd(existing.Count, item.Count);
                    string best = ItemQuality.RankOf(quality) > ItemQuality.RankOf(existing.BestQuality)
                        ? quality
                        : existing.BestQuality;
                    merged[item.ItemId] = (count, best);
                }
                else
                {
                    merged[item.ItemId] = (item.Count, quality);
                }
            }

            foreach (KeyValuePair<string, (int Count, string BestQuality)> entry in merged)
            {
                _records[("river", entry.Key)] = new CompendiumRecordData
                {
                    SceneId = "river",
                    FishId = entry.Key,
                    Count = entry.Value.Count,
                    MaxLengthCm = 0,
                    BestQuality = entry.Value.BestQuality,
                    Read = true,
                };
            }
        }

        ReconcileUnlocks(null);
        return _records.Count;
    }

    /// <summary>导出当前状态（深拷贝、稳定排序）供存档 v3 写入。</summary>
    public CompendiumSaveData ExportSave() => new()
    {
        Records = _records.Values
            .OrderBy(record => SceneOrder(record.SceneId))
            .ThenBy(record => record.SceneId, StringComparer.Ordinal)
            .ThenBy(record => record.FishId, StringComparer.Ordinal)
            .Select(record => record.Clone())
            .ToList(),
        Duplicates = _duplicates
            .Where(pair => pair.Value > 0)
            .OrderBy(pair => SceneOrder(pair.Key.SceneId))
            .ThenBy(pair => pair.Key.SceneId, StringComparer.Ordinal)
            .ThenBy(pair => ZoneName(pair.Key.Zone), StringComparer.Ordinal)
            .Select(pair => new CompendiumDuplicateData
            {
                SceneId = pair.Key.SceneId,
                Zone = ZoneName(pair.Key.Zone),
                Count = pair.Value,
            })
            .ToList(),
        UnlockedScenes = _unlocked
            .OrderBy(SceneOrder)
            .ThenBy(id => id, StringComparer.Ordinal)
            .ToList(),
        LastScene = LastScene,
    };

    private void ResetState()
    {
        _records.Clear();
        _duplicates.Clear();
        _unlocked.Clear();
        foreach (SceneCatalog scene in _catalog.Scenes)
        {
            if (string.IsNullOrEmpty(scene.PrerequisiteScene))
                _unlocked.Add(scene.Id);
        }
        LastScene = InitialSceneId();
    }

    /// <summary>集齐当前场景全部图鉴格后解锁下一站；重复检查不会重复加入或累计。</summary>
    private void ReconcileUnlocks(List<string>? newlyUnlocked)
    {
        IReadOnlyList<SceneCatalog> scenes = OrderedScenes();
        bool changed = true;
        while (changed)
        {
            changed = false;
            foreach (SceneCatalog scene in scenes)
            {
                if (!_unlocked.Contains(scene.Id) || !GetProgress(scene.Id).Completed)
                    continue;
                foreach (SceneCatalog dependent in scenes)
                {
                    if (dependent.PrerequisiteScene != scene.Id || _unlocked.Contains(dependent.Id))
                        continue;
                    _unlocked.Add(dependent.Id);
                    newlyUnlocked?.Add(dependent.Id);
                    changed = true;
                }
            }
        }
    }

    /// <summary>钓场选择和解锁计算共用相同的旅行顺序。</summary>
    public IReadOnlyList<SceneCatalog> OrderedScenes() => _catalog.Scenes
        .OrderBy(scene => SceneOrder(scene.Id))
        .ThenBy(scene => scene.Id, StringComparer.Ordinal)
        .ToList();

    private static int SceneOrder(string sceneId) => sceneId switch
    {
        "river" => 0,
        "ocean" => 1,
        "underground" => 2,
        _ => 3,
    };

    private static string ZoneName(FishZone zone) => zone switch
    {
        FishZone.Near => "near",
        FishZone.Middle => "middle",
        _ => "far",
    };

    private static bool TryParseZone(string? zone, out FishZone result)
    {
        switch (zone)
        {
            case "near":
                result = FishZone.Near;
                return true;
            case "middle":
                result = FishZone.Middle;
                return true;
            case "far":
                result = FishZone.Far;
                return true;
            default:
                result = FishZone.Near;
                return false;
        }
    }

    private static string NormalizeQuality(string? quality) => ItemQuality.Names[ItemQuality.RankOf(quality)];

    private static int SaturatingAdd(int left, int right)
    {
        long sum = (long)left + right;
        return sum > int.MaxValue ? int.MaxValue : (int)sum;
    }
}
