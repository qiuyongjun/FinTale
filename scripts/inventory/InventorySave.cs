using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using FinTale.Collection;
using FinTale.Fishing;

namespace FinTale.Inventory;

/// <summary>本地 JSON 存档的数据结构（带版本号，便于以后迁移）。v2 起包含金币与锁定，v3 起包含图鉴数据，v4 起保存鱼竿，v5 起保存鱼饵与浮漂。</summary>
public sealed class InventorySaveData
{
    public int Version { get; set; } = InventorySave.CurrentVersion;
    public int Gold { get; set; }
    public TackleData Gear { get; init; } = new();
    public string Rod { get; set; } = FishingRods.Default;
    public List<InventoryItem> Items { get; set; } = new();
    public CompendiumSaveData Compendium { get; set; } = new();
}

/// <summary>读档结果状态：用于区分“没有存档”和“读取失败”，避免把读不出来的存档当成空鱼篓覆盖。</summary>
public enum InventoryLoadStatus
{
    /// <summary>文件不存在：没有存档，按空鱼篓开始。</summary>
    Missing,
    /// <summary>读取并解析成功，所有字段与条目均有效。</summary>
    Ok,
    /// <summary>
    /// 存档结构有效，但含非法条目或越界数值：已忽略异常条目并把越界金币夹取到合法范围。
    /// 原文件需先备份后才允许覆盖（由 <see cref="InventoryStore"/> 处理）。
    /// </summary>
    Recovered,
    /// <summary>文件存在但内容损坏（非法 JSON、缺少必要字段、字段类型错误等）。</summary>
    Corrupt,
    /// <summary>读取时发生 I/O 或权限错误：文件可能完好，只是本次读不到。</summary>
    ReadFailed,
    /// <summary>存档版本高于当前程序支持的版本。</summary>
    VersionTooNew,
}

/// <summary>一次读档的完整结果；仅 <see cref="InventoryLoadStatus.Ok"/> / <see cref="InventoryLoadStatus.Recovered"/> 时 Items / Gold 有效。</summary>
public sealed class InventoryLoadResult
{
    public InventoryLoadStatus Status { get; init; }
    public List<InventoryItem> Items { get; init; } = new();
    public int Gold { get; init; }
    public TackleData Gear { get; init; } = new();
    public string Rod { get; init; } = FishingRods.Default;
    public string? Error { get; init; }
    public int Version { get; init; }

    /// <summary>读取时因非法（空 Id、数量/单价越界、合并后超过堆叠上限等）被忽略的条目数量。</summary>
    public int DroppedItemCount { get; init; }

    /// <summary>v3 图鉴段中因结构或取值非法被忽略的条目数量。</summary>
    public int DroppedCompendiumEntryCount { get; init; }

    /// <summary>v3 图鉴数据；v1/v2 旧档为空图鉴（由上层按河流清单迁移）。</summary>
    public CompendiumSaveData Compendium { get; init; } = new();

    /// <summary>金币为负或超过 <see cref="InventoryLimits.MaxGold"/> 时被夹取到合法范围。</summary>
    public bool GoldAdjusted { get; init; }

    /// <summary>原存档内容与内存状态不完全一致（损坏或已丢弃/修正异常内容），覆盖前必须先备份原文件。</summary>
    public bool NeedsBackup => Status is InventoryLoadStatus.Corrupt or InventoryLoadStatus.Recovered;
}

