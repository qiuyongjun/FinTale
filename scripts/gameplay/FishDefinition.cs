using System;
using System.Collections.Generic;
using FinTale.Fishing;
using Godot;

namespace FinTale.Gameplay;

/// <summary>
/// 鱼种配置（Godot Resource，存放在 data/fish_&lt;id&gt;.tres）。
/// 新鱼只维护资料、难度档位与行为，遛鱼参数由 DifficultyPresets 按难度预设派生；
/// 鲤鱼、鲢鱼设置 FightOverride 后沿用资源内的完整遛鱼参数（保留原手感）；
/// 直收类（藻类、凝胶）走单独校验，不要求遛鱼参数。
/// </summary>
[GlobalClass]
public partial class FishDefinition : Resource
{
    [Export] public string Id { get; set; } = "";
    [Export] public string DisplayName { get; set; } = "";
    [Export] public string Description { get; set; } = "";
    [Export] public string SpritePath { get; set; } = "";
    [Export] public int BasePrice { get; set; }
    [Export] public int SilverPrice { get; set; }
    [Export] public int GoldPrice { get; set; }
    [Export] public int IridiumPrice { get; set; }

    [ExportGroup("图鉴与抽取")]
    [Export] public string Category { get; set; } = FishCategories.Common;
    [Export] public string Mode { get; set; } = FishModes.Fight;
    [Export] public int Difficulty { get; set; }
    [Export] public string Profile { get; set; } = FishProfiles.Easy;
    [Export] public string Behavior { get; set; } = "mixed";
    [Export] public string QualityRule { get; set; } = QualityRules.Rod;
    [Export] public string SourceId { get; set; } = "";
    [Export] public int SizeMinCm { get; set; }
    [Export] public int SizeMaxCm { get; set; }
    /// <summary>前置钓获：空表示无前置；填本场景内需先钓到的鱼种 Id（二代）。</summary>
    [Export] public string RequiresCatch { get; set; } = "";
    [Export] public string AvailabilityWeather { get; set; } = FishingWeather.Any;
    /// <summary>可钓时段文本 "HH:mm-HH:mm"，可多段；为空表示全天。</summary>
    [Export] public string[] AvailabilityWindows { get; set; } = Array.Empty<string>();
    /// <summary>为 true 时沿用本资源内的完整遛鱼/抛竿参数，不套用难度档位与行为修正（鲤鱼、鲢鱼）。</summary>
    [Export] public bool FightOverride { get; set; }

    [ExportGroup("等待与鱼讯")]
    [Export] public double WaitMinSeconds { get; set; }
    [Export] public double WaitMaxSeconds { get; set; }
    [Export] public double BiteWindowSeconds { get; set; }
    [Export] public double ResultDisplaySeconds { get; set; }

    [ExportGroup("抛竿")]
    [Export] public double CastChargeSeconds { get; set; }
    [Export] public double CastMaxHoldSeconds { get; set; } = 0.05;
    [Export] public double CastFlightSeconds { get; set; }
    [Export] public double MinCastPowerT { get; set; }

    [ExportGroup("遛鱼-升降条")]
    [Export] public double FightInitialProgress { get; set; }
    [Export] public double FightInitialBar { get; set; }
    [Export] public double FightInitialFish { get; set; }
    [Export] public double FishHalfHeight { get; set; }
    [Export] public double BarRiseSpeed { get; set; }
    [Export] public double BarFallSpeed { get; set; }
    [Export] public double ProgressGainPerSecond { get; set; }
    [Export] public double ProgressDecayPerSecond { get; set; }

    [ExportGroup("遛鱼-后期加压")]
    [Export] public double LateFightStartProgress { get; set; } = 0.6;
    [Export] public double LateFightSpeedBoost { get; set; } = 0.35;

    [ExportGroup("鱼行为-平稳游动")]
    [Export] public double FishMargin { get; set; }
    [Export] public double CalmSpeedMin { get; set; }
    [Export] public double CalmSpeedMax { get; set; }
    [Export] public double CalmPauseMin { get; set; }
    [Export] public double CalmPauseMax { get; set; }
    [Export] public double CalmMoveMin { get; set; }
    [Export] public double CalmMoveMax { get; set; }

