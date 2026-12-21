namespace FinTale.Fishing;

/// <summary>
/// 一种鱼的完整参数（纯数据，不依赖 Godot）。时长单位为秒，位置与进度归一化到 [0,1]。
/// 遛鱼为星露谷式升降条：按住让接鱼条上浮、松开下沉，接鱼条与鱼标记重叠时进度上升、否则下降。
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

    // 抛竿：按住蓄力，松开抛竿；力度越大抛得越远
    public double CastChargeSeconds = 1.1;        // 蓄力到满力度所需时间
    public double CastFlightSeconds = 0.45;       // 抛竿后浮标飞行时间
    public double MinCastPowerT = 0.15;           // 最小落点距离比例（轻点也至少抛到近岸水面）

    // 遛鱼：升降条（量程坐标 0=底，1=顶）
    public double FightInitialProgress = 0.25;    // 初始捕获进度
    public double FightInitialBar = 0.5;          // 接鱼条初始中心位置
    public double FightInitialFish = 0.5;         // 鱼初始位置
    public double BarHalfHeight = 0.11;           // 接鱼条半高
    public double FishHalfHeight = 0.045;         // 鱼标记半高（与接鱼条半高相加为重叠容差）
    public double BarRiseSpeed = 0.72;            // 按住：接鱼条每秒上升（量程/秒）
    public double BarFallSpeed = 0.64;            // 松开：接鱼条每秒下沉（量程/秒）
    public double ProgressGainPerSecond = 0.075;  // 重叠时每秒进度增长
    public double ProgressDecayPerSecond = 0.10;  // 未重叠时每秒进度流失

    // 鱼行为（量程坐标 0..1）
    public double FishMargin = 0.10;              // 鱼活动范围距顶/底的留边
    public double CalmSpeedMin = 0.30;            // 平稳游动速度
    public double CalmSpeedMax = 0.42;
    public double CalmPauseMin = 0.15;            // 到达目标后的短暂停留
    public double CalmPauseMax = 0.45;
    public double CalmMoveMin = 0.12;             // 单次平稳移动的距离
    public double CalmMoveMax = 0.34;
    public double PullIntervalMin = 3.0;          // 周期拉扯（连续小幅快速抖动）间隔
    public double PullIntervalMax = 5.0;
    public double PullBurstAmplitude = 0.10;      // 拉扯单次抖动幅度
    public double PullBurstStepSeconds = 0.22;    // 拉扯单次抖动时长
    public int PullBurstStepsMin = 3;             // 一次拉扯的抖动次数
    public int PullBurstStepsMax = 5;
    public double DashTelegraphSeconds = 0.7;     // 冲刺前预警时长
    public double DashFirstDelayMin = 3.0;        // 首次冲刺延迟
    public double DashFirstDelayMax = 5.5;
    public double DashIntervalMin = 4.5;          // 冲刺间隔
    public double DashIntervalMax = 7.5;
    public double DashSpeed = 1.5;                // 冲刺速度（量程/秒）
    public int MaxDashes = 3;

    // 单次推进的步长上限：超过按中断丢弃（休眠等大间隔不能直接推进玩法）
    public double MaxStepSeconds = 0.1;
}
