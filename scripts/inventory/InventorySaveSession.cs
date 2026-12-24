using System;
using System.Collections.Generic;
using FinTale.Collection;
using FinTale.Fishing;

namespace FinTale.Inventory;

/// <summary>一次补存计时检查的结果。</summary>
public enum SaveRetryResult
{
    /// <summary>当前没有待保存内容。</summary>
    NotPending,
    /// <summary>尚未到重试时间。</summary>
    Waiting,
    /// <summary>已到时间并尝试补存，但仍然失败（保持待保存状态并延长下次间隔）。</summary>
    Failed,
    /// <summary>补存成功，待保存状态已清除。</summary>
    Succeeded,
}

/// <summary>
/// 自动保存会话：记录“尚未保存”状态、最近失败原因与重试节奏（2s → 4s → 8s → 10s 封顶），
/// 供界面显示提示、定时补存与退出前检查使用。纯 C#、不依赖 Godot，便于自动测试。
/// </summary>
public sealed class InventorySaveSession
{
    public const float InitialRetryDelaySeconds = 2f;
    public const float MaxRetryDelaySeconds = 10f;

    private readonly InventoryStore? _store;
    private float _retryTimer;
    private float _retryDelay = InitialRetryDelaySeconds;

    public InventorySaveSession(InventoryStore? store)
    {
        _store = store;
    }

    /// <summary>内存中的库存/金币与磁盘存档不一致，尚未成功写入。</summary>
    public bool HasPendingSave { get; private set; }

    /// <summary>当前会话被守卫禁止写入（读档失败、版本过高或异常备份失败）。</summary>
    public bool IsBlocked => _store == null || !_store.CanSave;

    /// <summary>禁止写入的原因；未禁止时为 null。</summary>
    public string? BlockReason => _store?.SaveBlockReason ?? "存档未初始化";

    /// <summary>最近一次保存失败的原因；当前没有待保存内容时为 null。</summary>
    public string? LastError { get; private set; }

    /// <summary>最近一次尝试保存的动作说明（入库/出售/锁定等）。</summary>
    public string? LastAction { get; private set; }

    /// <summary>距下次自动重试的剩余秒数。</summary>
    public float RetryTimer => _retryTimer;

    /// <summary>本次失败后使用的重试间隔（秒）。</summary>
    public float NextRetryDelay => _retryDelay;

    /// <summary>
    /// 立即尝试保存一次（每次入库/出售/锁定后调用）。失败时进入待保存状态并安排首次重试；
    /// 成功时清除待保存状态并重置重试节奏。
    /// </summary>
    public bool Save(IEnumerable<InventoryItem> items, int gold, string action, CompendiumSaveData? compendium = null, string rod = FishingRods.Default, TackleData? gear = null)
    {
        LastAction = action;
        _retryDelay = InitialRetryDelaySeconds;
        if (_store == null)
        {
            MarkFailed("存档未初始化");
            return false;
        }
        if (_store.Save(items, gold, out string? error, compendium, rod, gear))
        {
            ClearPending();
            return true;
        }
        MarkFailed(error ?? "未知错误");
        return false;
    }

    /// <summary>
    /// 推进重试计时；到期后尝试补存。仅在确实尝试补存时返回 Failed / Succeeded，
    /// 其余情况返回 Waiting / NotPending。
    /// </summary>
    public SaveRetryResult Tick(float deltaSeconds, IEnumerable<InventoryItem> items, int gold, CompendiumSaveData? compendium = null, string rod = FishingRods.Default, TackleData? gear = null)
    {
        if (!HasPendingSave)
            return SaveRetryResult.NotPending;
        if (deltaSeconds > 0f)
            _retryTimer -= deltaSeconds;
        if (_retryTimer > 0f)
            return SaveRetryResult.Waiting;
        return Retry(items, gold, compendium, rod, gear);
    }

    /// <summary>不等待计时立即重试（退出前或用户点击重试时调用）。</summary>
    public SaveRetryResult Retry(IEnumerable<InventoryItem> items, int gold, CompendiumSaveData? compendium = null, string rod = FishingRods.Default, TackleData? gear = null)
    {
        if (!HasPendingSave)
            return SaveRetryResult.NotPending;
        if (_store == null)
        {
            MarkFailed("存档未初始化");
            return SaveRetryResult.Failed;
        }
        if (_store.Save(items, gold, out string? error, compendium, rod, gear))
        {
            ClearPending();
            return SaveRetryResult.Succeeded;
        }
        MarkFailed(error ?? "未知错误");
        return SaveRetryResult.Failed;
    }

    private void ClearPending()
    {
        HasPendingSave = false;
        LastError = null;
        _retryTimer = 0f;
        _retryDelay = InitialRetryDelaySeconds;
    }

    private void MarkFailed(string error)
    {
        HasPendingSave = true;
        LastError = error;
        _retryTimer = _retryDelay;
        _retryDelay = Math.Min(_retryDelay * 2f, MaxRetryDelaySeconds);
    }
}
