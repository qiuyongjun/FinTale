using System;
using System.Linq;
using System.Collections.Generic;
using FinTale.Fishing;

namespace FinTale.Inventory;

public sealed class TackleData
{
    public int FloatLevel { get; set; }
    public string Active { get; set; } = "";
    public Dictionary<string, int> Stock { get; set; } = new();

    internal bool Valid => FloatLevel >= 0 && FloatLevel < Tackle.Floats.Count
        && Stock != null && Stock.All(p => !string.IsNullOrWhiteSpace(p.Key) && p.Value is > 0 and <= Tackle.MaxStock)
        && Active != null && (Active == "" || Stock.ContainsKey(Active));

    /// <summary>未购买的鱼饵按零库存显示。</summary>
    public int Count(string id) => Stock.GetValueOrDefault(id);
}

/// <summary>
/// 鱼篓库存：入库堆叠、排序、数量与价值统计、出售与金币、收藏锁定。纯 C#、不依赖 Godot。
/// 堆叠规则：相同分类 + 物品 Id + 品质合并，单格数量不超过 <see cref="InventoryLimits.MaxStackCount"/>，格子数不设上限。
/// 排列规则：按分类、物品 Id 分组，同种物品品质从高到低。
/// 出售规则：按格子单价结算；锁定的格子整格不可出售，一键出售只卖未锁定格。
/// 数值安全：所有会改变状态的操作都先检查统一上限与溢出，失败时保留原状态；金额与总价值用 long 计算。
/// </summary>
public sealed class InventoryService
{
    private readonly List<InventoryItem> _items = new();

    /// <summary>当前所有格子（已排序）；每个格子对应一种物品 + 一种品质。</summary>
    public IReadOnlyList<InventoryItem> Items => _items;

    /// <summary>持有金币（出售获得，随存档保存），范围 0~<see cref="InventoryLimits.MaxGold"/>。</summary>
    public int Gold { get; private set; }
    public string Rod { get; private set; } = FishingRods.Default;

    /// <summary>核对确认时看到的目标，避免重复点击或过期报价扣错钱。</summary>
    public bool TryUpgradeRod(string targetId)
    {
        var next = FishingRods.Next(Rod);
        if (next == null || next.Id != targetId || Gold < next.Cost)
            return false;

        Gold -= next.Cost;
        Rod = next.Id;
        return true;
    }

    public TackleData Gear { get; private set; } = new();

    /// <summary>浮漂逐级永久升级。</summary>
    public bool TryUpgradeFloat(int level)
    {
        if (level != Gear.FloatLevel + 1 || level >= Tackle.Floats.Count || Gold < Tackle.Floats[level].Cost)
            return false;
        Gold -= Tackle.Floats[level].Cost;
        Gear.FloatLevel = level;
        return true;
    }

    /// <summary>整包购买并自动装饵，避免扣款后只有部分入库。</summary>
    public bool TryBuyBait(string id, FishCatalog catalog)
    {
        if (id != Tackle.Universal && (!catalog.TryGetSpecies(id, out var fish) || !Tackle.Supports(fish)))
            return false;
        int cost = Tackle.Price(id);
        if (Gold < cost || Gear.Count(id) > Tackle.MaxStock - Tackle.Pack)
            return false;
        Gold -= cost;
        Gear.Stock[id] = Gear.Count(id) + Tackle.Pack;
        Gear.Active = id;
        return true;
    }

    /// <summary>允许主动停用，留给合适的钓场。</summary>
    public bool TryEquipBait(string id)
    {
        if (id != "" && Gear.Count(id) == 0)
            return false;
        Gear.Active = id;
        return true;
    }

    /// <summary>仅在成功抽鱼且鱼饵生效时扣除，耗尽自动卸下。</summary>
    public bool TryConsumeBait(string id)
    {
        if (id == "" || id != Gear.Active || Gear.Count(id) == 0)
            return false;
        if (--Gear.Stock[id] == 0)
        {
            Gear.Stock.Remove(id);
            Gear.Active = "";
        }
        return true;
    }

    public bool IsEmpty => _items.Count == 0;
    public int SlotCount => _items.Count;

    public long TotalCount
    {
        get
        {
            long sum = 0;
            foreach (InventoryItem item in _items)
                sum += item.Count;
            return sum;
        }
    }

    public long TotalValue
    {
        get
        {
            long sum = 0;
            foreach (InventoryItem item in _items)
                sum += item.TotalValue;
            return sum;
        }
    }

    /// <summary>未锁定格子的总数量（一键出售的可卖数量）。</summary>
    public long SellableCount
    {
        get
        {
            long sum = 0;
            foreach (InventoryItem item in _items)
            {
                if (!item.Locked)
                    sum += item.Count;
            }
            return sum;
        }
    }

    /// <summary>未锁定格子的总价值（一键出售的预计收入）。</summary>
    public long SellableValue
    {
        get
        {
            long sum = 0;
            foreach (InventoryItem item in _items)
            {
                if (!item.Locked)
                    sum += item.TotalValue;
            }
            return sum;
        }
    }

    /// <summary>
    /// 用存档数据替换当前库存与金币；无效或越界的条目忽略，重复条目按入库规则合并（合并超过上限的后续条目忽略），
    /// 负金币或超过上限的金币夹取到合法范围。
    /// </summary>
    public void Load(IEnumerable<InventoryItem> items, int gold = 0, string rod = FishingRods.Default, TackleData? gear = null)
    {
        _items.Clear();
        Gear = gear is { Valid: true } ? gear : new();
        Rod = FishingRods.Find(rod)?.Id ?? FishingRods.Default;
        Gold = Math.Clamp(gold, 0, InventoryLimits.MaxGold);
        foreach (InventoryItem? item in items)
        {
            if (!InventoryItem.IsValidForStorage(item))
                continue;

            InventoryItem? stack = Find(item!.Category, item.ItemId, item.Quality);
            if (stack != null)
            {
                if (stack.Count > InventoryLimits.MaxStackCount - item.Count)
                    continue;
                stack.Count += item.Count;
                stack.Locked |= item.Locked;
                continue;
            }
            _items.Add(item.Clone());
        }
        Sort();
    }

