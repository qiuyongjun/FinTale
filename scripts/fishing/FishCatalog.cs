using System;
using System.Collections.Generic;
using System.Linq;

namespace FinTale.Fishing;

/// <summary>抛竿力度分区：近岸、中距离、远水。</summary>
public enum FishZone
{
    Near,
    Middle,
    Far,
}

/// <summary>力度分区规则：低于 1/3 为近岸，1/3 至不足 2/3 为中距离，至少 2/3 为远水。抽取与力度条共用。</summary>
public static class CastZones
{
    public const double NearLimit = 1.0 / 3.0;
    public const double FarLimit = 2.0 / 3.0;

    public static FishZone ZoneFor(double rawPower)
    {
        double power = Math.Clamp(rawPower, 0, 1);
        if (power < NearLimit)
            return FishZone.Near;
        if (power < FarLimit)
            return FishZone.Middle;
        return FishZone.Far;
    }

    public static string Label(FishZone zone) => zone switch
    {
        FishZone.Near => "近岸",
        FishZone.Middle => "中距离",
        _ => "远水",
    };
}

/// <summary>可钓时段：游戏日连续时间轴上的左闭右开区间 [StartMinute, EndMinute)，跨午夜已映射到 24:00 之后。</summary>
public readonly record struct AvailabilityWindow(int StartMinute, int EndMinute)
{
    public bool Contains(int timelineMinute) => timelineMinute >= StartMinute && timelineMinute < EndMinute;

    /// <summary>解析 "HH:mm-HH:mm" 文本；必须在 06:00–次日 02:00 内且起点早于终点。</summary>
    public static AvailabilityWindow Parse(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            throw new FormatException("时间窗口不能为空");
        string[] parts = text.Split('-');
        if (parts.Length != 2)
            throw new FormatException($"时间窗口格式应为 HH:mm-HH:mm：{text}");
        int start = ParseClock(parts[0], text);
        int end = ParseClock(parts[1], text);
        if (start < FishingRules.DayStartClockMinute || end > FishingRules.DayEndTimelineMinute || start >= end)
            throw new FormatException($"时间窗口必须在 06:00–次日 02:00 内且起点早于终点：{text}");
        return new AvailabilityWindow(start, end);
    }

    private static int ParseClock(string clock, string source)
    {
        string[] hm = clock.Trim().Split(':');
        if (hm.Length != 2 || !int.TryParse(hm[0], out int hour) || !int.TryParse(hm[1], out int minute))
            throw new FormatException($"时间窗口时间格式错误：{source}");
        try
        {
            return FishingRules.ToTimelineMinute(hour, minute);
        }
        catch (ArgumentOutOfRangeException)
        {
            throw new FormatException($"时间窗口时间超出范围：{source}");
        }
    }
}

/// <summary>一次判定使用的游戏时刻与开关：松手时快照，后续时段或天气变化不重抽。</summary>
public readonly record struct FishingCondition(int TimelineMinute, string Weather, bool UseTime, bool UseWeather)
{
    public static FishingCondition FromClock(int hour, int minute, string weather, bool useTime, bool useWeather) =>
        new(FishingRules.ToTimelineMinute(hour, minute), weather, useTime, useWeather);
}

/// <summary>鱼种可钓条件的判定结果：图鉴提示与抽取筛选共用。</summary>
public readonly record struct AvailabilityCheck(bool PrerequisiteMet, bool TimeMet, bool WeatherMet)
{
    public bool IsAvailable => PrerequisiteMet && TimeMet && WeatherMet;
}

/// <summary>按当前条件判定可钓性：时段与天气开关独立；前置只认当地已钓获。</summary>
public static class FishAvailability
{
    /// <summary>图鉴和鱼饵提示共用出没时间与天气文字。</summary>
    public static string Describe(FishSpecies fish, FishingCondition condition)
    {
        string time = !condition.UseTime || fish.Windows.Count == 0
            ? "全天" : string.Join("、", fish.Windows.Select(FormatWindow));
        string weather = !condition.UseWeather ? "不限" : fish.Weather switch
        {
            FishingWeather.Sunny => "晴天",
            FishingWeather.Rain => "雨天",
            _ => "不限"
        };
        return $"{time} · {(weather == "不限" ? "天气不限" : weather)}";
    }

    /// <summary>跨午夜时段与图鉴采用相同的时钟显示。</summary>
    public static string FormatWindow(AvailabilityWindow window) =>
        $"{FormatClock(window.StartMinute)}–{FormatClock(window.EndMinute)}";

