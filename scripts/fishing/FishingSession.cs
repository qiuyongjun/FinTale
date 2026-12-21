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
/// 待机 → 蓄力（按住）→ 抛竿飞行（松开，力度越大越远）→ 等待 → 鱼讯 → 遛鱼（星露谷式升降条）→ 结算 → 待机。
/// 遛鱼：按住主按钮接鱼条上浮、松开下沉；接鱼条与鱼标记重叠时进度上升，否则下降；进度满成功、耗尽脱钩。
/// 无暂停/暂挂：人离开后鱼会跑，回来重新抛竿即可。
/// 时间单位为秒；单次 Advance 超过 MaxStepSeconds 的部分按中断丢弃（休眠等大间隔不直接推进玩法）。
/// </summary>
public sealed class FishingSession
{
    private readonly FishConfig _cfg;
    private readonly Random _rng;

    private double _phaseTime;
    private double _waitDuration;
    private double _chargePower;
    private double _lastCastPower;
    private double _castDistanceT;
    private double _progress;
    private double _barCenter;
    private FishBehavior? _behavior;
    private FailureReason _failure = FailureReason.None;

    public int Seed { get; }
    public FishingPhase Phase { get; private set; } = FishingPhase.Idle;
    public FailureReason Failure => _failure;
    public bool IsSuccess => Phase == FishingPhase.Result && _failure == FailureReason.None;
    public double Progress => _progress;
    public double BarCenter => _barCenter;
    public double BarHalfHeight => _cfg.BarHalfHeight;
    public double FishPosition => _behavior?.Position ?? _cfg.FightInitialFish;
    public double FishHalfHeight => _cfg.FishHalfHeight;
    public bool IsTelegraphing => Phase == FishingPhase.Fighting && _behavior != null && _behavior.IsTelegraphing;
    public bool IsDashing => Phase == FishingPhase.Fighting && _behavior != null && _behavior.IsDashing;
    public bool IsOverlap => Phase == FishingPhase.Fighting && Math.Abs(FishPosition - _barCenter) <= _cfg.BarHalfHeight + _cfg.FishHalfHeight;
    public double BiteRemainingSeconds => Phase == FishingPhase.Bite ? Math.Max(0, _cfg.BiteWindowSeconds - _phaseTime) : 0;
    public string FishDisplayName => _cfg.DisplayName;

    // 抛竿状态（供画面读取）
    public double ChargePower => _chargePower;
    public double LastCastPower => _lastCastPower;
    /// <summary>落点距离比例：0=最近（MinCastPowerT 附近轻抛），1=最远；抛竿后保留供画面使用。</summary>
    public double CastDistanceT => _castDistanceT;
    public double CastFlightSeconds => _cfg.CastFlightSeconds;
    public double PhaseTimeSeconds => _phaseTime;

    public FishingSession(FishConfig cfg, int seed)
    {
        _cfg = cfg;
        Seed = seed;
        _rng = new Random(seed);
    }

    /// <summary>待机时按下主按钮：开始蓄力（按住越久力度越大，封顶 1）。</summary>
    public bool BeginCharge()
    {
        if (Phase != FishingPhase.Idle)
            return false;

        _chargePower = 0;
        EnterPhase(FishingPhase.Charging);
        return true;
    }

    /// <summary>蓄力中松开主按钮：按当前力度抛竿，进入飞行；也允许在任意力度下松开（有最小落点距离保护）。</summary>
    public bool ReleaseCast()
    {
        if (Phase != FishingPhase.Charging)
            return false;

        _lastCastPower = Math.Clamp(_chargePower, 0, 1);
        _castDistanceT = DistanceTFor(_lastCastPower);
        EnterPhase(FishingPhase.Casting);
        return true;
    }

    /// <summary>力度 → 落点距离比例（0=近岸，1=最远），随力度线性增大。</summary>
    public double DistanceTFor(double power)
    {
        return _cfg.MinCastPowerT + (1 - _cfg.MinCastPowerT) * Math.Clamp(power, 0, 1);
    }

    /// <summary>鱼讯期间抬竿：生成本轮鱼运动时间线，接鱼条与鱼都从配置初始位置开始。</summary>
    public bool Hook()
    {
        if (Phase != FishingPhase.Bite)
            return false;

        _behavior = new FishBehavior(_cfg, _rng);
        _behavior.Sample(0);
        _progress = _cfg.FightInitialProgress;
        _barCenter = Math.Clamp(_cfg.FightInitialBar, _cfg.BarHalfHeight, 1 - _cfg.BarHalfHeight);
        _failure = FailureReason.None;
        EnterPhase(FishingPhase.Fighting);
        return true;
    }

    /// <summary>推进 dtSeconds 秒；reelHeld 表示玩家当前是否按住主按钮（遛鱼时按住=接鱼条上浮）。</summary>
    public void Advance(double dtSeconds, bool reelHeld)
    {
        if (dtSeconds <= 0)
            return;

        double dt = Math.Min(dtSeconds, _cfg.MaxStepSeconds);
        _phaseTime += dt;

        switch (Phase)
        {
            case FishingPhase.Charging:
                _chargePower = Math.Min(1.0, _chargePower + dt / Math.Max(0.01, _cfg.CastChargeSeconds));
                break;
            case FishingPhase.Casting:
                if (_phaseTime >= _cfg.CastFlightSeconds)
                {
                    _waitDuration = NextRange(_cfg.WaitMinSeconds, _cfg.WaitMaxSeconds);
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
            case FishingPhase.Result:
                if (_phaseTime >= _cfg.ResultDisplaySeconds)
                    EnterPhase(FishingPhase.Idle);
                break;
        }
    }

    private void AdvanceFight(double dt, bool reelHeld)
    {
        double barHalf = _cfg.BarHalfHeight;
        _barCenter = Math.Clamp(_barCenter + (reelHeld ? _cfg.BarRiseSpeed : -_cfg.BarFallSpeed) * dt, barHalf, 1 - barHalf);

        _behavior!.Sample(_phaseTime);
        bool overlap = Math.Abs(_behavior.Position - _barCenter) <= barHalf + _cfg.FishHalfHeight;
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

    private void EnterPhase(FishingPhase phase)
    {
        Phase = phase;
        _phaseTime = 0;
    }

    private void EnterResult(FailureReason failure)
    {
        _failure = failure;
        EnterPhase(FishingPhase.Result);
    }

    private double NextRange(double min, double max)
    {
        if (max <= min)
            return min;
        return min + _rng.NextDouble() * (max - min);
    }
}