    /// <summary>
    /// 加入物品并返回合并后的格子；同分类 + 物品 Id + 品质的格子数量累加。
    /// 参数非法或合并后会超过堆叠上限时抛出异常，且不修改当前库存。
    /// </summary>
    public InventoryItem Add(InventoryItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (string.IsNullOrWhiteSpace(item.ItemId))
            throw new ArgumentException("库存物品缺少 ItemId", nameof(item));
        if (item.Count <= 0)
            throw new ArgumentException("库存物品数量必须大于 0", nameof(item));
        if (item.Count > InventoryLimits.MaxStackCount)
            throw new ArgumentException($"库存物品数量不能超过 {InventoryLimits.MaxStackCount}", nameof(item));
        if (item.UnitPrice < 0)
            throw new ArgumentException("库存物品单价不能为负", nameof(item));
        if (item.UnitPrice > InventoryLimits.MaxUnitPrice)
            throw new ArgumentException($"库存物品单价不能超过 {InventoryLimits.MaxUnitPrice}", nameof(item));

        InventoryItem? stack = Find(item.Category, item.ItemId, item.Quality);
        if (stack != null)
        {
            if (stack.Count > InventoryLimits.MaxStackCount - item.Count)
                throw new InvalidOperationException($"该格数量已达上限 {InventoryLimits.MaxStackCount}");
            stack.Count += item.Count;
            // 锁定按整格生效：已锁定的格子继续锁住；读档合并重复格时只要有一格锁定即保持锁定
            stack.Locked |= item.Locked;
            return stack;
        }

        InventoryItem copy = item.Clone();
        _items.Add(copy);
        Sort();
        return copy;
    }

    /// <summary>扣除指定格子的数量（供消耗等通用场景使用）；数量不足时不做任何修改。</summary>
    public bool TryRemove(string itemId, string quality, int count = 1, string category = ItemCategories.Fish)
    {
        if (count <= 0)
            return false;

        InventoryItem? stack = Find(category, itemId, quality);
        if (stack == null || stack.Count < count)
            return false;

        stack.Count -= count;
        if (stack.Count == 0)
            _items.Remove(stack);
        return true;
    }

    /// <summary>
    /// 出售指定格子的若干条鱼：按该格单价结算并计入金币，返回是否出售成功，
    /// 获得的金币通过 <paramref name="gained"/> 输出（零单价物品出售成功时为 0）；
    /// 锁定、数量不足、找不到格子或收入会超过金币上限时不做任何修改并返回 false。
    /// </summary>
    public bool Sell(string category, string itemId, string quality, int count, out long gained)
    {
        gained = 0;
        if (count <= 0)
            return false;

        InventoryItem? stack = Find(category, itemId, quality);
        if (stack == null || stack.Locked || stack.Count < count)
            return false;

        // 用 long 计算收入并先检查金币上限，避免单价×数量或金币累加溢出
        long income = (long)stack.UnitPrice * count;
        if (income > InventoryLimits.MaxGold - (long)Gold)
            return false;

        stack.Count -= count;
        if (stack.Count == 0)
            _items.Remove(stack);
        Gold += (int)income;
        gained = income;
        return true;
    }

    /// <summary>
    /// 一键出售全部未锁定格：全部未锁定格的总收入会超过金币上限时整次失败，返回 false 且不修改库存与金币；
    /// 成功时返回 true 并通过 <paramref name="gained"/> 输出获得的金币（没有可卖鱼时为 0），锁定格原样保留。
    /// </summary>
    public bool TrySellAllUnlocked(out long gained)
    {
        gained = 0;
        long total = 0;
        foreach (InventoryItem item in _items)
        {
            if (item.Locked)
                continue;
            total += item.TotalValue;
            if (total > InventoryLimits.MaxGold - (long)Gold)
                return false;
        }

        for (int i = _items.Count - 1; i >= 0; i--)
        {
            if (!_items[i].Locked)
                _items.RemoveAt(i);
        }
        Gold += (int)total;
        gained = total;
        return true;
    }

    /// <summary>设置整格收藏锁定；格子不存在或状态未变化时返回 false。</summary>
    public bool SetLocked(string category, string itemId, string quality, bool locked)
    {
        InventoryItem? stack = Find(category, itemId, quality);
        if (stack == null || stack.Locked == locked)
            return false;
        stack.Locked = locked;
        return true;
    }

    public InventoryItem? Find(string category, string itemId, string quality)
    {
        foreach (InventoryItem item in _items)
        {
            if (item.Category == category && item.ItemId == itemId && item.Quality == quality)
                return item;
        }
        return null;
    }

    private void Sort() => _items.Sort(Compare);

    private static int Compare(InventoryItem a, InventoryItem b)
    {
        int result = string.CompareOrdinal(a.Category, b.Category);
        if (result != 0)
            return result;
        result = string.CompareOrdinal(a.ItemId, b.ItemId);
        if (result != 0)
            return result;
        result = b.QualityRank.CompareTo(a.QualityRank);
        if (result != 0)
            return result;
        return string.CompareOrdinal(a.Quality, b.Quality);
    }
}