    /// <summary>保留午夜终点，凌晨时间折回次日。</summary>
    private static string FormatClock(int timelineMinute)
    {
        // 游戏日终点 24:00 保持 24:00，避免与午夜 00:00 混淆；次日 02:00 仍显示 02:00。
        if (timelineMinute == 24 * 60)
            return "24:00";
        int clock = ((timelineMinute % 1440) + 1440) % 1440;
        return $"{clock / 60:00}:{clock % 60:00}";
    }

    public static AvailabilityCheck Check(FishSpecies fish, FishingCondition condition, IReadOnlySet<string>? localCaught = null)
    {
        bool prerequisite = string.IsNullOrEmpty(fish.RequiresCatch)
            || (localCaught != null && localCaught.Contains(fish.RequiresCatch));
        bool time = !condition.UseTime || IsTimeWithinDay(fish.Windows, condition.TimelineMinute);
        bool weather = !condition.UseWeather
            || fish.Weather == FishingWeather.Any
            || fish.Weather == condition.Weather;
        return new AvailabilityCheck(prerequisite, time, weather);
    }

    /// <summary>时段为左闭右开并集；无窗口表示全天，但只在游戏日 06:00–次日 02:00 内。</summary>
    public static bool IsTimeWithinDay(IReadOnlyList<AvailabilityWindow> windows, int timelineMinute)
    {
        if (timelineMinute < FishingRules.DayStartClockMinute || timelineMinute >= FishingRules.DayEndTimelineMinute)
            return false;
        if (windows.Count == 0)
            return true;
        foreach (AvailabilityWindow window in windows)
        {
            if (window.Contains(timelineMinute))
                return true;
        }
        return false;
    }
}

/// <summary>四档售价：普通、银星、金星、铱星；直收条目只有普通价。</summary>
public sealed class FishPrice
{
    public int Normal { get; init; }
    public int Silver { get; init; }
    public int Gold { get; init; }
    public int Iridium { get; init; }

    public int ForRank(int rank) => rank switch
    {
        <= 0 => Normal,
        1 => Silver,
        2 => Gold,
        _ => Iridium,
    };
}

/// <summary>
/// 鱼种资料（纯 C#，不依赖 Godot）：图鉴、抽取、品质与配置校验共用同一份清单。
/// 运行时由 data/fish_&lt;id&gt;.tres（Gameplay.FishDefinition）转换而来。
/// </summary>
public sealed class FishSpecies
{
    public string Id { get; init; } = "";
    public string DisplayName { get; init; } = "";
    public string Description { get; init; } = "";
    public string SpritePath { get; init; } = "";
    public string Category { get; init; } = FishCategories.Common;
    public string Mode { get; init; } = FishModes.Fight;
    public int Difficulty { get; init; }
    public string Profile { get; init; } = FishProfiles.Easy;
    public string Behavior { get; init; } = "mixed";
    public string QualityRule { get; init; } = QualityRules.Rod;
    public FishPrice Price { get; init; } = new();
    public int SizeMinCm { get; init; }
    public int SizeMaxCm { get; init; }
    public string RequiresCatch { get; init; } = "";
    public string Weather { get; init; } = FishingWeather.Any;
    public IReadOnlyList<AvailabilityWindow> Windows { get; init; } = Array.Empty<AvailabilityWindow>();
    /// <summary>显式等待覆盖（秒）；为 0 时按难度档位取等待区间。</summary>
    public double WaitMinSeconds { get; init; }
    public double WaitMaxSeconds { get; init; }
    public string SourceId { get; init; } = "";

    public bool IsDirect => Mode == FishModes.Direct;
    public bool HasSize => SizeMaxCm > 0;
    public bool HasWaitOverride => WaitMinSeconds > 0 || WaitMaxSeconds > 0;
}

/// <summary>场景图鉴格：鱼种 Id、所属力度段与该段权重。同一鱼种在不同场景可有不同分区和权重。</summary>
public sealed record SceneSlot(string FishId, FishZone Zone, int Weight);

/// <summary>场景清单：背景、前置解锁场景与全部图鉴格（含力度分区和权重）。</summary>
public sealed class SceneCatalog
{
    public string Id { get; init; } = "";
    public string DisplayName { get; init; } = "";
    public string BackgroundPath { get; init; } = "";
    /// <summary>前置场景 Id；空表示初始开放（河流）。</summary>
    public string PrerequisiteScene { get; init; } = "";
    public IReadOnlyList<SceneSlot> Slots { get; init; } = Array.Empty<SceneSlot>();

