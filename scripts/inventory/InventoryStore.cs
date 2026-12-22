using System.Collections.Generic;
using FinTale.Collection;

namespace FinTale.Inventory;

/// <summary>
/// 存档读写守卫：按读档结果决定本次会话是否允许覆盖原存档。纯 C#、不依赖 Godot，便于自动测试。
/// - 没有存档 / 读取成功：正常自动保存；
/// - 内容损坏：先把原文件另存备份，备份成功后才从空鱼篓开始并允许写入新存档；
/// - 内容含异常条目或越界金币（Recovered）：先把原文件另存备份，备份成功后才允许用恢复后的库存覆盖；
/// - 版本高于当前程序：禁止覆盖，原文件原样保留；
/// - I/O 或权限导致暂时读取失败：禁止覆盖，原文件原样保留（避免把没读出来的库存当成空鱼篓写回）。
/// </summary>
public sealed class InventoryStore
{
    private readonly string _path;
    private string? _blockReason;

    public InventoryStore(string path)
    {
        _path = path;
    }

    public string Path => _path;

    /// <summary>本次会话是否允许写入存档；false 时 <see cref="Save"/> 不会触碰磁盘。</summary>
    public bool CanSave => _blockReason == null;

    public string? SaveBlockReason => _blockReason;

    /// <summary>损坏或含异常内容的原存档备份路径；未发生备份时为 null。</summary>
    public string? BackupPath { get; private set; }

    /// <summary>损坏存档的备份路径（等同 <see cref="BackupPath"/>，保留旧属性名兼容调用方）。</summary>
    public string? CorruptBackupPath => BackupPath;

    /// <summary>读取存档并按结果确定本次会话的保存策略；目标文件不会被本方法覆盖。</summary>
    public InventoryLoadResult Load()
    {
        _blockReason = null;
        BackupPath = null;

        InventoryLoadResult result = InventorySave.Load(_path);
        switch (result.Status)
        {
            case InventoryLoadStatus.Corrupt:
                if (!TryCreateBackup("corrupt", out string? corruptBackupError))
                    _blockReason = $"存档损坏且备份失败，已停止自动保存以保留原文件：{corruptBackupError}";
                break;
            case InventoryLoadStatus.Recovered:
                if (!TryCreateBackup("recovered", out string? recoveredBackupError))
                    _blockReason = $"存档含异常条目且备份失败，已停止自动保存以保留原文件：{recoveredBackupError}";
                break;
            case InventoryLoadStatus.ReadFailed:
                _blockReason = $"存档读取失败，已停止自动保存以保留原文件：{result.Error}";
                break;
            case InventoryLoadStatus.VersionTooNew:
                _blockReason = $"存档版本 {result.Version} 高于当前支持的版本 {InventorySave.CurrentVersion}，已停止自动保存以保留原文件";
                break;
        }
        return result;
    }

    private bool TryCreateBackup(string tag, out string? error)
    {
        if (InventorySave.TryBackup(_path, out string? backupPath, out error, tag))
        {
            BackupPath = backupPath;
            return true;
        }
        return false;
    }

    /// <summary>按 Load 确定的策略保存（含 v3 图鉴数据）；被禁止时不会触碰磁盘，直接返回 false 并给出原因。</summary>
    public bool Save(IEnumerable<InventoryItem> items, int gold, out string? error, CompendiumSaveData? compendium = null)
    {
        if (_blockReason != null)
        {
            error = _blockReason;
            return false;
        }
        return InventorySave.Save(_path, items, gold, out error, compendium);
    }
}
