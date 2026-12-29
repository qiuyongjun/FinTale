using System;

namespace FinTale.Fishing;

public enum FishingPhase
{
    Idle,
    Charging,
    Casting,
    Waiting,
    Bite,
    Fighting,
    Result,
}

public enum FailureReason
{
    None,
    MissedBite,
    HookOff,
}

/// <summary>
/// 钓鱼流程核心状态机（纯 C#，不依赖 Godot）：
/// 待机 → 蓄力（按住，力度在 0~1 间来回摆动）→ 抛竿飞行（松开瞬间锁定力度并抽鱼，力度越大越远）→ 等待 → 鱼讯 → 遛鱼（星露谷式升降条）→ 结算 → 待机。
/// 遛鱼：按住主按钮接鱼条上浮、松开下沉；接鱼条与鱼标记重叠时进度上升，否则下降；进度满成功、耗尽脱钩。
/// 直收类（藻类、凝胶）鱼讯抬竿后直接成功结算，跳过遛鱼；品质按鱼竿概率表与完美标记计算，使用独立随机序列。
/// 后期加压：进度超过 LateFightStartProgress 后鱼的运动时间线逐步加速（只升不降），越难的鱼配置的加速越大。
/// 无暂停/暂挂：人离开后鱼会跑，回来重新抛竿即可。
/// 时间单位为秒；单次 Advance 超过 MaxStepSeconds 的部分按中断丢弃（休眠等大间隔不直接推进玩法）。
/// </summary>
public sealed class FishingSession
{
    private FishConfig _cfg;
    private readonly Func<CastDrawRequest, FishDrawResult>? _drawFish;
    private bool _perfect;
    private readonly Random _rng;
    private readonly Random _qualityRng;
    private readonly Random _lengthRng;

    private double _phaseTime;
    private double _waitDuration;
    private double _chargePower;
    private double _lastCastPower;
    private double _castDistanceT;
    private double _progress;
    private double _barCenter;
    private double _behaviorClock;
    private double _latePressure;
    private FishBehavior? _behavior;
    private FailureReason _failure = FailureReason.None;
    private int _floatLevel;

    // 抛竿与蓄力参数取会话创建时的基准配置，不随上一竿抽中的鱼种变化；
    // 否则下一竿蓄力速度与落点映射会沿用上一竿鱼的参数。
    private readonly double _castChargeSeconds;
    private readonly double _castMaxHoldSeconds;
    private readonly double _castFlightSeconds;
    private readonly double _minCastPowerT;
    private readonly double _maxStepSeconds;

    public int Seed { get; }
    /// <summary>当前装备，松手后本次品质使用 CastRod。</summary>
    public string Rod { get; private set; } = FishingRods.Default;
    private FishingRods.Tier _castTier;
    /// <summary>下一竿使用的浮漂等级；越界时夹取到最高档，避免绘制与碰撞读取无效索引。</summary>
    public int FloatLevel
    {
        get => _floatLevel;
        set => _floatLevel = Math.Clamp(value, 0, Tackle.Floats.Count - 1);
    }
    public int CastFloatLevel { get; private set; }
    private bool _universalBait;
    public string CastRod => _castTier.Id;