    [ExportGroup("鱼行为-周期拉扯")]
    [Export] public double PullIntervalMin { get; set; }
    [Export] public double PullIntervalMax { get; set; }
    [Export] public double PullBurstAmplitude { get; set; }
    [Export] public double PullBurstStepSeconds { get; set; }
    [Export] public int PullBurstStepsMin { get; set; }
    [Export] public int PullBurstStepsMax { get; set; }

    [ExportGroup("鱼行为-冲刺")]
    [Export] public double DashTelegraphSeconds { get; set; }
    [Export] public double DashFirstDelayMin { get; set; }
    [Export] public double DashFirstDelayMax { get; set; }
    [Export] public double DashIntervalMin { get; set; }
    [Export] public double DashIntervalMax { get; set; }
    [Export] public double DashSpeed { get; set; }
    [Export] public int MaxDashes { get; set; }

    [ExportGroup("通用")]
    [Export] public double MaxStepSeconds { get; set; }

    /// <summary>转为图鉴/抽取/品质共用的纯 C# 鱼种资料。</summary>
    public FishSpecies ToSpecies()
    {
        var windows = new List<AvailabilityWindow>();
        foreach (string raw in AvailabilityWindows ?? Array.Empty<string>())
        {
            try
            {
                windows.Add(AvailabilityWindow.Parse(raw));
            }
            catch (FormatException ex)
            {
                throw new InvalidOperationException($"FishDefinition 时间窗口无效（{Id}）：{ex.Message}");
            }
        }

        return new FishSpecies
        {
            Id = Id,
            DisplayName = DisplayName,
            Description = Description,
            SpritePath = SpritePath,
            Category = Category,
            Mode = Mode,
            Difficulty = Difficulty,
            Profile = Profile,
            Behavior = Behavior,
            QualityRule = QualityRule,
            Price = new FishPrice
            {
                Normal = BasePrice,
                Silver = SilverPrice,
                Gold = GoldPrice,
                Iridium = IridiumPrice,
            },
            SizeMinCm = SizeMinCm,
            SizeMaxCm = SizeMaxCm,
            RequiresCatch = RequiresCatch ?? "",
            Weather = AvailabilityWeather,
            Windows = windows,
            WaitMinSeconds = WaitMinSeconds,
            WaitMaxSeconds = WaitMaxSeconds,
            SourceId = SourceId,
        };
    }

