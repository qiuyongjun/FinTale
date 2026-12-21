using FinTale.Fishing;
using Godot;

namespace FinTale.Gameplay;

/// <summary>
/// 鱼种配置（Godot Resource，存放在 data/*.tres）。
/// gameplay 层负责拼装成纯逻辑用的 FishConfig，fishing 核心不依赖 Godot 类型。
/// 数值必填：缺失时 ToConfig 会抛异常，避免静默使用全 0 配置。
/// </summary>
[GlobalClass]
public partial class FishDefinition : Resource
{
    [Export] public string Id { get; set; } = "";
    [Export] public string DisplayName { get; set; } = "";

    [ExportGroup("等待与鱼讯")]
    [Export] public double WaitMinSeconds { get; set; }
    [Export] public double WaitMaxSeconds { get; set; }
    [Export] public double BiteWindowSeconds { get; set; }
    [Export] public double ResultDisplaySeconds { get; set; }

    [ExportGroup("抛竿")]
    [Export] public double CastChargeSeconds { get; set; }
    [Export] public double CastFlightSeconds { get; set; }
    [Export] public double MinCastPowerT { get; set; }

    [ExportGroup("遛鱼-升降条")]
    [Export] public double FightInitialProgress { get; set; }
    [Export] public double FightInitialBar { get; set; }
    [Export] public double FightInitialFish { get; set; }
    [Export] public double BarHalfHeight { get; set; }
    [Export] public double FishHalfHeight { get; set; }
    [Export] public double BarRiseSpeed { get; set; }
    [Export] public double BarFallSpeed { get; set; }
    [Export] public double ProgressGainPerSecond { get; set; }
    [Export] public double ProgressDecayPerSecond { get; set; }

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

    public FishConfig ToConfig()
    {
        if (string.IsNullOrEmpty(DisplayName) || WaitMaxSeconds <= 0 || BiteWindowSeconds <= 0
            || CastChargeSeconds <= 0 || CastFlightSeconds <= 0 || MinCastPowerT < 0 || MinCastPowerT >= 1
            || ProgressGainPerSecond <= 0 || ProgressDecayPerSecond <= 0 || BarHalfHeight <= 0 || MaxStepSeconds <= 0)
            throw new System.InvalidOperationException($"FishDefinition 配置不完整（{ResourcePath}）：请检查 Id/DisplayName 与各数值字段是否已填写");

        return new FishConfig
        {
            Id = Id,
            DisplayName = DisplayName,
            WaitMinSeconds = WaitMinSeconds,
            WaitMaxSeconds = WaitMaxSeconds,
            BiteWindowSeconds = BiteWindowSeconds,
            ResultDisplaySeconds = ResultDisplaySeconds,
            CastChargeSeconds = CastChargeSeconds,
            CastFlightSeconds = CastFlightSeconds,
            MinCastPowerT = MinCastPowerT,
            FightInitialProgress = FightInitialProgress,
            FightInitialBar = FightInitialBar,
            FightInitialFish = FightInitialFish,
            BarHalfHeight = BarHalfHeight,
            FishHalfHeight = FishHalfHeight,
            BarRiseSpeed = BarRiseSpeed,
            BarFallSpeed = BarFallSpeed,
            ProgressGainPerSecond = ProgressGainPerSecond,
            ProgressDecayPerSecond = ProgressDecayPerSecond,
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
}
