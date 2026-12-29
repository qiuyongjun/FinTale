using System;
using System.Collections.Generic;

namespace FinTale.Fishing;

/// <summary>
/// 遛鱼期间鱼在升降条量程内的运动时间线（坐标 0=底，1=顶）：
/// 平稳游动（移动一段后短暂停留，方向受 DownChance 偏好且到边界时朝水域内移动）
/// + 周期拉扯（连续小幅快速抖动）+ 冲刺（提前预警，快速移到远处）。
/// 时间线由注入的随机数按 300 秒分块生成、首尾相接，采样是只依赖时间的函数，
/// 超过当前生成范围时按固定块长续生，因此同一种子可完整复现且与帧率无关。
/// </summary>
public sealed class FishBehavior
{
    private const double HorizonSeconds = 300;

    private readonly record struct Segment(double Start, double End, double From, double To, bool IsDash);

    private readonly List<Segment> _segments = new();
    private readonly FishConfig _cfg;
    private readonly Random _rng;
    private readonly double _telegraphSeconds;
    private readonly double _min;
    private readonly double _max;
    private double _cursor;
    private double _pos;
    private double _nextDash;
    private double _nextPull;
    private int _dashCount;
    private int _lastDirection;
    private double _generatedUntil;

    /// <summary>当前鱼的位置（量程坐标 0..1）。</summary>
    public double Position { get; private set; }

    /// <summary>冲刺预警中（冲刺开始前 TelegraphSeconds 秒内）。</summary>
    public bool IsTelegraphing { get; private set; }

    /// <summary>冲刺进行中。</summary>
    public bool IsDashing { get; private set; }

    public FishBehavior(FishConfig cfg, Random rng)
    {
        _cfg = cfg;
        _rng = rng;
        _telegraphSeconds = cfg.DashTelegraphSeconds;
        _min = cfg.FishMargin;
        _max = 1 - cfg.FishMargin;
        _pos = Math.Clamp(cfg.FightInitialFish, _min, _max);
        _nextDash = NextRange(rng, cfg.DashFirstDelayMin, cfg.DashFirstDelayMax);
        _nextPull = NextRange(rng, cfg.PullIntervalMin, cfg.PullIntervalMax);
        _generatedUntil = HorizonSeconds;
        GenerateUntil(_generatedUntil);
    }

    /// <summary>
    /// 从当前时间线末尾继续生成到 targetEnd。按固定块长调用时可保证随机数消耗只取决于时间轴，
    /// 不受采样频率影响。
    /// </summary>
    private void GenerateUntil(double targetEnd)
    {
        while (_cursor < targetEnd)
        {
            double eventTime = Math.Min(_nextDash, _nextPull);

            if (_cursor >= eventTime - 1e-9)
            {
                if (_nextDash <= _nextPull && _dashCount < _cfg.MaxDashes)
                {
                    // 冲刺：朝远离当前位置的一侧快速移动
                    double target = _pos > 0.5 ? NextRange(_rng, _min, Math.Min(_max, 0.35)) : NextRange(_rng, Math.Max(_min, 0.65), _max);
                    double duration = Math.Max(0.1, Math.Abs(target - _pos) / Math.Max(0.05, _cfg.DashSpeed));
                    _segments.Add(new Segment(_cursor, _cursor + duration, _pos, target, true));
                    _lastDirection = Math.Sign(target - _pos);
                    _pos = target;
                    _cursor += duration;
                    _dashCount++;
                    _nextDash = _cursor + NextRange(_rng, _cfg.DashIntervalMin, _cfg.DashIntervalMax);
                }
                else if (_nextPull <= _nextDash)
                {
                    // 周期拉扯：连续小幅快速抖动
                    int steps = _rng.Next(_cfg.PullBurstStepsMin, _cfg.PullBurstStepsMax + 1);
                    for (int i = 0; i < steps && _cursor < targetEnd; i++)
                    {
                        double offset = _cfg.PullBurstAmplitude * (i % 2 == 0 ? 1 : -1);
                        double target = Math.Clamp(_pos + offset, _min, _max);
                        double step = Math.Max(0.05, _cfg.PullBurstStepSeconds);
                        _segments.Add(new Segment(_cursor, _cursor + step, _pos, target, false));
                        _pos = target;
                        _cursor += step;
                    }
                    _nextPull = _cursor + NextRange(_rng, _cfg.PullIntervalMin, _cfg.PullIntervalMax);
                }
                else
                {
                    // 冲刺次数已用完：丢弃剩余的冲刺计划，只保留平稳游动与拉扯
                    _nextDash = double.MaxValue;
                }
                continue;
            }

            // 平稳游动：向随机目标移一段，然后短暂停留，直到下一个事件时刻
            double slot = eventTime - _cursor;
            double stride = NextRange(_rng, _cfg.CalmMoveMin, _cfg.CalmMoveMax);
            // 极难鱼停顿后有机会直接折返，其余移动保留鱼种的方向偏好。
            bool reverse = _cfg.Profile == FishProfiles.Master && _lastDirection != 0
                && _pos > _min && _pos < _max && _rng.NextDouble() < 0.45;
            _lastDirection = reverse ? -_lastDirection : CalmDirection(_pos, _min, _max, _cfg.DownChance, _rng);
            double distance = stride * _lastDirection;
            double targetPos = Math.Clamp(_pos + distance, _min, _max);
            double speed = Math.Max(0.05, NextRange(_rng, _cfg.CalmSpeedMin, _cfg.CalmSpeedMax));
            double moveDuration = Math.Abs(targetPos - _pos) / speed;

            if (moveDuration >= slot)
            {
                double partial = _pos + (targetPos - _pos) * (slot / moveDuration);
                _segments.Add(new Segment(_cursor, eventTime, _pos, partial, false));
                _pos = partial;
                _cursor = eventTime;
            }
            else
            {
                if (moveDuration > 1e-9)
                {
                    _segments.Add(new Segment(_cursor, _cursor + moveDuration, _pos, targetPos, false));
                    _pos = targetPos;
                    _cursor += moveDuration;
                }

                double pause = NextRange(_rng, _cfg.CalmPauseMin, _cfg.CalmPauseMax);
                double hold = Math.Min(pause, eventTime - _cursor);
                double end = hold > 1e-9 ? _cursor + hold : eventTime;
                if (end > _cursor + 1e-9)
                {
                    _segments.Add(new Segment(_cursor, end, _pos, _pos, false));
                    _cursor = end;
                }
            }
        }
    }

    /// <summary>
    /// 采样鱼时间线第 time 秒的位置、冲刺与预警状态。超过已生成范围时按固定块长续生，
    /// 长局不会停在最后一个位置。
    /// telegraphScale 为时间线相对真实时间的推进倍率：倍率越高预警在时间线上的提前量越大，保证实际预警时长不缩短。
    /// </summary>
    public void Sample(double time, double telegraphScale = 1)
    {
        while (time > _generatedUntil)
        {
            _generatedUntil += HorizonSeconds;
            GenerateUntil(_generatedUntil);
        }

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
