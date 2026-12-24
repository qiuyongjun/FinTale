using System;

namespace FinTale.Fishing;

/// <summary>
/// 新鱼遛鱼参数基准：沿用现有鲤鱼 data/fish_carp.tres 的完整运动参数（移动、拉扯、冲刺、后期加压等），
/// 其中鱼讯窗口、初始进度与难度档位数值直接取自 FishingRules 生成表（单一数据源为配置草案 JSON）；
/// 难度预设在此基础上按鱼种档位覆盖对应字段，再应用行为修正；鲤鱼、鲢鱼因有完整资源覆写不走此路径。
/// </summary>
public static class FightBaseline
{
    public static FishConfig Create()
    {
        DifficultyProfile easy = FishingRules.Profiles[FishProfiles.Easy];
        return new FishConfig
        {
            WaitMinSeconds = easy.WaitMinSeconds,
            WaitMaxSeconds = easy.WaitMaxSeconds,
            BiteWindowSeconds = FishingRules.BiteWindowSeconds,
            ResultDisplaySeconds = 3.0,
            CastChargeSeconds = 0.8,
            CastMaxHoldSeconds = 0.05,
            CastFlightSeconds = 0.45,
            MinCastPowerT = 0.15,
            FightInitialProgress = FishingRules.InitialProgress,
            FightInitialBar = 0.5,
            FightInitialFish = 0.5,
            FishHalfHeight = 0.045,
            BarRiseSpeed = 0.76,
            BarFallSpeed = 0.62,
            ProgressGainPerSecond = easy.ProgressGainPerSecond,
            ProgressDecayPerSecond = easy.ProgressDecayPerSecond,
            LateFightStartProgress = 0.6,
            LateFightSpeedBoost = 0.5,
            FishMargin = 0.1,
            CalmSpeedMin = easy.CalmSpeedMin,
            CalmSpeedMax = easy.CalmSpeedMax,
            CalmPauseMin = 0.2,
            CalmPauseMax = 0.55,
            CalmMoveMin = 0.1,
            CalmMoveMax = 0.28,
            PullIntervalMin = 3.5,
            PullIntervalMax = 5.5,
            PullBurstAmplitude = 0.08,
            PullBurstStepSeconds = 0.24,
            PullBurstStepsMin = 2,
            PullBurstStepsMax = 4,
            DashTelegraphSeconds = easy.DashTelegraphSeconds,
            DashFirstDelayMin = 4.0,
            DashFirstDelayMax = 6.0,
            DashIntervalMin = 5.0,
            DashIntervalMax = 8.0,
            DashSpeed = 1.25,
            MaxDashes = easy.MaxDashes,
            MaxStepSeconds = 0.1,
        };
    }
}

/// <summary>
/// 难度预设：由鱼种资料（难度档位、难度分值、行为、等待覆盖）生成可运行的 FishConfig。
/// 直收类单独校验，不要求遛鱼参数；需要遛鱼的条目校验完整资料并套用档位与行为修正。
/// </summary>
public static class DifficultyPresets
{
    public static FishConfig BuildConfig(FishSpecies fish)
    {
        if (fish == null)
            throw new ArgumentNullException(nameof(fish));
        ValidateIdentity(fish);
        if (fish.Mode == FishModes.Direct)
            return BuildDirect(fish);
        if (fish.Mode != FishModes.Fight)
            throw new InvalidOperationException($"鱼种 {fish.Id} 的获取方式无效：{fish.Mode}");
        return BuildFight(fish);
    }

    private static FishConfig BuildDirect(FishSpecies fish)
    {
        ValidateDirect(fish);
        DifficultyProfile profile = FishingRules.Profiles[FishProfiles.Direct];
        FishConfig cfg = FightBaseline.Create();
        ApplyCommon(cfg, fish);
        cfg.WaitMinSeconds = profile.WaitMinSeconds;
        cfg.WaitMaxSeconds = profile.WaitMaxSeconds;
        cfg.BiteWindowSeconds = FishingRules.BiteWindowSeconds;
        cfg.Behavior = "";
        return cfg;
    }

    private static FishConfig BuildFight(FishSpecies fish)
    {
        ValidateFight(fish);
        DifficultyProfile profile = FishingRules.Profiles[fish.Profile];
        BehaviorModifier modifier = FishingRules.BehaviorModifiers[fish.Behavior];
        FishConfig cfg = FightBaseline.Create();
        ApplyCommon(cfg, fish);
        cfg.WaitMinSeconds = fish.HasWaitOverride ? fish.WaitMinSeconds : profile.WaitMinSeconds;
        cfg.WaitMaxSeconds = fish.HasWaitOverride ? fish.WaitMaxSeconds : profile.WaitMaxSeconds;
        // 只缩放停顿和后续冲刺间隔，保留开局反应时间及冲刺预警。
        cfg.CalmPauseMin *= profile.IntervalScale;
        cfg.CalmPauseMax *= profile.IntervalScale;
        cfg.DashIntervalMin *= profile.IntervalScale;
        cfg.DashIntervalMax *= profile.IntervalScale;
        cfg.ProgressGainPerSecond = profile.ProgressGainPerSecond;
        cfg.ProgressDecayPerSecond = profile.ProgressDecayPerSecond;
        cfg.CalmSpeedMin = profile.CalmSpeedMin;
        cfg.CalmSpeedMax = profile.CalmSpeedMax;
        cfg.MaxDashes = profile.MaxDashes + modifier.MaxDashesDelta;
        cfg.DashTelegraphSeconds = profile.DashTelegraphSeconds;
        cfg.DownChance = modifier.DownChance ?? 0.5;
        cfg.BiteWindowSeconds = FishingRules.BiteWindowSeconds;
        return cfg;
    }

