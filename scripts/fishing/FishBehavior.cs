using System;
using System.Collections.Generic;

namespace FinTale.Fishing;

/// <summary>
/// 遛鱼期间鱼的行为时间线：平稳游动（基础拉力）+ 周期拉扯 + 带预警的短时冲刺。
/// 时间线在开遛时用注入的随机数一次性生成，因此同一种子可完整复现。
/// </summary>
public sealed class FishBehavior
{
    private const double HorizonSeconds = 300;

    private readonly double _calmPull;
    private readonly double _telegraphSeconds;
    private readonly List<Event> _events = new();

    private readonly record struct Event(double Start, double End, double Strength, bool IsDash);

    /// <summary>当前拉力（0..1）：基础拉力与所有激活事件中的最大强度。</summary>
    public double Pull { get; private set; }

    /// <summary>冲刺预警中（冲刺开始前 TelegraphSeconds 秒内）。</summary>
    public bool IsTelegraphing { get; private set; }

    public FishBehavior(FishConfig cfg, Random rng)
    {
        _calmPull = cfg.CalmPull;
        _telegraphSeconds = cfg.DashTelegraphSeconds;

        // 周期拉扯
        double t = NextRange(rng, cfg.PullIntervalMin, cfg.PullIntervalMax);
        while (t < HorizonSeconds)
        {
            double duration = NextRange(rng, cfg.PullDurationMin, cfg.PullDurationMax);
            _events.Add(new Event(t, t + duration, cfg.PullStrength, false));
            t += NextRange(rng, cfg.PullIntervalMin, cfg.PullIntervalMax);
        }

        // 冲刺：首次在 DashFirstDelay 之后，之后按间隔追加，最多 MaxDashes 次
        double dash = NextRange(rng, cfg.DashFirstDelayMin, cfg.DashFirstDelayMax);
        int count = 0;
        while (dash < HorizonSeconds && count < Math.Max(0, cfg.MaxDashes))
        {
            double duration = NextRange(rng, cfg.DashDurationMin, cfg.DashDurationMax);
            _events.Add(new Event(dash, dash + duration, cfg.DashStrength, true));
            dash += duration + NextRange(rng, cfg.DashIntervalMin, cfg.DashIntervalMax);
            count++;
        }
    }

    /// <summary>采样开遛后第 time 秒的拉力与冲刺预警状态。</summary>
    public void Sample(double time)
    {
        double pull = _calmPull;
        bool telegraph = false;
        foreach (Event e in _events)
        {
            if (time >= e.Start && time < e.End && e.Strength > pull)
                pull = e.Strength;
            if (e.IsDash && time >= e.Start - _telegraphSeconds && time < e.Start)
                telegraph = true;
        }
        Pull = pull;
        IsTelegraphing = telegraph;
    }

    private static double NextRange(Random rng, double min, double max)
    {
        if (max <= min)
            return min;
        return min + rng.NextDouble() * (max - min);
    }
}
