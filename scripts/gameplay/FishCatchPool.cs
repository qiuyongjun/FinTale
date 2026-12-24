using System;
using System.Collections.Generic;
using FinTale.Fishing;

namespace FinTale.Gameplay;

/// <summary>
/// 运行时鱼池：把场景清单、鱼种配置与保底抽取器组合在一起，
/// 在松手快照（当前场景、力度分区、时间天气快照）下抽当前场景和区域的鱼，并记录成功钓获。
/// </summary>
public sealed class FishCatchPool
{
    private readonly FishCatalog _catalog;
    private readonly IReadOnlyDictionary<string, FishConfig> _configs;
    private readonly FishPoolPicker _picker;
    private string _sceneId;

    public FishCatchPool(FishCatalog catalog, IReadOnlyDictionary<string, FishConfig> configs, string sceneId, int seed)
    {
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _configs = configs ?? throw new ArgumentNullException(nameof(configs));
        _sceneId = sceneId ?? throw new ArgumentNullException(nameof(sceneId));
        _catalog.GetScene(sceneId);
        _picker = new FishPoolPicker(catalog, seed);
    }

    public string SceneId => _sceneId;
    /// <summary>切换下一竿的场景，复用抽取器以保留各场景的图鉴与保底进度。</summary>
    public void SwitchScene(string sceneId)
    {
        _sceneId = _catalog.GetScene(sceneId).Id;
    }

    public FishCatalog Catalog => _catalog;
    public FishPoolPicker Picker => _picker;

    /// <summary>按松手快照抽取本竿鱼种；无候选或配置错误时返回带原因的失败结果。</summary>
    public FishDrawResult Draw(CastSnapshot snapshot)
    {
        PickResult result = _picker.Draw(snapshot);
        if (!result.Success || result.Fish == null)
            return FishDrawResult.Fail(result.Error ?? "当前条件下没有可钓的鱼",
                result.Status == PickStatus.ConfigError);
        if (!_configs.TryGetValue(result.Fish.Id, out FishConfig? config))
            return FishDrawResult.Fail($"缺少鱼种配置：{result.Fish.Id}", isConfigError: true);
        return FishDrawResult.Ok(config, result.UsedGuarantee, result.GuaranteeHint) with { BaitUsed = result.BaitUsed };
    }

    /// <summary>成功钓获后更新当地图鉴点亮的鱼种与分区保底计数。</summary>
    public bool RecordCatch(CastSnapshot snapshot, string fishId) =>
        _picker.RecordCatch(snapshot.SceneId, snapshot.Zone, fishId);

    public int DuplicateCount(string sceneId, FishZone zone) => _picker.DuplicateCount(sceneId, zone);

    public void MarkLit(string sceneId, string fishId) => _picker.MarkLit(sceneId, fishId);

    public void RestoreDuplicateCount(string sceneId, FishZone zone, int count) =>
        _picker.RestoreDuplicateCount(sceneId, zone, count);
}
