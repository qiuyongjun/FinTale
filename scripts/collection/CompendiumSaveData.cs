using System.Collections.Generic;
using FinTale.Inventory;

namespace FinTale.Collection;

/// <summary>一条本地图鉴纪录（按场景 ID + 鱼种 ID 索引），可序列化进存档 v3。</summary>
public sealed class CompendiumRecordData
{
    public string SceneId { get; set; } = "";
    public string FishId { get; set; } = "";
    public int Count { get; set; }
    public int MaxLengthCm { get; set; }
    public string BestQuality { get; set; } = ItemQuality.Normal;
    /// <summary>是否已在图鉴中查看过（false 时界面显示“新”标记）。</summary>
    public bool Read { get; set; }

    public CompendiumRecordData Clone() => new()
    {
        SceneId = SceneId,
        FishId = FishId,
        Count = Count,
        MaxLengthCm = MaxLengthCm,
        BestQuality = BestQuality,
        Read = Read,
    };
}

/// <summary>场景 + 力度段的连续重复保底计数（0–4）。</summary>
public sealed class CompendiumDuplicateData
{
    public string SceneId { get; set; } = "";
    /// <summary>near / middle / far。</summary>
    public string Zone { get; set; } = "near";
    public int Count { get; set; }
}

/// <summary>存档 v3 的图鉴数据段：本地纪录、分区重复次数、永久解锁场景与上次所在场景。</summary>
public sealed class CompendiumSaveData
{
    public List<CompendiumRecordData> Records { get; set; } = new();
    public List<CompendiumDuplicateData> Duplicates { get; set; } = new();
    public List<string> UnlockedScenes { get; set; } = new();
    public string LastScene { get; set; } = "";
}