/// <summary>
/// 鱼篓本地 JSON 存档：读取、严格校验、损坏/异常备份与原子写入。纯 C#，存档路径由调用方传入
/// （游戏内为 user://inventory.json，即 %APPDATA%\FinTale\inventory.json）。
/// 是否允许覆盖原文件由 <see cref="InventoryStore"/> 根据读取结果决定。
/// </summary>
public static class InventorySave
{
    /// <summary>v1：仅物品列表；v2：新增金币与每格锁定；v3：新增图鉴纪录、分区重复计数、解锁场景与上次场景；v4：新增鱼竿；v5：新增鱼饵与浮漂；v6：新增锦鲤漂。</summary>
    public const int CurrentVersion = 6;

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>
    /// 只读读取存档，不修改任何文件。只有文件确实不存在（<see cref="FileNotFoundException"/> /
    /// <see cref="DirectoryNotFoundException"/>）才返回 Missing；结构损坏（非法 JSON、缺少 version/items/gold 等必要字段、
    /// 字段类型错误）返回 Corrupt；I/O 或权限错误（含 <see cref="File.Exists"/> 会静默返回 false 的路径不可读、
    /// 同名目录占用等）返回 ReadFailed；版本过高返回 VersionTooNew；含非法条目或越界金币时返回 Recovered 并给出可用部分；
    /// 全部有效返回 Ok。不能先调用 <see cref="File.Exists"/> 再判断缺失，否则无读取权限时会被误判为“没有存档”。
    /// </summary>
    public static InventoryLoadResult Load(string path)
    {
        string json;
        try
        {
            json = File.ReadAllText(path);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return new InventoryLoadResult { Status = InventoryLoadStatus.Missing };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return new InventoryLoadResult { Status = InventoryLoadStatus.ReadFailed, Error = ex.Message };
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException ex)
        {
            return Corrupt($"存档不是合法 JSON：{ex.Message}");
        }

        using (document)
        {
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return Corrupt("存档根节点不是 JSON 对象");

            if (!TryGetProperty(root, "version", out JsonElement versionElement)
                || versionElement.ValueKind != JsonValueKind.Number
                || !versionElement.TryGetInt32(out int version)
                || version < 1)
                return Corrupt("存档缺少有效的 version 字段");

            if (version > CurrentVersion)
            {
                return new InventoryLoadResult
                {
                    Status = InventoryLoadStatus.VersionTooNew,
                    Version = version,
                    Error = $"存档版本 {version} 高于当前支持的版本 {CurrentVersion}",
                };
            }

            if (!TryGetProperty(root, "items", out JsonElement itemsElement)
                || itemsElement.ValueKind != JsonValueKind.Array)
                return Corrupt("存档缺少有效的 items 列表");

            // v1 没有金币字段（按 0 处理）；v2 起 gold 为必要字段，缺失或为 null 都视为结构损坏。
            bool hasGold = TryGetProperty(root, "gold", out JsonElement goldElement);
            long rawGold = 0;
            if (hasGold)
            {
                if (goldElement.ValueKind != JsonValueKind.Number || !goldElement.TryGetInt64(out rawGold))
                    return Corrupt("存档 gold 字段不是有效整数");
            }
            else if (version >= 2)
            {
                return Corrupt("v2 存档缺少 gold 字段");
            }

            bool goldAdjusted = rawGold < 0 || rawGold > InventoryLimits.MaxGold;
            int gold = rawGold < 0 ? 0 : rawGold > InventoryLimits.MaxGold ? InventoryLimits.MaxGold : (int)rawGold;

            string rod = FishingRods.Default;
            bool rodAdjusted = false;
            if (version >= 4)
            {
                // 单个装备字段损坏时保留金币、鱼篓和图鉴，并沿用异常存档备份流程。
                if (TryGetProperty(root, "rod", out var elementRod)
                    && elementRod.ValueKind == JsonValueKind.String
                    && FishingRods.Find(elementRod.GetString()) is { } tier)
                    rod = tier.Id;
                else
                    rodAdjusted = true;
            }

            TackleData gear = ReadGear(root, version, out bool gearAdjusted);

            var items = new List<InventoryItem>();
            var indexByKey = new Dictionary<(string Category, string ItemId, string Quality), int>();
            int dropped = 0;
            foreach (JsonElement element in itemsElement.EnumerateArray())
            {
                if (element.ValueKind != JsonValueKind.Object)
                {
                    dropped++;
                    continue;
                }

                InventoryItem? item;
                try
                {
                    item = element.Deserialize<InventoryItem>(Options);
                }
                catch (JsonException)
                {
                    // 条目字段类型错误（如 count 为字符串或超出 int 范围）：按异常条目丢弃，保留其余可用条目。
                    dropped++;
                    continue;
                }

                if (item == null)
                {
                    dropped++;
                    continue;
                }

                item.Category = string.IsNullOrWhiteSpace(item.Category) ? ItemCategories.Fish : item.Category;
                item.ItemId = item.ItemId?.Trim() ?? "";
                item.DisplayName = item.DisplayName ?? "";
                item.Description = item.Description ?? "";
                item.SpritePath = item.SpritePath ?? "";
                item.Quality = string.IsNullOrWhiteSpace(item.Quality) ? ItemQuality.Normal : item.Quality;

                if (!InventoryItem.IsValidForStorage(item))
                {
                    dropped++;
                    continue;
                }

                var key = (item.Category, item.ItemId, item.Quality);
                if (indexByKey.TryGetValue(key, out int existingIndex))
                {
                    InventoryItem existing = items[existingIndex];
                    // 重复格合并时同样不能超过堆叠上限：合并后会越界的条目丢弃并标记异常。
                    if (existing.Count > InventoryLimits.MaxStackCount - item.Count)
                    {
                        dropped++;
                        continue;
                    }
                    existing.Count += item.Count;
                    existing.Locked |= item.Locked;
                }
                else
                {
                    indexByKey[key] = items.Count;
                    items.Add(item);
                }
            }

            var compendium = new CompendiumSaveData();
            int droppedCompendium = 0;
            if (version >= 3)
            {
                if (!TryGetProperty(root, "compendium", out JsonElement compendiumElement)
                    || compendiumElement.ValueKind != JsonValueKind.Object)
                    return Corrupt("v3 存档缺少有效的 compendium 字段");

                if (!TryGetProperty(compendiumElement, "records", out JsonElement recordsElement)
                    || recordsElement.ValueKind != JsonValueKind.Array)
                    return Corrupt("v3 存档 compendium 缺少有效的 records 列表");
                foreach (JsonElement element in recordsElement.EnumerateArray())
                {
                    if (element.ValueKind != JsonValueKind.Object)
                    {
                        droppedCompendium++;
                        continue;
                    }
                    CompendiumRecordData? record;
                    try
                    {
                        record = element.Deserialize<CompendiumRecordData>(Options);
                    }
                    catch (JsonException)
                    {
                        droppedCompendium++;
                        continue;
                    }
                    if (record == null)
                    {
                        droppedCompendium++;
                        continue;
                    }
                    record.SceneId = record.SceneId?.Trim() ?? "";
                    record.FishId = record.FishId?.Trim() ?? "";
                    record.BestQuality = record.BestQuality ?? "";
                    if (record.SceneId.Length == 0 || record.FishId.Length == 0 || record.Count <= 0
                        || record.MaxLengthCm < 0 || !ItemQuality.Names.Contains(record.BestQuality))
                    {
                        droppedCompendium++;
                        continue;
                    }
                    compendium.Records.Add(record);
                }

                if (!TryGetProperty(compendiumElement, "duplicates", out JsonElement duplicatesElement)
                    || duplicatesElement.ValueKind != JsonValueKind.Array)
                    return Corrupt("v3 存档 compendium 缺少有效的 duplicates 列表");
                foreach (JsonElement element in duplicatesElement.EnumerateArray())
                {
                    if (element.ValueKind != JsonValueKind.Object)
                    {
                        droppedCompendium++;
                        continue;
                    }
                    CompendiumDuplicateData? duplicate;
                    try
                    {
                        duplicate = element.Deserialize<CompendiumDuplicateData>(Options);
                    }
                    catch (JsonException)
                    {
                        droppedCompendium++;
                        continue;
                    }
                    if (duplicate == null)
                    {
                        droppedCompendium++;
                        continue;
                    }
                    duplicate.SceneId = duplicate.SceneId?.Trim() ?? "";
                    duplicate.Zone = duplicate.Zone?.Trim() ?? "";
                    if (duplicate.SceneId.Length == 0
                        || duplicate.Zone is not ("near" or "middle" or "far")
                        || duplicate.Count < 0 || duplicate.Count > FishingRules.DuplicateLimit)
                    {
                        droppedCompendium++;
                        continue;
                    }
                    compendium.Duplicates.Add(duplicate);
                }

                if (!TryGetProperty(compendiumElement, "unlockedScenes", out JsonElement unlockedElement)
                    || unlockedElement.ValueKind != JsonValueKind.Array)
                    return Corrupt("v3 存档 compendium 缺少有效的 unlockedScenes 列表");
                foreach (JsonElement element in unlockedElement.EnumerateArray())
                {
                    string sceneId = element.ValueKind == JsonValueKind.String
                        ? element.GetString()?.Trim() ?? ""
                        : "";
                    if (sceneId.Length == 0)
                    {
                        droppedCompendium++;
                        continue;
                    }
                    compendium.UnlockedScenes.Add(sceneId);
                }

                if (!TryGetProperty(compendiumElement, "lastScene", out JsonElement lastSceneElement)
                    || lastSceneElement.ValueKind != JsonValueKind.String)
                    return Corrupt("v3 存档 compendium 缺少有效的 lastScene 字段");
                compendium.LastScene = lastSceneElement.GetString()?.Trim() ?? "";
            }

            if (dropped > 0 || gearAdjusted || rodAdjusted || goldAdjusted || droppedCompendium > 0)
            {
                var reasons = new List<string>();
                if (dropped > 0)
                    reasons.Add($"已忽略 {dropped} 个异常条目");
                if (droppedCompendium > 0)
                    reasons.Add($"已忽略 {droppedCompendium} 个异常图鉴条目");
                if (gearAdjusted)
                    reasons.Add("鱼饵或浮漂数据异常，已保留有效渔具");
                if (rodAdjusted)
                    reasons.Add("鱼竿数据无效，已恢复竹鱼竿");
                if (goldAdjusted)
                    reasons.Add($"金币已调整到 0~{InventoryLimits.MaxGold} 范围内");
                return new InventoryLoadResult
                {
                    Status = InventoryLoadStatus.Recovered,
                    Items = items,
                    Gold = gold,
                    Rod = rod, Gear = gear,
                    Version = version,
                    DroppedItemCount = dropped,
                    DroppedCompendiumEntryCount = droppedCompendium,
                    GoldAdjusted = goldAdjusted,
                    Compendium = compendium,
                    Error = string.Join("；", reasons),
                };
            }

            return new InventoryLoadResult
            {
                Status = InventoryLoadStatus.Ok,
                Items = items,
                Gold = gold,
                Rod = rod, Gear = gear,
                Version = version,
                Compendium = compendium,
            };
        }
    }

