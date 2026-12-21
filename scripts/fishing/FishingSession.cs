using System;

namespace FinTale.Fishing;

public enum FishingPhase
{
    Idle,
    Waiting,
    Bite,
    Fighting,
    Result,
}

public enum FailureReason
{
    None,
    MissedBite,
    LineBroke,
    HookOff,
}

public enum PauseReason
{
    None,
    Manual,
    LeftArea,
}

/// <summary>
/// 钓鱼流程核心状态机（纯 C#，不依赖 Godot）：
/// 待机 → 等待 → 鱼讯 → 遛鱼 → 结算（Result：成功/失败）→ 待机。
/// 暂停是流程外的控制：记录暂停前阶段，冻结全部计时与鱼的运动，恢复后继续原阶段。
/// 时间单位为秒；单次 Advance 超过 MaxStepSeconds 的部分按中断丢弃（休眠等大间隔不直接推进玩法）。
/// </summary>
public sealed class FishingSession
{
    private readonly FishConfig _cfg;
    private readonly Random _rng;

    private double _phaseTime;
    private double _waitDuration;
    private double _tension;
    private double _progress;
    private double _dangerTimer;
    private double _slackTimer;
    private bool _reeling;
    private FishBehavior? _behavior;
    private FailureReason _failure = FailureReason.None;
    private PauseReason _pauseReason = PauseReason.None;

    public int Seed { get; }
    public FishingPhase Phase { get; private set; } = FishingPhase.Idle;
    public FishingPhase PhaseBeforePause { get; private set; } = FishingPhase.Idle;
    public bool IsPaused => _pauseReason != PauseReason.None;
    public PauseReason PauseReason => _pauseReason;
    public FailureReason Failure => _failure;
    public bool IsSuccess => Phase == FishingPhase.Result && _failure == FailureReason.None;
    public double Tension => _tension;
    public double Progress => _progress;
    public bool IsReeling => _reeling;
    public bool IsTelegraphing { get; private set; }
    public bool IsInDanger => _tension >= _cfg.DangerThreshold;
    public bool IsInSlack => _tension < _cfg.SlackThreshold;
    public double DangerThreshold => _cfg.DangerThreshold;
    public double SlackThreshold => _cfg.SlackThreshold;
    public double BiteRemainingSeconds => Phase == FishingPhase.Bite ? Math.Max(0, _cfg.BiteWindowSeconds - _phaseTime) : 0;
    public string FishDisplayName => _cfg.DisplayName;

    public FishingSession(FishConfig cfg, int seed)
    {
        _cfg = cfg;
        Seed = seed;
        _rng = new Random(seed);
    }

    /// <summary>待机时点击操作区：随机抽取等待时长并进入等待。</summary>
    public bool Cast()
    {
        if (IsPaused || Phase != FishingPhase.Idle)
            return false;

        _waitDuration = NextRange(_cfg.WaitMinSeconds, _cfg.WaitMaxSeconds);
        EnterPhase(FishingPhase.Waiting);
        return true;
    }

    /// <summary>鱼讯期间抬竿：生成本轮鱼行为时间线并进入遛鱼。</summary>
    public bool Hook()
    {
        if (IsPaused || Phase != FishingPhase.Bite)
            return false;

        _behavior = new FishBehavior(_cfg, _rng);
        _behavior.Sample(0);
        _tension = _cfg.FightInitialTension;
        _progress = _cfg.FightInitialProgress;
        _dangerTimer = 0;
        _slackTimer = 0;
        _reeling = false;
        IsTelegraphing = _behavior.IsTelegraphing;
        EnterPhase(FishingPhase.Fighting);
        return true;
    }

    public void Pause(PauseReason reason)
    {
        if (IsPaused || reason == PauseReason.None)
            return;

        PhaseBeforePause = Phase;
        _pauseReason = reason;
        _reeling = false;
    }

    public void Resume()
    {
        if (IsPaused)
            _pauseReason = PauseReason.None;
    }

    /// <summary>推进 dtSeconds 秒；reelHeld 表示玩家当前是否按住收线（仅遛鱼阶段生效）。</summary>
    public void Advance(double dtSeconds, bool reelHeld)
    {
        if (IsPaused || dtSeconds <= 0)
            return;

        double dt = Math.Min(dtSeconds, _cfg.MaxStepSeconds);
        _phaseTime += dt;

        switch (Phase)
        {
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
        _reeling = reelHeld;
        _behavior!.Sample(_phaseTime);
        IsTelegraphing = _behavior.IsTelegraphing;
        double pull = _behavior.Pull;

        double deltaTension = _reeling
            ? _cfg.ReelTensionGain + pull * _cfg.PullTensionGainHolding
            : -_cfg.ReleaseTensionDecay + pull * _cfg.PullTensionGainReleasing;
        _tension = Math.Clamp(_tension + deltaTension * dt, 0, 1);

        if (_reeling)
            _progress += _cfg.ProgressGainPerSecond * (1 - _cfg.ProgressGainPullSlowdown * pull) * dt;

        // 低张力：先损失进度，持续过久或进度耗尽则脱钩
        if (_tension < _cfg.SlackThreshold)
        {
            _slackTimer += dt;
            _progress -= _cfg.SlackProgressLossPerSecond * dt;
        }
        else
        {
            _slackTimer = 0;
        }

        // 危险张力：抬竿保护期后开始计时，持续 DangerGraceSeconds 断线
        if (_phaseTime > _cfg.HookProtectionSeconds && _tension >= _cfg.DangerThreshold)
            _dangerTimer += dt;
        else
            _dangerTimer = 0;

        // 完成捕获条件后直接判定成功，失败判定在其后
        if (_progress >= 1.0)
        {
            _progress = 1.0;
            EnterResult(FailureReason.None);
        }
        else if (_progress <= 0 || _slackTimer >= _cfg.SlackLimitSeconds)
        {
            _progress = Math.Max(0, _progress);
            EnterResult(FailureReason.HookOff);
        }
        else if (_dangerTimer >= _cfg.DangerGraceSeconds)
        {
            EnterResult(FailureReason.LineBroke);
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
        _reeling = false;
        IsTelegraphing = false;
        EnterPhase(FishingPhase.Result);
    }

    private double NextRange(double min, double max)
    {
        if (max <= min)
            return min;
        return min + _rng.NextDouble() * (max - min);
    }
}
