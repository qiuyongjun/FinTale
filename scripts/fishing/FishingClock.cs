using System;

namespace FinTale.Fishing;

public readonly record struct ClockState(double Seconds, string Weather, int Streak, string Forecast);

/// <summary>只累计运行时间，天气独立随机，避免消耗抽鱼随机数。</summary>
public sealed class FishingClock
{
    private const double DaySeconds = FishingRules.RealMinutesPerGameDay * 60;
    private readonly Random _random;
    public ClockState State { get; private set; }
    // 光照使用连续时刻，午夜后仍按 24–26 时计算。
    public double ExactMinute => FishingRules.DayStartClockMinute + State.Seconds * FishingRules.DayLengthMinutes / DaySeconds;
    public int TimelineMinute => (int)ExactMinute;
    public FishingCondition Condition => new(TimelineMinute, State.Weather,
        FishingRules.DefaultUseTime, FishingRules.DefaultUseWeather);

    /// <summary>无效进度从清晨开始，有效进度保留已公布的预报。</summary>
    public FishingClock(int seed, ClockState saved = default)
    {
        _random = new Random(seed);
        State = saved.Seconds is >= 0 and < DaySeconds
            && saved.Weather is FishingWeather.Sunny or FishingWeather.Rain
            && saved.Forecast is FishingWeather.Sunny or FishingWeather.Rain
            && saved.Streak is >= 1 and <= FishingRules.MaxConsecutiveSameWeatherDays
            && (saved.Streak < FishingRules.MaxConsecutiveSameWeatherDays || saved.Forecast != saved.Weather)
            ? saved : new ClockState(0, RollWeather(), 1, RollWeather());
    }

    /// <summary>悬浮球继续走时，面板占用的时间在关闭后也不补算。</summary>
    public static bool RunsInView(bool expanded, bool panelOpen) => !expanded || !panelOpen;

    /// <summary>凌晨两点直接换日，保留跨日余量，连续两天同天气后预报必变。</summary>
    public bool Advance(double delta)
    {
        if (!double.IsFinite(delta) || delta <= 0)
            return false;
        double seconds = State.Seconds + delta;
        bool newDay = seconds >= DaySeconds;
        while (seconds >= DaySeconds)
        {
            seconds -= DaySeconds;
            string today = State.Forecast;
            int streak = State.Weather == today ? State.Streak + 1 : 1;
            string next = streak < FishingRules.MaxConsecutiveSameWeatherDays ? RollWeather()
                : today == FishingWeather.Rain ? FishingWeather.Sunny : FishingWeather.Rain;
            State = new ClockState(0, today, streak, next);
        }
        State = State with { Seconds = seconds };
        return newDay;
    }

    /// <summary>晴雨各半。</summary>
    private string RollWeather() => _random.Next(2) == 0 ? FishingWeather.Sunny : FishingWeather.Rain;
}