    private static void ApplyCommon(FishConfig cfg, FishSpecies fish)
    {
        cfg.Id = fish.Id;
        cfg.DisplayName = fish.DisplayName;
        cfg.Description = fish.Description;
        cfg.SpritePath = fish.SpritePath;
        cfg.Difficulty = fish.Difficulty;
        cfg.BasePrice = fish.Price.Normal;
        cfg.SilverPrice = fish.Price.Silver;
        cfg.GoldPrice = fish.Price.Gold;
        cfg.IridiumPrice = fish.Price.Iridium;
        cfg.Behavior = fish.IsDirect ? "" : fish.Behavior;
        cfg.Category = fish.Category;
        cfg.Profile = fish.Profile;
        cfg.QualityRule = fish.QualityRule;
        cfg.IsDirect = fish.IsDirect;
        cfg.SizeMinCm = fish.SizeMinCm;
        cfg.SizeMaxCm = fish.SizeMaxCm;
    }

    private static void ValidateIdentity(FishSpecies fish)
    {
        if (string.IsNullOrWhiteSpace(fish.Id))
            throw new InvalidOperationException("鱼种 Id 不能为空");
        if (string.IsNullOrWhiteSpace(fish.DisplayName))
            throw new InvalidOperationException($"鱼种 {fish.Id} 缺少名称");
        if (!FishingRules.IsValidWeather(fish.Weather))
            throw new InvalidOperationException($"鱼种 {fish.Id} 的天气条件无效：{fish.Weather}");
        foreach (AvailabilityWindow window in fish.Windows)
        {
            if (window.StartMinute < FishingRules.DayStartClockMinute
                || window.EndMinute > FishingRules.DayEndTimelineMinute
                || window.StartMinute >= window.EndMinute)
                throw new InvalidOperationException($"鱼种 {fish.Id} 的可钓时段超出游戏日范围或起点不早于终点");
        }
    }

    /// <summary>直收类单独校验：不检查遛鱼参数，只要求固定普通品质、无尺寸且普通价有效。</summary>
    private static void ValidateDirect(FishSpecies fish)
    {
        if (fish.Profile != FishProfiles.Direct)
            throw new InvalidOperationException($"直收鱼种 {fish.Id} 的难度档位必须是 direct，实际为 {fish.Profile}");
        if (fish.QualityRule != QualityRules.NormalOnly)
            throw new InvalidOperationException($"直收鱼种 {fish.Id} 的品质规则必须是 normal_only，实际为 {fish.QualityRule}");
        if (fish.Difficulty != 0)
            throw new InvalidOperationException($"直收鱼种 {fish.Id} 不应配置难度分值：{fish.Difficulty}");
        if (fish.SizeMinCm != 0 || fish.SizeMaxCm != 0)
            throw new InvalidOperationException($"直收鱼种 {fish.Id} 不应有尺寸：{fish.SizeMinCm}–{fish.SizeMaxCm}");
        if (fish.Price.Normal <= 0)
            throw new InvalidOperationException($"直收鱼种 {fish.Id} 缺少有效的普通售价");
        if (fish.HasWaitOverride)
            throw new InvalidOperationException($"直收鱼种 {fish.Id} 不应配置等待覆盖，等待由难度档位决定");
    }

    private static void ValidateFight(FishSpecies fish)
    {
        if (fish.QualityRule != QualityRules.Rod)
            throw new InvalidOperationException($"遛鱼鱼种 {fish.Id} 的品质规则必须是 rod，实际为 {fish.QualityRule}");
        if (!FishingRules.Profiles.TryGetValue(fish.Profile, out DifficultyProfile? profile) || fish.Profile == FishProfiles.Direct)
            throw new InvalidOperationException($"鱼种 {fish.Id} 的难度档位无效：{fish.Profile}");
        if (fish.Difficulty <= 0 || fish.Difficulty > profile.MaxDifficulty
            || FishingRules.ProfileForDifficulty(fish.Difficulty) != fish.Profile)
            throw new InvalidOperationException(
                $"鱼种 {fish.Id} 的难度分值 {fish.Difficulty} 与档位 {fish.Profile} 不匹配（上限 {profile.MaxDifficulty}）");
        if (!FishingRules.BehaviorModifiers.ContainsKey(fish.Behavior))
            throw new InvalidOperationException($"鱼种 {fish.Id} 的行为标签无效：{fish.Behavior}");
        if (fish.Price.Normal <= 0 || fish.Price.Silver <= 0 || fish.Price.Gold <= 0 || fish.Price.Iridium <= 0)
            throw new InvalidOperationException($"鱼种 {fish.Id} 缺少完整四档售价");
        if (fish.SizeMinCm <= 0 || fish.SizeMaxCm < fish.SizeMinCm)
            throw new InvalidOperationException($"鱼种 {fish.Id} 的尺寸配置无效：{fish.SizeMinCm}–{fish.SizeMaxCm}");
        if (fish.HasWaitOverride
            && (fish.WaitMinSeconds <= 0 || fish.WaitMaxSeconds <= 0 || fish.WaitMaxSeconds < fish.WaitMinSeconds))
            throw new InvalidOperationException($"鱼种 {fish.Id} 的等待覆盖配置无效：{fish.WaitMinSeconds}–{fish.WaitMaxSeconds}");
    }
}