    /// <summary>等鱼时也能购物，换竿只影响下一次抛竿。</summary>
    public void EquipRod(string rod)
    {
        Rod = FishingRods.Find(rod)?.Id ?? throw new ArgumentException("未知鱼竿", nameof(rod));
    }
    /// <summary>最近一竿松手时的抽鱼请求（原始力度与力度分区）；取消蓄力不产生请求。</summary>
    public CastDrawRequest? LastDrawRequest { get; private set; }
    /// <summary>最近一次松手抽鱼失败的原因（用于提示换力度或记录配置错误）。</summary>
    public string? LastDrawError { get; private set; }
    public bool LastDrawConfigError { get; private set; }
    /// <summary>每次成功结算时触发一次（遛鱼成功与直收成功都只触发一次）。</summary>
    public event Action<FishCatch>? CatchSettled;
    public FishingPhase Phase { get; private set; } = FishingPhase.Idle;
    public FailureReason Failure => _failure;
    public bool IsSuccess => Phase == FishingPhase.Result && _failure == FailureReason.None;
    public double Progress => _progress;
    public double BarCenter => _barCenter;
    // 条长只取决于抛竿时的鱼竿与浮漂，画面、碰撞和边界共用同一尺寸。
    public double BarHalfHeight => Tackle.HalfHeight(_castTier, CastFloatLevel);
    public double FishPosition => _behavior?.Position ?? _cfg.FightInitialFish;
    public double FishHalfHeight => _cfg.FishHalfHeight;
    public bool IsTelegraphing => Phase == FishingPhase.Fighting && _behavior != null && _behavior.IsTelegraphing;
    public bool IsDashing => Phase == FishingPhase.Fighting && _behavior != null && _behavior.IsDashing;
    public bool IsOverlap => Phase == FishingPhase.Fighting && Math.Abs(FishPosition - _barCenter) <= BarHalfHeight + _cfg.FishHalfHeight;
    /// <summary>遛鱼后期加压强度（0=未进入后期，1=进度已满的峰值）；只随进度升高而增大并保持，不会因进度回落而放松。</summary>
    public double LateFightIntensity => _latePressure;
    /// <summary>遛鱼后期鱼运动时间线的推进倍率：进度越高越快，到满进度达到 1+LateFightSpeedBoost。</summary>
    public double FishSpeedMultiplier => 1 + Math.Max(0, _cfg.LateFightSpeedBoost) * LateFightIntensity;
    /// <summary>鱼线已抛出（抛投飞行、等待、鱼讯或遛鱼）。</summary>
    public bool IsCastOut => Phase is FishingPhase.Casting or FishingPhase.Waiting or FishingPhase.Bite or FishingPhase.Fighting;
    /// <summary>鱼已咬钩（鱼讯或遛鱼中）。</summary>
    public bool HasFishOn => Phase is FishingPhase.Bite or FishingPhase.Fighting;
    public double BiteRemainingSeconds => Phase == FishingPhase.Bite ? Math.Max(0, _cfg.BiteWindowSeconds - _phaseTime) : 0;
    public string FishDisplayName => _cfg.DisplayName;
    public string FishSpritePath => _cfg.SpritePath;
    public FishCatch? Catch { get; private set; }

    // 抛竿状态（供画面读取）
    public double ChargePower => _chargePower;
    public double LastCastPower => _lastCastPower;
    /// <summary>落点距离比例：0=最近（MinCastPowerT 附近轻抛），1=最远；抛竿后保留供画面使用。</summary>
    public double CastDistanceT => _castDistanceT;
    public double CastFlightSeconds => _castFlightSeconds;
    public double PhaseTimeSeconds => _phaseTime;
    /// <summary>遛鱼期间鱼运动时间线已推进的秒数；后期加压时快于真实时间。</summary>
    public double BehaviorTimeSeconds => _behaviorClock;

    /// <summary>
    /// 单鱼练习可省略抽鱼函数；正式玩法在每次松手时调用抽鱼函数一次（传入原始力度与力度分区），
    /// 蓄力与取消蓄力不消耗随机数与保底。品质使用独立随机序列。
    /// </summary>
    public FishingSession(
        FishConfig cfg,
        int seed,
        Func<CastDrawRequest, FishDrawResult>? drawFish = null,
        string rod = FishingRods.Default)
    {
        _cfg = cfg;
        _drawFish = drawFish;
        _castChargeSeconds = cfg.CastChargeSeconds;
        _castMaxHoldSeconds = cfg.CastMaxHoldSeconds;
        _castFlightSeconds = cfg.CastFlightSeconds;
        _minCastPowerT = cfg.MinCastPowerT;
        _maxStepSeconds = cfg.MaxStepSeconds;
        Seed = seed;
        EquipRod(rod);
        _castTier = FishingRods.Find(Rod)!;
        _rng = new Random(seed);
        _qualityRng = new Random(unchecked(seed * 397 ^ 0x2f6e2b1));
        _lengthRng = new Random(unchecked(seed * 131 + 0x7a3d));
    }

    /// <summary>每次按下只处理当前阶段，结算时第一次点击只关闭结算。</summary>
    public bool PressScene() => Phase switch
    {
        FishingPhase.Idle => BeginCharge(),
        FishingPhase.Result => DismissResult(),
        FishingPhase.Casting or FishingPhase.Waiting => CancelFishing(),
        FishingPhase.Bite => Hook(),
        _ => false,
    };

