namespace FinTale.Fishing;

/// <summary>
/// 一种鱼的完整参数（纯数据，不依赖 Godot）。时长单位为秒，位置与进度归一化到 [0,1]。
/// 抛竿：按住蓄力（力度条来回摆动），松开锁定力度抛竿；力度越大抛得越远。
/// 遛鱼为星露谷式升降条：按住让接鱼条上浮、松开下沉，接鱼条与鱼标记重叠时进度上升、否则下降。
/// 运行时由 data/*.tres（Gameplay.FishDefinition）加载后转换而来；这里的默认值即首版调参值。
/// </summary>
public sealed class FishConfig
{
    /// <summary>满力阈值：仅用于力度条 MAX 提示与最远落点，不参与品质。</summary>
    public const double MaxCastThreshold = 0.99;
    public string Id = "";
    public string DisplayName = "";
    public string Description = "";
    public string SpritePath = "";
    public int Difficulty;
    public int BasePrice;
    public int SilverPrice;
    public int GoldPrice;
    public int IridiumPrice;
    public string Behavior = "mixed";

    // 鱼种资料与抽取/品质规则（图鉴、抽取、难度预设共用）
    public string Category = FishCategories.Common;
    public string Profile = FishProfiles.Easy;
    public string QualityRule = QualityRules.Rod;
    /// <summary>直收类：鱼讯后抬竿直接成功，跳过遛鱼，固定普通品质且无尺寸。</summary>
    public bool IsDirect;
    /// <summary>鱼平移时向下的概率：默认 0.5，下坠型 0.65，漂浮型 0.35。</summary>
    public double DownChance = 0.5;
    public int SizeMinCm;
    public int SizeMaxCm;

    // 等待与鱼讯（等待、鱼讯窗口与初始进度引用 FishingRules 生成表，避免与配置草案重复维护）
    public double WaitMinSeconds = FishingRules.Profiles[FishProfiles.Easy].WaitMinSeconds;
    public double WaitMaxSeconds = FishingRules.Profiles[FishProfiles.Easy].WaitMaxSeconds;
    public double BiteWindowSeconds = FishingRules.BiteWindowSeconds;
    public double ResultDisplaySeconds = 2.5;

    // 抛竿：按住蓄力（力度条来回摆动），松开锁定力度抛竿；力度越大抛得越远
    public double CastChargeSeconds = 0.8;        // 蓄力条单程摆动时间：力度 0→满 或 满→0 所需秒数
    public double CastMaxHoldSeconds = 0.05;      // 蓄力到满后在峰值停留的时间：越长越容易命中 MAX
    public double CastFlightSeconds = 0.45;       // 抛竿后浮标飞行时间
    public double MinCastPowerT = 0.15;           // 最小落点距离比例（轻点也至少抛到近岸水面）

    // 遛鱼：升降条（量程坐标 0=底，1=顶）
    public double FightInitialProgress = FishingRules.InitialProgress;    // 初始捕获进度
    public double FightInitialBar = 0.5;          // 接鱼条初始中心位置
    public double FightInitialFish = 0.5;         // 鱼初始位置
    public double BarHalfHeight = 0.11;           // 接鱼条半高
    public double FishHalfHeight = 0.045;         // 鱼标记半高（与接鱼条半高相加为重叠容差）
    public double BarRiseSpeed = 0.72;            // 按住：接鱼条每秒上升（量程/秒）
    public double BarFallSpeed = 0.64;            // 松开：接鱼条每秒下沉（量程/秒）
    public double ProgressGainPerSecond = 0.075;  // 重叠时每秒进度增长
    public double ProgressDecayPerSecond = 0.10;  // 未重叠时每秒进度流失

    // 遛鱼后期：进度接近满时鱼越挣扎，逐步加快其运动时间线；难度越高的鱼可配越大
    public double LateFightStartProgress = 0.6;   // 进度超过该值后开始逐步加压
    public double LateFightSpeedBoost = 0.35;     // 进度到满时鱼运动速度最大提升比例（0=不提升）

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

/// <summary>只在成功时生成，保留本次渔获对应的品质、价格与长度（无尺寸条目为 0）。</summary>
public sealed record FishCatch(string Id, string Name, string Description, string SpritePath,
    int Difficulty, string Quality, int Price, int LengthCm = 0)
{
    /// <summary>
    /// 按鱼竿概率表、0–99 随机点数和完美标记生成渔获；品质逻辑由 QualityCalculator 独立计算，
    /// 不再受落点距离或 MAX 影响。直收类固定普通品质与普通价；长度由独立随机序列生成后传入。
    /// </summary>
    public static FishCatch Create(FishConfig fish, string rod, int roll, bool perfect, int lengthCm = 0)
    {
        var (quality, price) = QualityCalculator.Resolve(fish, rod, roll, perfect);
        return new(fish.Id, fish.DisplayName, fish.Description, fish.SpritePath, fish.Difficulty,
            quality, price, lengthCm);
    }
}
