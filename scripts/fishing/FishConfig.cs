namespace FinTale.Fishing;

/// <summary>
/// 一种鱼的完整参数（纯数据，不依赖 Godot）。时长单位一律为秒，张力与进度归一化到 [0,1]。
/// 运行时由 data/*.tres（Gameplay.FishDefinition）加载后转换而来；这里的默认值即首版调参值。
/// </summary>
public sealed class FishConfig
{
    public string Id = "";
    public string DisplayName = "";

    // 等待与鱼讯
    public double WaitMinSeconds = 60;
    public double WaitMaxSeconds = 180;
    public double BiteWindowSeconds = 7;
    public double ResultDisplaySeconds = 2.5;

    // 遛鱼：初始值与抬竿保护期
    public double FightInitialProgress = 0.15;
    public double FightInitialTension = 0.35;
    public double HookProtectionSeconds = 1.2;

    // 遛鱼：张力模型（pull 为鱼的当前拉力，0..1）
    public double ReelTensionGain = 0.45;          // 按住收线：每秒升张力
    public double ReleaseTensionDecay = 0.40;      // 松开卸力：每秒降张力
    public double PullTensionGainHolding = 0.60;   // 鱼发力时按住：额外升张力/秒（× pull）
    public double PullTensionGainReleasing = 0.45; // 鱼发力时松开：仍升张力/秒（× pull）
    public double DangerThreshold = 0.85;          // 危险区起点
    public double DangerGraceSeconds = 1.0;        // 危险张力持续多久断线
    public double SlackThreshold = 0.15;           // 低张力区上限
    public double SlackProgressLossPerSecond = 0.06; // 低张力时每秒损失进度
    public double SlackLimitSeconds = 5.0;         // 低张力持续多久脱钩

    // 遛鱼：进度
    public double ProgressGainPerSecond = 0.22;    // 按住收线时的进度增速
    public double ProgressGainPullSlowdown = 0.5;  // 鱼发力时收线进度衰减比例（× pull）

    // 鱼行为：基础拉力 + 周期拉扯 + 带预警的冲刺
    public double CalmPull = 0.15;
    public double PullStrength = 0.55;
    public double PullIntervalMin = 3.5;
    public double PullIntervalMax = 5.5;
    public double PullDurationMin = 1.0;
    public double PullDurationMax = 1.5;
    public double DashStrength = 1.0;
    public double DashFirstDelayMin = 3.5;
    public double DashFirstDelayMax = 7.0;
    public double DashIntervalMin = 5.0;
    public double DashIntervalMax = 8.0;
    public double DashDurationMin = 1.6;
    public double DashDurationMax = 2.2;
    public double DashTelegraphSeconds = 0.7;
    public int MaxDashes = 3;

    // 单次推进的步长上限：超过按中断丢弃（休眠等大间隔不能直接推进玩法）
    public double MaxStepSeconds = 0.1;
}