    /// <summary>结算期间点击后回到待机，下一次点击才开始新一竿。</summary>
    public bool DismissResult()
    {
        if (Phase != FishingPhase.Result)
            return false;

        Catch = null;
        _failure = FailureReason.None;
        EnterPhase(FishingPhase.Idle);
        return true;
    }

    /// <summary>待机或结算关闭后开始新一竿，并清掉上一轮结果；本阶段不抽鱼。</summary>
    public bool BeginCharge()
    {
        if (Phase is not (FishingPhase.Idle or FishingPhase.Result))
            return false;

        ResetCast();
        LastDrawRequest = null;
        LastDrawError = null;
        LastDrawConfigError = false;
        EnterPhase(FishingPhase.Charging);
        return true;
    }

    /// <summary>
    /// 蓄力中松开主按钮：按松开瞬间的力度判区并在此时抽鱼（每竿仅一次），
    /// 随后进入飞行；抽鱼失败则取消本竿回到待机并记录原因，不消耗道具或保底机会。
    /// </summary>
    public bool ReleaseCast()
    {
        if (Phase != FishingPhase.Charging)
            return false;

        _lastCastPower = Math.Clamp(_chargePower, 0, 1);
        _castDistanceT = DistanceTFor(_lastCastPower);
        LastDrawError = null;
        LastDrawConfigError = false;

        _castTier = FishingRods.Find(Rod)!;
        CastFloatLevel = FloatLevel;
        _universalBait = false;
        CastDrawRequest request = CastDrawRequest.ForPower(_lastCastPower);
        LastDrawRequest = request;
        if (_drawFish != null)
        {
            FishDrawResult result = _drawFish(request);
            if (!result.Success || result.Fish == null)
            {
                LastDrawError = result.Error ?? "当前条件下没有可钓的鱼";
                LastDrawConfigError = result.IsConfigError;
                ResetCast();
                EnterPhase(FishingPhase.Idle);
                return false;
            }
            _cfg = result.Fish;
            _universalBait = result.BaitUsed == Tackle.Universal;
        }

        EnterPhase(FishingPhase.Casting);
        return true;
    }

    /// <summary>鱼讯出现前可以收回空钩；鱼咬钩后必须钓上来或让鱼跑掉。</summary>
    public bool CancelFishing()
    {
        if (Phase is not (FishingPhase.Charging or FishingPhase.Casting or FishingPhase.Waiting))
            return false;

        ResetCast();
        EnterPhase(FishingPhase.Idle);
        return true;
    }

    /// <summary>收杆和重新蓄力共用清理逻辑，保留随机序列和鱼种配置。</summary>
    private void ResetCast()
    {
        Catch = null;
        _perfect = true;
        _chargePower = 0;
        _lastCastPower = 0;
        _castDistanceT = 0;
        _progress = 0;
        _behaviorClock = 0;
        _latePressure = 0;
        _behavior = null;
        _failure = FailureReason.None;
    }

    /// <summary>蓄力力度往返摆动；峰值停留时长由 CastMaxHoldSeconds 配置，停留越短 MAX 越难命中。</summary>
    private double ChargePowerAt(double timeSeconds)
    {
        double span = Math.Max(0.01, _castChargeSeconds);
        double maxHold = Math.Max(0, _castMaxHoldSeconds);
        double t = timeSeconds % (2 * span + maxHold);
        if (t <= span)
            return t / span;
        if (t <= span + maxHold)
            return 1;
        return 1 - (t - span - maxHold) / span;
    }

    /// <summary>力度 → 落点距离比例（0=近岸，1=最远），随力度线性增大。</summary>
    public double DistanceTFor(double power)
    {
        return _minCastPowerT + (1 - _minCastPowerT) * Math.Clamp(power, 0, 1);
    }

    /// <summary>鱼讯期间抬竿：直收类直接成功结算，其余生成本轮鱼运动时间线并进入遛鱼。</summary>
    public bool Hook()
    {
        if (Phase != FishingPhase.Bite)
            return false;

        if (_cfg.IsDirect)
        {
            _behavior = null;
            _behaviorClock = 0;
            _latePressure = 0;
            _progress = 1.0;
            _failure = FailureReason.None;
            EnterResult(FailureReason.None);
            return true;
        }

        _behavior = new FishBehavior(_cfg, _rng);
        _behavior.Sample(0);
        _behaviorClock = 0;
        _progress = _cfg.FightInitialProgress;
        _latePressure = ProgressLatePressure();
        _barCenter = Math.Clamp(_cfg.FightInitialBar, BarHalfHeight, 1 - BarHalfHeight);
        _failure = FailureReason.None;
        EnterPhase(FishingPhase.Fighting);
        return true;
    }

