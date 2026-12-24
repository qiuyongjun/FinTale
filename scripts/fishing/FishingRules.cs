using System;

namespace FinTale.Fishing;

/// <summary>鱼竿 ID 同时用于存档和品质表。</summary>
public static class FishingRods
{
    public const string Bamboo = "bamboo";
    public const string Iron = "iron";
    public const string Gold = "gold";
    public const string Iridium = "iridium";
    public const string Default = Bamboo;

    public sealed record Tier(string Id, string Name, int Cost, int BarBonusPercent);

    private static readonly Tier[] Tiers =
    {
        new(Bamboo, "竹鱼竿", 0, 0),
        new(Iron, "铁鱼竿", 3000, 3),
        new(Gold, "金鱼竿", 9000, 6),
        new(Iridium, "铱鱼竿", 20000, 9),
    };

    /// <summary>按稳定 ID 读档，避免调整升级顺序影响已有装备。</summary>
    public static Tier? Find(string? id) => Array.Find(Tiers, tier => tier.Id == id);

    /// <summary>只出售紧邻的下一档，满级时没有报价。</summary>
    public static Tier? Next(string id)
    {
        int index = Array.FindIndex(Tiers, tier => tier.Id == id);
        return index >= 0 && index + 1 < Tiers.Length ? Tiers[index + 1] : null;
    }
}

/// <summary>难度档位 Id（与配置草案 rules.profiles 一致）。</summary>
public static class FishProfiles
{
    public const string Direct = "direct";
    public const string Easy = "easy";
    public const string Normal = "normal";
    public const string Hard = "hard";
    public const string Expert = "expert";
    public const string Master = "master";
}

/// <summary>渔获获取方式：需要遛鱼或直接收取。</summary>
public static class FishModes
{
    public const string Fight = "fight";
    public const string Direct = "direct";
}

/// <summary>品质规则：随鱼竿概率或固定普通品质。</summary>
public static class QualityRules
{
    public const string Rod = "rod";
    public const string NormalOnly = "normal_only";
}

/// <summary>图鉴分类。</summary>
public static class FishCategories
{
    public const string Common = "common";
    public const string CrabPot = "crab-pot";
    public const string NightMarket = "night-market";
    public const string Legendary = "legendary";
    public const string LegendaryII = "legendary-ii";
    public const string Other = "other";
}

/// <summary>天气条件与天气状态：any 表示不限天气。</summary>
public static class FishingWeather
{
    public const string Any = "any";
    public const string Sunny = "sunny";
    public const string Rain = "rain";
}

/// <summary>一档难度的预设数值（来自配置草案 rules.profiles）。</summary>
public sealed class DifficultyProfile
{
    public string Label { get; init; } = "";
    public int MaxDifficulty { get; init; }
    public double WaitMinSeconds { get; init; }
    public double WaitMaxSeconds { get; init; }
    public double IntervalScale { get; init; } = 1;
    public double ProgressGainPerSecond { get; init; }
    public double ProgressDecayPerSecond { get; init; }
    public double CalmSpeedMin { get; init; }
    public double CalmSpeedMax { get; init; }
    public int MaxDashes { get; init; }
    public double DashTelegraphSeconds { get; init; }
}

/// <summary>行为标签对鱼运动参数的修正（来自配置草案 rules.behavior_modifiers）。</summary>
public sealed class BehaviorModifier
{
    public int MaxDashesDelta { get; init; }
    /// <summary>平移时向下概率；null 表示沿用默认 0.5。</summary>
    public double? DownChance { get; init; }
}

/// <summary>
/// 钓鱼规则（纯 C#，不依赖 Godot）：时间/天气、品质概率、难度档位与行为修正的数值表
/// 在 FishingRules.Generated.cs 中由 tools/import_fish_catalog.py 从
/// docs/reference/stardew-fish/fintale-catalog.json 的 rules 生成，请勿手改数值；
/// 本文件只保留结构标识与纯逻辑，供抽取、难度预设、品质计算、时钟与图鉴共用。
/// </summary>
public static partial class FishingRules
{
    /// <summary>难度档位按分值上限从低到高排列的顺序。</summary>
    public static readonly string[] ProfileOrder =
    {
        FishProfiles.Direct,
        FishProfiles.Easy,
        FishProfiles.Normal,
        FishProfiles.Hard,
        FishProfiles.Expert,
        FishProfiles.Master,
    };

    /// <summary>按难度分值取难度档位：上限读取生成的 Profiles 表（0 分及以下为直收档）。</summary>
    public static string ProfileForDifficulty(int difficulty)
    {
        if (difficulty <= 0)
            return FishProfiles.Direct;
        foreach (string key in ProfileOrder)
        {
            DifficultyProfile profile = Profiles[key];
            if (difficulty <= profile.MaxDifficulty)
                return key;
        }
        throw new ArgumentOutOfRangeException(nameof(difficulty), difficulty,
            $"难度分值超出 0–{Profiles[FishProfiles.Master].MaxDifficulty}");
    }

    public static bool IsValidWeather(string weather) =>
        weather is FishingWeather.Any or FishingWeather.Sunny or FishingWeather.Rain;

    /// <summary>
    /// 把时钟时间换算为从当天 06:00 起到次日 02:00 的连续时间轴分钟。
    /// 午夜到次日 02:00 映射为 24:00–26:00（例如 00:00 → 1440、01:59 → 1559、02:00 → 1560）。
    /// </summary>
    public static int ToTimelineMinute(int hour, int minute)
    {
        if (hour < 0 || hour > 23 || minute < 0 || minute > 59)
            throw new ArgumentOutOfRangeException($"无效时钟时间：{hour}:{minute}");
        int clockMinute = hour * 60 + minute;
        return clockMinute < DayStartClockMinute ? clockMinute + 24 * 60 : clockMinute;
    }
}
