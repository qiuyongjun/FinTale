using FinTale.Fishing;

namespace FinTale.Audio;

public enum SoundMode { All, BiteOnly, Muted }

public enum SoundCue
{
    Charge, Max, Cast, Splash, Bite, Hook, Reel, Warning, Landing, Escape,
    Basket, Discovery, Open, Close, Coins, Latch
}

/// <summary>只读取会话和动画状态，音效不参与钓鱼判定。</summary>
public sealed class FishingCues
{
    private FishingPhase _phase;
    private bool _atMax;
    private bool _warning;
    private bool _settled;
    private int _reelStep;

    /// <summary>收起时保留鱼讯，其余声音不打扰桌面工作。</summary>
    public static bool CanPlay(SoundMode mode, SoundCue cue, bool expanded) =>
        cue == SoundCue.Bite ? mode != SoundMode.Muted : expanded && mode == SoundMode.All;

    /// <summary>静音和隐藏时也同步状态，恢复后不会补播旧提示。</summary>
    public SoundCue? Update(FishingSession session, bool catchReady, bool discovery)
    {
        FishingPhase previous = _phase;
        _phase = session.Phase;
        bool max = _phase == FishingPhase.Charging && session.ChargePower >= FishConfig.MaxCastThreshold;
        bool warning = session.IsTelegraphing;
        bool settled = session.IsSuccess && catchReady;
        bool hitMax = max && !_atMax;
        bool warn = warning && !_warning;
        bool showCard = settled && !_settled;
        (_atMax, _warning, _settled) = (max, warning, settled);

        // 遛鱼进度每创新高一档才响一次，避免鱼在边界来回游动时连响。
        int step = (int)(session.Progress * 5);
        bool reel = _phase == FishingPhase.Fighting && previous == _phase && step > _reelStep;
        if (previous != _phase || reel)
            _reelStep = step;

        if (showCard)
            return discovery ? SoundCue.Discovery : SoundCue.Basket;
        if (_phase == previous)
        {
            if (hitMax) return SoundCue.Max;
            if (warn) return SoundCue.Warning;
            return reel && !warning ? SoundCue.Reel : null;
        }

        return _phase switch
        {
            FishingPhase.Charging => SoundCue.Charge,
            FishingPhase.Casting => SoundCue.Cast,
            FishingPhase.Waiting when previous == FishingPhase.Casting => SoundCue.Splash,
            FishingPhase.Bite => SoundCue.Bite,
            FishingPhase.Fighting => SoundCue.Hook,
            FishingPhase.Result => session.IsSuccess ? SoundCue.Landing : SoundCue.Escape,
            FishingPhase.Idle when previous is FishingPhase.Casting or FishingPhase.Waiting => SoundCue.Reel,
            FishingPhase.Idle when previous == FishingPhase.Result => SoundCue.Close,
            _ => null
        };
    }
}
