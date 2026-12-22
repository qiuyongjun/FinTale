using System.Text.Json.Serialization;
using FinTale.Fishing;

namespace FinTale.Inventory;

/// <summary>库存物品分类；鱼篓当前只有鱼，以后鱼饵、鱼竿、宝箱等物品沿用同一分类字段。</summary>
public static class ItemCategories
{
    public const string Fish = "fish";
}

/// <summary>
/// 库存数量与金额的统一上限：入库、合并、出售、存档写入与读档校验共用同一组边界，
/// 避免 int 溢出或异常存档数值进入系统。单格价值与累计金额用 long 计算。
/// </summary>
public static class InventoryLimits
{
    /// <summary>单格堆叠数量上限。</summary>
    public const int MaxStackCount = 999_999;

    /// <summary>单件物品单价上限。</summary>
    public const int MaxUnitPrice = 999_999;

    /// <summary>持有金币上限（小于 int.MaxValue，为累加检查留出余量）。</summary>
    public const int MaxGold = 999_999_999;
}

/// <summary>
/// 一格库存物品。相同分类 + 物品 Id + 品质会堆叠到同一格（Count 累加）。
/// 纯数据、不依赖 Godot，可直接序列化到本地 JSON 存档。
/// </summary>
public sealed class InventoryItem
{
    public string Category { get; set; } = ItemCategories.Fish;
    public string ItemId { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string Description { get; set; } = "";
    public string SpritePath { get; set; } = "";
    public string Quality { get; set; } = ItemQuality.Normal;
    public int UnitPrice { get; set; }
    public int Count { get; set; }
    /// <summary>收藏锁定：整格不可出售、一键出售跳过（锁定按格子生效）。</summary>
    public bool Locked { get; set; }

    [JsonIgnore]
    public int QualityRank => ItemQuality.RankOf(Quality);

    [JsonIgnore]
    public long TotalValue => (long)UnitPrice * Count;

    /// <summary>是否为可入库/可存档的物品：ItemId 非空，数量与单价均在统一上限内。</summary>
    public static bool IsValidForStorage(InventoryItem? item) => item != null
        && !string.IsNullOrWhiteSpace(item.ItemId)
        && item.Count > 0 && item.Count <= InventoryLimits.MaxStackCount
        && item.UnitPrice >= 0 && item.UnitPrice <= InventoryLimits.MaxUnitPrice;

    /// <summary>把一次成功渔获转成库存物品（数量 1，价格取渔获品质对应的单价）。</summary>
    public static InventoryItem FromCatch(FishCatch fish) => new()
    {
        Category = ItemCategories.Fish,
        ItemId = fish.Id,
        DisplayName = fish.Name,
        Description = fish.Description,
        SpritePath = fish.SpritePath,
        Quality = fish.Quality,
        UnitPrice = fish.Price,
        Count = 1,
    };

    public InventoryItem Clone() => new()
    {
        Category = Category,
        ItemId = ItemId,
        DisplayName = DisplayName,
        Description = Description,
        SpritePath = SpritePath,
        Quality = Quality,
        UnitPrice = UnitPrice,
        Count = Count,
        Locked = Locked,
    };
}

/// <summary>品质等级：普通 &lt; 银星 &lt; 金星 &lt; 铱星；空值或未知品质按普通处理。</summary>
public static class ItemQuality
{
    public const string Normal = "普通";
    public const string Silver = "银星";
    public const string Gold = "金星";
    public const string Iridium = "铱星";

    /// <summary>品质名称顺序与配置草案 rules.quality_names 生成的 FishingRules.QualityNames 共用同一份。</summary>
    public static readonly string[] Names = FishingRules.QualityNames;

    public static int RankOf(string? quality) => quality switch
    {
        Silver => 1,
        Gold => 2,
        Iridium => 3,
        _ => 0,
    };
}
