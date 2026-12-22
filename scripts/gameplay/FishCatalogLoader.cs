using System;
using System.Collections.Generic;
using System.Linq;
using FinTale.Fishing;
using Godot;

namespace FinTale.Gameplay;

/// <summary>
/// 从 data/scene_*.tres 与 data/fish_&lt;id&gt;.tres 构建运行时鱼种/场景清单。
/// 图鉴、抽取、品质与难度预设共用这份清单；加载时逐条校验资料与可运行配置。
/// </summary>
public static class FishCatalogLoader
{
    private const string FishResourceFormat = "res://data/fish_{0}.tres";
    private static readonly string[] SceneResourcePaths =
    {
        "res://data/scene_river.tres",
        "res://data/scene_ocean.tres",
        "res://data/scene_underground.tres",
    };

    /// <summary>加载全部场景与引用的鱼种；返回图鉴清单与每条鱼可直接运行的钓鱼配置。</summary>
    public static bool TryLoad(out FishCatalog? catalog, out Dictionary<string, FishConfig>? configs, out string message)
    {
        catalog = null;
        configs = null;
        var errors = new List<string>();
        var scenes = new List<SceneCatalog>();
        var fish = new Dictionary<string, FishSpecies>();
        var loadedConfigs = new Dictionary<string, FishConfig>();

        foreach (string path in SceneResourcePaths)
        {
            if (!ResourceLoader.Exists(path))
            {
                errors.Add($"缺少场景资源：{path}");
                continue;
            }
            SceneDefinition? definition = GD.Load<SceneDefinition>(path);
            if (definition == null)
            {
                errors.Add($"无法加载场景资源：{path}");
                continue;
            }
            try
            {
                scenes.Add(definition.ToScene());
            }
            catch (Exception ex)
            {
                errors.Add($"场景配置无效（{path}）：{ex.Message}");
            }
        }

        foreach (SceneCatalog scene in scenes)
        {
            foreach (string fishId in scene.Slots.Select(slot => slot.FishId).Distinct())
            {
                if (fish.ContainsKey(fishId))
                    continue;
                string path = string.Format(FishResourceFormat, fishId);
                if (!ResourceLoader.Exists(path))
                {
                    errors.Add($"缺少鱼种资源：{path}");
                    continue;
                }
                FishDefinition? definition = GD.Load<FishDefinition>(path);
                if (definition == null)
                {
                    errors.Add($"无法加载鱼种资源：{path}");
                    continue;
                }
                try
                {
                    FishSpecies species = definition.ToSpecies();
                    if (species.Id != fishId)
                        throw new InvalidOperationException($"资源 Id 与场景引用的鱼种 Id 不一致：{species.Id} ≠ {fishId}");
                    if (string.IsNullOrWhiteSpace(species.SpritePath) || !ResourceLoader.Exists(species.SpritePath, "Texture2D"))
                        throw new InvalidOperationException($"找不到鱼种贴图：{species.SpritePath}");
                    FishConfig config = definition.ToConfig(); // 校验该条目能生成合法配置（直收、难度预设、完整覆写各自校验）
                    fish[fishId] = species;
                    loadedConfigs[fishId] = config;
                }
                catch (Exception ex)
                {
                    errors.Add($"鱼种配置无效（{path}）：{ex.Message}");
                }
            }
        }

        if (errors.Count > 0)
        {
            string detail = string.Join("；", errors.Take(5));
            message = $"配置校验失败（{errors.Count} 项）：{detail}{(errors.Count > 5 ? "……" : "")}";
            return false;
        }

        try
        {
            var loaded = new FishCatalog(fish.Values, scenes);
            loaded.ValidatePrerequisites();
            catalog = loaded;
        }
        catch (Exception ex)
        {
            message = $"配置清单构建失败：{ex.Message}";
            return false;
        }

        configs = loadedConfigs;
        int slotCount = scenes.Sum(scene => scene.Slots.Count);
        message = $"鱼种={fish.Count} 场景={scenes.Count} 图鉴格={slotCount}，配置校验通过";
        return true;
    }
}