    public IEnumerable<SceneSlot> SlotsFor(FishZone zone) => Slots.Where(slot => slot.Zone == zone);
}

/// <summary>鱼种与场景的完整清单；图鉴、抽取、品质共用。</summary>
public sealed class FishCatalog
{
    private readonly Dictionary<string, FishSpecies> _species;
    private readonly Dictionary<string, SceneCatalog> _scenes;

    public FishCatalog(IEnumerable<FishSpecies> species, IEnumerable<SceneCatalog> scenes)
    {
        _species = new Dictionary<string, FishSpecies>();
        foreach (FishSpecies fish in species)
        {
            if (string.IsNullOrWhiteSpace(fish.Id))
                throw new InvalidOperationException("鱼种清单中存在空 Id");
            if (!_species.TryAdd(fish.Id, fish))
                throw new InvalidOperationException($"鱼种 Id 重复：{fish.Id}");
        }
        _scenes = new Dictionary<string, SceneCatalog>();
        foreach (SceneCatalog scene in scenes)
        {
            if (string.IsNullOrWhiteSpace(scene.Id))
                throw new InvalidOperationException("场景清单中存在空 Id");
            if (!_scenes.TryAdd(scene.Id, scene))
                throw new InvalidOperationException($"场景 Id 重复：{scene.Id}");
        }
    }

    /// <summary>发布清单前检查解锁链；其他钓场的同名鱼不能满足本地前置。</summary>
    public void ValidatePrerequisites()
    {
        ValidateChains("场景", _scenes.ToDictionary(pair => pair.Key, pair => pair.Value.PrerequisiteScene));
        foreach (SceneCatalog scene in Scenes)
        {
            var parents = scene.Slots.ToDictionary(slot => slot.FishId, slot => GetSpecies(slot.FishId).RequiresCatch);
            ValidateChains($"{scene.Id} 鱼种", parents);
        }
    }

    /// <summary>每项只有一个前置，沿链回溯时再次遇到同一项即为循环。</summary>
    private static void ValidateChains(string scope, Dictionary<string, string> parents)
    {
        var resolved = new HashSet<string>();
        var path = new HashSet<string>();
        foreach (string start in parents.Keys)
        {
            path.Clear();
            string id = start;
            while (!string.IsNullOrEmpty(id) && !resolved.Contains(id))
            {
                if (!path.Add(id))
                    throw new InvalidOperationException($"{scope} {start} 的前置存在循环：{id}");
                if (!parents.TryGetValue(id, out string? parent))
                    throw new InvalidOperationException($"{scope} {start} 缺少前置：{id}");
                id = parent;
            }
            resolved.UnionWith(path);
        }
    }

    public IReadOnlyCollection<FishSpecies> Species => _species.Values;
    public IReadOnlyCollection<SceneCatalog> Scenes => _scenes.Values;

    public bool TryGetSpecies(string id, out FishSpecies species) => _species.TryGetValue(id, out species!);

    public FishSpecies GetSpecies(string id) => _species.TryGetValue(id, out FishSpecies? species)
        ? species
        : throw new KeyNotFoundException($"鱼种不存在：{id}");

    public bool TryGetScene(string id, out SceneCatalog scene) => _scenes.TryGetValue(id, out scene!);

    public SceneCatalog GetScene(string id) => _scenes.TryGetValue(id, out SceneCatalog? scene)
        ? scene
        : throw new KeyNotFoundException($"场景不存在：{id}");
}

/// <summary>松手时的抽鱼快照：场景、原始力度、分区、游戏时刻、天气与鱼竿一次记录，后续变化不重抽。</summary>
public sealed record CastSnapshot(
    string SceneId,
    double RawPower,
    FishZone Zone,
    FishingCondition Condition,
    string Rod = FishingRods.Default,
    string Bait = "")
{
    public static CastSnapshot Capture(
        string sceneId,
        double rawPower,
        int timelineMinute,
        string weather,
        bool useTime = FishingRules.DefaultUseTime,
        bool useWeather = FishingRules.DefaultUseWeather,
        string rod = FishingRods.Default)
    {
        double clamped = Math.Clamp(rawPower, 0, 1);
        return new CastSnapshot(
            sceneId,
            clamped,
            CastZones.ZoneFor(clamped),
            new FishingCondition(timelineMinute, weather, useTime, useWeather),
            rod);
    }
}