    /// <summary>推进 dtSeconds 秒；reelHeld 表示玩家当前是否按住主按钮（遛鱼时按住=接鱼条上浮）。</summary>
    public void Advance(double dtSeconds, bool reelHeld)
    {
        if (dtSeconds <= 0)
            return;

        double dt = Math.Min(dtSeconds, _maxStepSeconds);
        _phaseTime += dt;

        switch (Phase)
        {
            case FishingPhase.Charging:
                _chargePower = ChargePowerAt(_phaseTime);
                break;
            case FishingPhase.Casting:
                if (_phaseTime >= _castFlightSeconds)
                {
                    _waitDuration = NextRange(_cfg.WaitMinSeconds, _cfg.WaitMaxSeconds);
                    if (_universalBait && _rng.Next(100) < 35)
                        _waitDuration *= 0.5;
                    EnterPhase(FishingPhase.Waiting);
                }
                break;
            case FishingPhase.Waiting:
                if (_phaseTime >= _waitDuration)
                    EnterPhase(FishingPhase.Bite);
                break;
            case FishingPhase.Bite:
                if (_phaseTime >= _cfg.BiteWindowSeconds)
                    EnterResult(FailureReason.MissedBite);
                break;
            case FishingPhase.Fighting:
                AdvanceFight(dt, reelHeld);
                break;
        }
    }

    private void AdvanceFight(double dt, bool reelHeld)
    {
        // 后期加压只升不降：鱼越接近上岸越挣扎，即使进度被打回去也不会松劲
        _latePressure = Math.Max(_latePressure, ProgressLatePressure());
        double barHalf = BarHalfHeight;
        _barCenter = Math.Clamp(_barCenter + (reelHeld ? _cfg.BarRiseSpeed : -_cfg.BarFallSpeed) * dt, barHalf, 1 - barHalf);

        // 后期加压：按当前进度加快鱼的时间线推进；预警按倍率换算，保持实际预警时长不变
        double speed = FishSpeedMultiplier;
        _behaviorClock += dt * speed;
        _behavior!.Sample(_behaviorClock, speed);
        bool overlap = Math.Abs(_behavior.Position - _barCenter) <= barHalf + _cfg.FishHalfHeight;
        _perfect &= overlap;
        _progress += (overlap ? _cfg.ProgressGainPerSecond : -_cfg.ProgressDecayPerSecond) * dt;

        // 完成捕获条件后直接判定成功；进度耗尽则脱钩
        if (_progress >= 1.0)
        {
            _progress = 1.0;
            EnterResult(FailureReason.None);
        }
        else if (_progress <= 0)
        {
            _progress = 0;
            EnterResult(FailureReason.HookOff);
        }
    }

    /// <summary>按当前进度计算后期加压强度：低于起始进度为 0，到满进度平滑升到 1。</summary>
    private double ProgressLatePressure()
    {
        double start = Math.Clamp(_cfg.LateFightStartProgress, 0, 0.99);
        double t = Math.Clamp((_progress - start) / (1 - start), 0, 1);
        return t * t * (3 - 2 * t);
    }

    private void EnterPhase(FishingPhase phase)
    {
        Phase = phase;
        _phaseTime = 0;
    }

    private void EnterResult(FailureReason failure)
    {
        if (failure != FailureReason.None)
        {
            Catch = null;
            _failure = failure;
            EnterPhase(FishingPhase.Result);
            return;
        }

        int lengthCm = _cfg.SizeMaxCm > 0 ? _lengthRng.Next(_cfg.SizeMinCm, _cfg.SizeMaxCm + 1) : 0;
        Catch = FishCatch.Create(_cfg, CastRod, _qualityRng.Next(100), _perfect, lengthCm);
        _failure = failure;
        EnterPhase(FishingPhase.Result);
        // 每次成功结算只触发一次，遛鱼成功与直收成功共用此入口
        CatchSettled?.Invoke(Catch);
    }

    private double NextRange(double min, double max)
    {
        if (max <= min)
            return min;
        return min + _rng.NextDouble() * (max - min);
    }
}