    private static InventoryLoadResult Corrupt(string message) =>
        new() { Status = InventoryLoadStatus.Corrupt, Error = message };

    /// <summary>分项恢复渔具，单种鱼饵损坏不影响其他库存和浮漂。</summary>
    private static TackleData ReadGear(JsonElement root, int version, out bool adjusted)
    {
        var gear = new TackleData();
        adjusted = false;
        if (version < 5)
            return gear;
        if (!TryGetProperty(root, "gear", out var data) || data.ValueKind != JsonValueKind.Object)
        {
            adjusted = true;
            return gear;
        }

        // v5 只有三档，原来的第 2 档星辉漂在 v6 改为第 3 档。
        int levels = version == 5 ? 3 : Tackle.Floats.Count;
        if (TryGetProperty(data, "floatLevel", out var value) && value.ValueKind == JsonValueKind.Number
            && value.TryGetInt32(out int level) && level >= 0 && level < levels)
            gear.FloatLevel = version == 5 && level == 2 ? 3 : level;
        else
            adjusted = true;

        if (TryGetProperty(data, "stock", out var stock) && stock.ValueKind == JsonValueKind.Object)
        {
            foreach (var item in stock.EnumerateObject())
            {
                if (string.IsNullOrWhiteSpace(item.Name) || item.Value.ValueKind != JsonValueKind.Number
                    || !item.Value.TryGetInt32(out int count) || count is <= 0 or > Tackle.MaxStock
                    || !gear.Stock.TryAdd(item.Name, count))
                    adjusted = true;
            }
        }
        else
            adjusted = true;

        if (TryGetProperty(data, "active", out var active) && active.ValueKind == JsonValueKind.String
            && active.GetString() is string id && (id == "" || gear.Stock.ContainsKey(id)))
            gear.Active = id;
        else
            adjusted = true;
        return gear;
    }

