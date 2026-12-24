using System;
using System.Collections.Generic;

namespace FinTale.Fishing;

/// <summary>
/// 遛鱼期间鱼在升降条量程内的运动时间线（坐标 0=底，1=顶）：
/// 平稳游动（移动一段后短暂停留，方向受 DownChance 偏好且到边界时朝水域内移动）
/// + 周期拉扯（连续小幅快速抖动）+ 冲刺（提前预警，快速移到远处）。
/// 时间线在开遛时用注入的随机数一次性生成为首尾相接的线段，按时间采样是纯函数，
/// 因此同一种子可完整复现，且与帧率无关。
/// </summary>
public sealed class FishBehavior
{
    private const double HorizonSeconds = 300;

    private readonly record struct Segment(double Start, double End, double From, double To, bool IsDash);

    private readonly List<Segment> _segments = new();
    private readonly double _telegraphSeconds;

    /// <summary>当前鱼的位置（量程坐标 0..1）。</summary>
    public double Position { get; private set; }

    /// <summary>冲刺预警中（冲刺开始前 TelegraphSeconds 秒内）。</summary>
    public bool IsTelegraphing { get; private set; }

    /// <summary>冲刺进行中。</summary>
    public bool IsDashing { get; private set; }

    public FishBehavior(FishConfig cfg, Random rng)
    {
        _telegraphSeconds = cfg.DashTelegraphSeconds;
        double min = cfg.FishMargin;
        double max = 1 - cfg.FishMargin;

        double cursor = 0;
        double pos = Math.Clamp(cfg.FightInitialFish, min, max);
        double nextDash = NextRange(rng, cfg.DashFirstDelayMin, cfg.DashFirstDelayMax);
        double nextPull = NextRange(rng, cfg.PullIntervalMin, cfg.PullIntervalMax);
        int dashCount = 0;
        int lastDirection = 0;

        while (cursor < HorizonSeconds)
        {
            double eventTime = Math.Min(nextDash, nextPull);

            if (cursor >= eventTime - 1e-9)
            {
                if (nextDash <= nextPull && dashCount < cfg.MaxDashes)
                {
                    // 冲刺：朝远离当前位置的一侧快速移动
                    double target = pos > 0.5 ? NextRange(rng, min, Math.Min(max, 0.35)) : NextRange(rng, Math.Max(min, 0.65), max);
                    double duration = Math.Max(0.1, Math.Abs(target - pos) / Math.Max(0.05, cfg.DashSpeed));
                    _segments.Add(new Segment(cursor, cursor + duration, pos, target, true));
                    lastDirection = Math.Sign(target - pos);
                    pos = target;
                    cursor += duration;
                    dashCount++;
                    nextDash = cursor + NextRange(rng, cfg.DashIntervalMin, cfg.DashIntervalMax);
                }
                else if (nextPull <= nextDash)
                {
                    // 周期拉扯：连续小幅快速抖动
                    int steps = rng.Next(cfg.PullBurstStepsMin, cfg.PullBurstStepsMax + 1);
                    for (int i = 0; i < steps && cursor < HorizonSeconds; i++)
                    {
                        double offset = cfg.PullBurstAmplitude * (i % 2 == 0 ? 1 : -1);
                        double target = Math.Clamp(pos + offset, min, max);
                        double step = Math.Max(0.05, cfg.PullBurstStepSeconds);
                        _segments.Add(new Segment(cursor, cursor + step, pos, target, false));
                        pos = target;
                        cursor += step;
                    }
                    nextPull = cursor + NextRange(rng, cfg.PullIntervalMin, cfg.PullIntervalMax);
                }
                else
                {
                    // 冲刺次数已用完：丢弃剩余的冲刺计划，只保留平稳游动与拉扯
                    nextDash = double.MaxValue;
                }
                continue;
            }

            // 平稳游动：向随机目标移一段，然后短暂停留，直到下一个事件时刻
            double slot = eventTime - cursor;
            double stride = NextRange(rng, cfg.CalmMoveMin, cfg.CalmMoveMax);
            // 极难鱼停顿后有机会直接折返，其余移动保留鱼种的方向偏好。
            bool reverse = cfg.Profile == FishProfiles.Master && lastDirection != 0
                && pos > min && pos < max && rng.NextDouble() < 0.45;
            lastDirection = reverse ? -lastDirection : CalmDirection(pos, min, max, cfg.DownChance, rng);
            double distance = stride * lastDirection;
            double targetPos = Math.Clamp(pos + distance, min, max);
            double speed = Math.Max(0.05, NextRange(rng, cfg.CalmSpeedMin, cfg.CalmSpeedMax));
            double moveDuration = Math.Abs(targetPos - pos) / speed;

            if (moveDuration >= slot)
            {
                double partial = pos + (targetPos - pos) * (slot / moveDuration);
                _segments.Add(new Segment(cursor, eventTime, pos, partial, false));
                pos = partial;
                cursor = eventTime;
            }
            else
            {
                if (moveDuration > 1e-9)
                {
                    _segments.Add(new Segment(cursor, cursor + moveDuration, pos, targetPos, false));
                    pos = targetPos;
                    cursor += moveDuration;
                }

                double pause = NextRange(rng, cfg.CalmPauseMin, cfg.CalmPauseMax);
                double hold = Math.Min(pause, eventTime - cursor);
                double end = hold > 1e-9 ? cursor + hold : eventTime;
                if (end > cursor + 1e-9)
                {
                    _segments.Add(new Segment(cursor, end, pos, pos, false));
                    cursor = end;
                }
            }
        }
    }

    /// <summary>
    /// 采样鱼时间线第 time 秒的位置、冲刺与预警状态。
    /// telegraphScale 为时间线相对真实时间的推进倍率：倍率越高预警在时间线上的提前量越大，保证实际预警时长不缩短。
    /// </summary>
    public void Sample(double time, double telegraphScale = 1)
    {
        Position = _segments.Count > 0 ? _segments[^1].To : 0.5;
        IsTelegraphing = false;
        IsDashing = false;

        foreach (Segment s in _segments)
        {
            if (time >= s.Start && time <= s.End)
            {
                double span = s.End - s.Start;
                double k = span > 1e-9 ? (time - s.Start) / span : 1.0;
                Position = s.From + (s.To - s.From) * k;
                if (s.IsDash)
                    IsDashing = true;
            }
            if (s.IsDash && time >= s.Start - _telegraphSeconds * Math.Max(0.01, telegraphScale) && time < s.Start)
                IsTelegraphing = true;
        }
    }

    private static double NextRange(Random rng, double min, double max)
    {
        if (max <= min)
            return min;
        return min + rng.NextDouble() * (max - min);
    }

    /// <summary>
    /// 平稳游动方向：向下（-1）的概率取 DownChance（下坠型 65%、漂浮型 35%、其余 50%）。
    /// 到达活动范围边界时不再随机，而是朝水域内移动（底部向上、顶部向下）。
    /// </summary>
    private static int CalmDirection(double pos, double min, double max, double downChance, Random rng)
    {
        const double edge = 1e-9;
        if (pos <= min + edge)
            return 1;
        if (pos >= max - edge)
            return -1;
        double chance = double.IsNaN(downChance) ? 0.5 : Math.Clamp(downChance, 0, 1);
        return rng.NextDouble() < chance ? -1 : 1;
    }
}