    /// <summary>转为钓鱼核心配置：直收类与派生鱼种走难度预设，完整覆写条目直接读取资源参数。</summary>
    public FishConfig ToConfig()
    {
        FishSpecies species = ToSpecies();
        if (!FightOverride)
            return DifficultyPresets.BuildConfig(species);

        ValidateOverride(species);
        return new FishConfig
        {
            Id = Id,
            DisplayName = DisplayName,
            Description = Description,
            SpritePath = SpritePath,
            Difficulty = Difficulty,
            BasePrice = BasePrice,
            SilverPrice = SilverPrice,
            GoldPrice = GoldPrice,
            IridiumPrice = IridiumPrice,
            Behavior = Behavior,
            Category = Category,
            Profile = Profile,
            QualityRule = QualityRule,
            IsDirect = false,
            DownChance = 0.5,
            SizeMinCm = SizeMinCm,
            SizeMaxCm = SizeMaxCm,
            WaitMinSeconds = WaitMinSeconds,
            WaitMaxSeconds = WaitMaxSeconds,
            BiteWindowSeconds = BiteWindowSeconds,
            ResultDisplaySeconds = ResultDisplaySeconds,
            CastChargeSeconds = CastChargeSeconds,
            CastMaxHoldSeconds = CastMaxHoldSeconds,
            CastFlightSeconds = CastFlightSeconds,
            MinCastPowerT = MinCastPowerT,
            FightInitialProgress = FightInitialProgress,
            FightInitialBar = FightInitialBar,
            FightInitialFish = FightInitialFish,
            FishHalfHeight = FishHalfHeight,
            BarRiseSpeed = BarRiseSpeed,
            BarFallSpeed = BarFallSpeed,
            ProgressGainPerSecond = ProgressGainPerSecond,
            ProgressDecayPerSecond = ProgressDecayPerSecond,
            LateFightStartProgress = LateFightStartProgress,
            LateFightSpeedBoost = LateFightSpeedBoost,
            FishMargin = FishMargin,
            CalmSpeedMin = CalmSpeedMin,
            CalmSpeedMax = CalmSpeedMax,
            CalmPauseMin = CalmPauseMin,
            CalmPauseMax = CalmPauseMax,
            CalmMoveMin = CalmMoveMin,
            CalmMoveMax = CalmMoveMax,
            PullIntervalMin = PullIntervalMin,
            PullIntervalMax = PullIntervalMax,
            PullBurstAmplitude = PullBurstAmplitude,
            PullBurstStepSeconds = PullBurstStepSeconds,
            PullBurstStepsMin = PullBurstStepsMin,
            PullBurstStepsMax = PullBurstStepsMax,
            DashTelegraphSeconds = DashTelegraphSeconds,
            DashFirstDelayMin = DashFirstDelayMin,
            DashFirstDelayMax = DashFirstDelayMax,
            DashIntervalMin = DashIntervalMin,
            DashIntervalMax = DashIntervalMax,
            DashSpeed = DashSpeed,
            MaxDashes = MaxDashes,
            MaxStepSeconds = MaxStepSeconds,
        };
    }

    /// <summary>完整覆写条目（鲤鱼、鲢鱼）需要资源内全部遛鱼参数齐全，并且资料与遛鱼模式一致。</summary>
    private void ValidateOverride(FishSpecies species)
    {
        if (species.IsDirect || species.Profile == FishProfiles.Direct || species.QualityRule != QualityRules.Rod)
            throw new InvalidOperationException($"FishDefinition 完整覆写仅用于遛鱼条目（{ResourcePath}）");
        if (string.IsNullOrWhiteSpace(Id) || string.IsNullOrWhiteSpace(DisplayName)
            || !FishingRules.IsValidWeather(species.Weather)
            || !FishingRules.Profiles.TryGetValue(species.Profile, out DifficultyProfile? profile)
            || species.Difficulty <= 0 || species.Difficulty > profile.MaxDifficulty
            || FishingRules.ProfileForDifficulty(species.Difficulty) != species.Profile
            || !FishingRules.BehaviorModifiers.ContainsKey(species.Behavior)
            || BasePrice <= 0 || SilverPrice <= 0 || GoldPrice <= 0 || IridiumPrice <= 0
            || species.SizeMinCm <= 0 || species.SizeMaxCm < species.SizeMinCm
            || WaitMaxSeconds <= 0 || WaitMinSeconds < 0 || WaitMinSeconds > WaitMaxSeconds
            || BiteWindowSeconds <= 0 || CastChargeSeconds <= 0 || CastMaxHoldSeconds < 0 || CastFlightSeconds <= 0
            || MinCastPowerT < 0 || MinCastPowerT >= 1 || ProgressGainPerSecond <= 0 || ProgressDecayPerSecond <= 0
            || FishHalfHeight <= 0 || BarRiseSpeed <= 0 || BarFallSpeed <= 0
            || LateFightStartProgress < 0 || LateFightStartProgress >= 1 || LateFightSpeedBoost < 0
            || FishMargin <= 0 || FishMargin >= 0.5
            || PullBurstStepsMin < 1 || PullBurstStepsMax < PullBurstStepsMin
            || MaxStepSeconds <= 0 || DashSpeed <= 0 || MaxDashes < 0)
            throw new InvalidOperationException($"FishDefinition 配置不完整（{ResourcePath}）：请检查 Id/DisplayName、难度档位、价格、尺寸与各数值字段是否已正确填写");
    }
}