    /// <summary>大小写不敏感地查找属性（与反序列化选项 PropertyNameCaseInsensitive 保持一致）。</summary>
    private static bool TryGetProperty(JsonElement obj, string name, out JsonElement value)
    {
        foreach (JsonProperty property in obj.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                value = property.Value;
                return true;
            }
        }
        value = default;
        return false;
    }

    /// <summary>
    /// 把读不出来或含异常内容的存档原样复制为同目录备份（文件名形如 inventory.json.corrupt-20261222-102404.bak，
    /// 异常条目恢复时 tag 为 recovered）。原文件保留在原处直到新存档成功写入；备份已存在时追加序号，不覆盖旧备份。
    /// </summary>
    public static bool TryBackup(string path, out string? backupPath, out string? error, string tag = "corrupt")
    {
        backupPath = null;
        error = null;
        if (!File.Exists(path))
        {
            error = "存档文件不存在";
            return false;
        }

        try
        {
            string dir = Path.GetDirectoryName(path) ?? "";
            string name = Path.GetFileName(path);
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            string candidate = Path.Combine(dir, $"{name}.{tag}-{stamp}.bak");
            int suffix = 1;
            while (File.Exists(candidate))
                candidate = Path.Combine(dir, $"{name}.{tag}-{stamp}-{suffix++}.bak");

            File.Copy(path, candidate, overwrite: false);
            backupPath = candidate;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            error = ex.Message;
            return false;
        }
    }

    /// <summary>
    /// 先校验金币与物品是否在统一上限内，再写临时文件并替换目标文件；任何校验或写入失败都返回 false 并给出 error，
    /// 不触碰原存档，也不影响内存中的库存。
    /// </summary>
    public static bool Save(string path, IEnumerable<InventoryItem> items, int gold, out string? error,
        CompendiumSaveData? compendium = null, string rod = FishingRods.Default, TackleData? gear = null)
    {
        error = null;
        if (gear is { Valid: false })
        {
            error = "鱼饵或浮漂无效";
            return false;
        }
        if (FishingRods.Find(rod) == null)
        {
            error = "鱼竿无效";
            return false;
        }
        if (gold < 0 || gold > InventoryLimits.MaxGold)
        {
            error = $"金币 {gold} 超出允许范围 0~{InventoryLimits.MaxGold}";
            return false;
        }
        if (items == null)
        {
            error = "库存物品列表为空";
            return false;
        }
        if (!ValidateCompendium(compendium, out error))
            return false;

        var copy = new List<InventoryItem>();
        var mergedCounts = new Dictionary<(string Category, string ItemId, string Quality), int>();
        foreach (InventoryItem? item in items)
        {
            if (!InventoryItem.IsValidForStorage(item))
            {
                error = "存在无效的库存物品（ItemId 为空，或数量/单价超出允许范围）";
                return false;
            }

            var key = (item!.Category, item.ItemId, item.Quality);
            mergedCounts.TryGetValue(key, out int existing);
            int total = existing + item.Count;
            if (total > InventoryLimits.MaxStackCount)
            {
                error = $"物品 {item.ItemId}（{item.Quality}）合并后数量 {total} 超过上限 {InventoryLimits.MaxStackCount}";
                return false;
            }
            mergedCounts[key] = total;
            copy.Add(item);
        }

        // 每个进程用各自的临时文件，避免（即便绕过单实例限制）多个进程同时保存时争用同一个 .tmp
        string temp = path + "." + Environment.ProcessId + ".tmp";
        try
        {
            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            var data = new InventorySaveData
            {
                Version = CurrentVersion,
                Gold = gold,
                Rod = rod, Gear = gear ?? new(),
                Items = copy,
                Compendium = compendium ?? new CompendiumSaveData(),
            };
            string json = JsonSerializer.Serialize(data, Options);
            // 先把临时文件刷到磁盘再替换原存档，避免断电时留下零长度或未落盘的新文件。
            byte[] payload = System.Text.Encoding.UTF8.GetBytes(json);
            using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                stream.Write(payload, 0, payload.Length);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temp, path, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            error = ex.Message;
            try
            {
                if (File.Exists(temp))
                    File.Delete(temp);
            }
            catch (Exception cleanupEx) when (cleanupEx is IOException or UnauthorizedAccessException)
            {
            }
            return false;
        }
    }

    private static bool ValidateCompendium(CompendiumSaveData? data, out string? error)
    {
        error = null;
        if (data == null)
            return true;
        if (data.Records == null || data.Duplicates == null || data.UnlockedScenes == null)
        {
            error = "图鉴数据结构不完整";
            return false;
        }
        foreach (CompendiumRecordData? record in data.Records)
        {
            if (record == null || string.IsNullOrWhiteSpace(record.SceneId) || string.IsNullOrWhiteSpace(record.FishId)
                || record.Count <= 0 || record.MaxLengthCm < 0
                || record.BestQuality == null || !ItemQuality.Names.Contains(record.BestQuality))
            {
                error = "存在无效的图鉴纪录条目";
                return false;
            }
        }
        foreach (CompendiumDuplicateData? duplicate in data.Duplicates)
        {
            if (duplicate == null || string.IsNullOrWhiteSpace(duplicate.SceneId)
                || duplicate.Zone is not ("near" or "middle" or "far")
                || duplicate.Count < 0 || duplicate.Count > FishingRules.DuplicateLimit)
            {
                error = "存在无效的保底计数条目";
                return false;
            }
        }
        foreach (string sceneId in data.UnlockedScenes)
        {
            if (string.IsNullOrWhiteSpace(sceneId))
            {
                error = "解锁场景列表存在空条目";
                return false;
            }
        }
        return true;
    }
}
