using System.Collections.Generic;

namespace FinTale.Inventory;

/// <summary>鱼篓面板的显示排序方式（只影响展示，不改动库存本身顺序）。</summary>
public enum InventorySortMode
{
    /// <summary>默认：按鱼种分组、同鱼种品质从高到低（库存服务自身的顺序）。</summary>
    Default,
    /// <summary>单价从高到低。</summary>
    UnitPriceDesc,
    /// <summary>数量从多到少。</summary>
    CountDesc,
    /// <summary>总价从高到低。</summary>
    TotalValueDesc,
}

/// <summary>鱼篓面板的显示筛选方式。</summary>
public enum InventoryFilterMode
{
    All,
    Normal,
    Silver,
    Gold,
    Iridium,
    Unlocked,
}

/// <summary>鱼篓面板的排序/筛选查询：纯 C#、不依赖 Godot，便于自动测试。</summary>
public static class InventoryQuery
{
    public static readonly string[] SortNames = { "默认", "单价", "数量", "总价" };

    public static readonly string[] FilterNames =
    {
        "全部", ItemQuality.Normal, ItemQuality.Silver, ItemQuality.Gold, ItemQuality.Iridium, "未锁定",
    };

    public static InventorySortMode NextSort(InventorySortMode mode) =>
        (InventorySortMode)(((int)mode + 1) % SortNames.Length);

    public static InventoryFilterMode NextFilter(InventoryFilterMode mode) =>
        (InventoryFilterMode)(((int)mode + 1) % FilterNames.Length);

    public static string SortName(InventorySortMode mode) => SortNames[(int)mode];

    public static string FilterName(InventoryFilterMode mode) => FilterNames[(int)mode];

    public static bool Matches(InventoryItem item, InventoryFilterMode filter) => filter switch
    {
        InventoryFilterMode.Normal => item.Quality == ItemQuality.Normal,
        InventoryFilterMode.Silver => item.Quality == ItemQuality.Silver,
        InventoryFilterMode.Gold => item.Quality == ItemQuality.Gold,
        InventoryFilterMode.Iridium => item.Quality == ItemQuality.Iridium,
        InventoryFilterMode.Unlocked => !item.Locked,
        _ => true,
    };

    /// <summary>按筛选条件过滤并按排序方式返回新列表；并列时保持库存原顺序（稳定排序）。</summary>
    public static List<InventoryItem> Apply(
        IReadOnlyList<InventoryItem> items, InventorySortMode sort, InventoryFilterMode filter)
    {
        var indexed = new List<(InventoryItem Item, int Index)>();
        for (int i = 0; i < items.Count; i++)
        {
            if (Matches(items[i], filter))
                indexed.Add((items[i], i));
        }

        if (sort != InventorySortMode.Default)
            indexed.Sort((a, b) =>
            {
                int result = Compare(a.Item, b.Item, sort);
                return result != 0 ? result : a.Index.CompareTo(b.Index);
            });

        var result = new List<InventoryItem>(indexed.Count);
        foreach ((InventoryItem item, _) in indexed)
            result.Add(item);
        return result;
    }

    private static int Compare(InventoryItem a, InventoryItem b, InventorySortMode sort) => sort switch
    {
        InventorySortMode.UnitPriceDesc => b.UnitPrice.CompareTo(a.UnitPrice),
        InventorySortMode.CountDesc => b.Count.CompareTo(a.Count),
        InventorySortMode.TotalValueDesc => b.TotalValue.CompareTo(a.TotalValue),
        _ => 0,
    };
}
