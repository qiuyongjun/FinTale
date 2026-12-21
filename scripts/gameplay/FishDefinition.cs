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

    [ExportGroup("遛鱼-初始")]
    [Export] public double FightInitialProgress { get; set; }
    [Export] public double FightInitialTension { get; set; }
    [Export] public double HookProtectionSeconds { get; set; }

    [ExportGroup("遛鱼-张力")]
    [Export] public double ReelTensionGain { get; set; }
    [Export] public double ReleaseTensionDecay { get; set; }
    [Export] public double PullTensionGainHolding { get; set; }
    [Export] public double PullTensionGainReleasing { get; set; }
    [Export] public double DangerThreshold { get; set; }
    [Export] public double DangerGraceSeconds { get; set; }
    [Export] public double SlackThreshold { get; set; }
    [Export] public double SlackProgressLossPerSecond { get; set; }
    [Export] public double SlackLimitSeconds { get; set; }

    [ExportGroup("遛鱼-进度")]
    [Export] public double ProgressGainPerSecond { get; set; }
    [Export] public double ProgressGainPullSlowdown { get; set; }

    [ExportGroup("鱼行为")]
    [Export] public double CalmPull { get; set; }
    [Export] public double PullStrength { get; set; }
    [Export] public double PullIntervalMin { get; set; }
    [Export] public double PullIntervalMax { get; set; }
    [Export] public double PullDurationMin { get; set; }
    [Export] public double PullDurationMax { get; set; }
    [Export] public double DashStrength { get; set; }
    [Export] public double DashFirstDelayMin { get; set; }
    [Export] public double DashFirstDelayMax { get; set; }
    [Export] public double DashIntervalMin { get; set; }
    [Export] public double DashIntervalMax { get; set; }
    [Export] public double DashDurationMin { get; set; }
    [Export] public double DashDurationMax { get; set; }
    [Export] public double DashTelegraphSeconds { get; set; }
    [Export] public int MaxDashes { get; set; }

    [ExportGroup("通用")]
    [Export] public double MaxStepSeconds { get; set; }

    public FishConfig ToConfig()
    {
        if (string.IsNullOrEmpty(DisplayName) || WaitMaxSeconds <= 0 || BiteWindowSeconds <= 0 || ProgressGainPerSecond <= 0 || MaxStepSeconds <= 0)
            throw new System.InvalidOperationException($"FishDefinition 配置不完整（{ResourcePath}）：请检查 Id/DisplayName 与各数值字段是否已填写");

        return new FishConfig
        {
            Id = Id,
            DisplayName = DisplayName,
            WaitMinSeconds = WaitMinSeconds,
            WaitMaxSeconds = WaitMaxSeconds,
            BiteWindowSeconds = BiteWindowSeconds,
            ResultDisplaySeconds = ResultDisplaySeconds,
            FightInitialProgress = FightInitialProgress,
            FightInitialTension = FightInitialTension,
            HookProtectionSeconds = HookProtectionSeconds,
            ReelTensionGain = ReelTensionGain,
            ReleaseTensionDecay = ReleaseTensionDecay,
            PullTensionGainHolding = PullTensionGainHolding,
            PullTensionGainReleasing = PullTensionGainReleasing,
            DangerThreshold = DangerThreshold,
            DangerGraceSeconds = DangerGraceSeconds,
            SlackThreshold = SlackThreshold,
            SlackProgressLossPerSecond = SlackProgressLossPerSecond,
            SlackLimitSeconds = SlackLimitSeconds,
            ProgressGainPerSecond = ProgressGainPerSecond,
            ProgressGainPullSlowdown = ProgressGainPullSlowdown,
            CalmPull = CalmPull,
            PullStrength = PullStrength,
            PullIntervalMin = PullIntervalMin,
            PullIntervalMax = PullIntervalMax,
            PullDurationMin = PullDurationMin,
            PullDurationMax = PullDurationMax,
            DashStrength = DashStrength,
            DashFirstDelayMin = DashFirstDelayMin,
            DashFirstDelayMax = DashFirstDelayMax,
            DashIntervalMin = DashIntervalMin,
            DashIntervalMax = DashIntervalMax,
            DashDurationMin = DashDurationMin,
            DashDurationMax = DashDurationMax,
            DashTelegraphSeconds = DashTelegraphSeconds,
            MaxDashes = MaxDashes,
            MaxStepSeconds = MaxStepSeconds,
        };
    }
}
