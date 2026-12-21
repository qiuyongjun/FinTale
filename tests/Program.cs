using System;
using System.Text;
using FinTale.Fishing;

namespace FinTale.Tests;

/// <summary>
/// T2 钓鱼核心的自动化验证（控制台运行器，无外部依赖）：
///   dotnet run --project tests/FinTale.Tests.csproj
/// 覆盖：状态流转不卡死、漏鱼/断线/脱钩失败路径、成功优先、暂停冻结、大间隔保护、
/// 默认参数时序范围（等待 60–180s、鱼讯 6–8s、遛鱼 10–20s）、随机种子可复现。
/// </summary>
internal static class Program
{
    private const double Step = 0.05;
    private static int _passed;
    private static int _failed;

    private static int Main()
    {
        Console.OutputEncoding = Encoding.UTF8;

        Run("完整流程：抛竿→等待→鱼讯→抬竿→遛鱼→成功→回待机", FullSuccessFlow);
        Run("漏鱼：鱼讯超时→失败(MissedBite)→自动回待机且可再次抛竿", MissedBite);
        Run("断线：一直按住→保护期后危险张力约1s→LineBroke", LineBroke);
        Run("松开卸力：张力回落且不涨进度", ReleaseDecaysTension);
        Run("低张力：进度耗尽→脱钩(HookOff)", SlackProgressExhaustion);
        Run("低张力：持续过久→按配置脱钩(SlackLimit)", SlackLimitHookOff);
        Run("完成捕获条件后直接判定成功（成功优先于同帧断线）", SuccessPriority);
        Run("暂停冻结：等待/遛鱼不推进，恢复后继续原阶段", PauseFreezes);
        Run("大时间间隔（休眠模拟）不直接推进玩法", LargeDeltaDropped);
        Run("默认参数：等待 60–180s、鱼讯 6–8s、遛鱼目标 10–20s（多种子）", DefaultTiming);
        Run("同一种子可复现、不同种子过程不同", SeedDeterminism);

        Console.WriteLine($"==== {_passed} 通过 / {_failed} 失败 ====");
        return _failed == 0 ? 0 : 1;
    }

    // ---------- 用例 ----------

    private static void FullSuccessFlow()
    {
        var s = new FishingSession(FastConfig(), 12345);
        Assert(s.Phase == FishingPhase.Idle, "初始应处于待机");

        double wait = ReachBite(s);
        Assert(wait >= 0.5 - 1e-9 && wait <= 0.75, $"等待时长应在 0.5~0.6s 附近，实际 {wait:0.###}");

        Assert(s.Hook(), "鱼讯期间抬竿应成功");
        Assert(s.Phase == FishingPhase.Fighting, "应进入遛鱼");
        Assert(Math.Abs(s.Progress - 0.15) < 1e-9 && Math.Abs(s.Tension - 0.35) < 1e-9, "初始进度/张力应取配置值");

        double fight = StepUntil(s, () => s.Phase != FishingPhase.Fighting, () => s.Tension < 0.6 && !s.IsTelegraphing, 120);
        Assert(s.Phase == FishingPhase.Result && s.IsSuccess, $"正常策略应成功，实际 Phase={s.Phase} Failure={s.Failure} t={fight:0.##}");
        Assert(s.Progress >= 1.0 - 1e-9, "成功后进度应为 1");

        double resultTime = StepUntil(s, () => s.Phase == FishingPhase.Idle, () => false, 5);
        Assert(s.Phase == FishingPhase.Idle, "结算展示后应自动回待机");
        Assert(resultTime >= 0.3 - 1e-9 && resultTime <= 0.5, $"结算展示应约 0.3s，实际 {resultTime:0.###}");
    }

    private static void MissedBite()
    {
        var s = new FishingSession(FastConfig(), 7);
        ReachBite(s);

        double t = StepUntil(s, () => s.Phase == FishingPhase.Result, () => false, 5);
        Assert(s.Failure == FailureReason.MissedBite && !s.IsSuccess, $"漏鱼应为 MissedBite，实际 {s.Failure}");
        Assert(t >= 1.0 - 1e-9 && t <= 1.2, $"鱼讯窗口约 1s，实际 {t:0.###}");

        StepUntil(s, () => s.Phase == FishingPhase.Idle, () => false, 2);
        Assert(s.Phase == FishingPhase.Idle, "漏鱼后应自动回待机");
        Assert(s.Cast(), "失败后应能再次抛竿（状态不卡死）");
    }

    private static void LineBroke()
    {
        var s = new FishingSession(FastConfig(), 99);
        ReachBite(s);
        Assert(s.Hook(), "抬竿应成功");

        double t = StepUntil(s, () => s.Phase != FishingPhase.Fighting, () => true, 10);
        Assert(s.Failure == FailureReason.LineBroke, $"一直按住应断线，实际 {s.Failure}");
        Assert(t >= 1.2 - 1e-9, $"抬竿保护期内不应断线，实际 {t:0.###}s");
        Assert(t <= 3.0, $"断线应发生在 2s 出头，实际 {t:0.##}s");
    }

    private static void ReleaseDecaysTension()
    {
        var s = new FishingSession(FastConfig(), 5);
        ReachBite(s);
        s.Hook();

        for (int i = 0; i < 6; i++)
            s.Advance(Step, true); // 0.3s 按住收线
        double tensionAfterReel = s.Tension;
        double progressAfterReel = s.Progress;
        Assert(tensionAfterReel > 0.35 && progressAfterReel > 0.15, "按住应收线：张力与进度都应上升");

        for (int i = 0; i < 6; i++)
            s.Advance(Step, false); // 0.3s 松开卸力
        Assert(s.Tension < tensionAfterReel - 0.05, $"松开应降张力：{tensionAfterReel:0.###} → {s.Tension:0.###}");
        Assert(Math.Abs(s.Progress - progressAfterReel) < 1e-9, "松开且未进入低张力区时进度不应变化");
        Assert(s.Phase == FishingPhase.Fighting, "应仍在遛鱼");
    }

    private static void SlackProgressExhaustion()
    {
        var s = new FishingSession(FastConfig(), 11);
        ReachBite(s);
        s.Hook();

        double t = StepUntil(s, () => s.Phase != FishingPhase.Fighting, () => false, 20);
        Assert(s.Failure == FailureReason.HookOff, $"一直松开应脱钩，实际 {s.Failure}");
        Assert(s.Progress <= 1e-9, $"应由进度耗尽触发，进度={s.Progress:0.###}");
        Assert(t >= 2.5 && t <= 4.0, $"进度耗尽约 3.1s，实际 {t:0.##}s");
    }

    private static void SlackLimitHookOff()
    {
        var cfg = new FishConfig
        {
            Id = "slack-test",
            DisplayName = "测试鱼",
            WaitMinSeconds = 0.5,
            WaitMaxSeconds = 0.6,
            BiteWindowSeconds = 1.0,
            ResultDisplaySeconds = 0.3,
            FightInitialProgress = 0.9,
            CalmPull = 0,
            PullIntervalMin = 9999,
            PullIntervalMax = 9999,
            DashFirstDelayMin = 9999,
            DashFirstDelayMax = 9999,
            MaxDashes = 0,
        };
        var s = new FishingSession(cfg, 3);
        ReachBite(s);
        s.Hook();

        double t = StepUntil(s, () => s.Phase != FishingPhase.Fighting, () => false, 20);
        Assert(s.Failure == FailureReason.HookOff, $"持续低张力应脱钩，实际 {s.Failure}");
        Assert(s.Progress > 0.1, $"应由低张力持续过久触发（进度尚未耗尽），进度={s.Progress:0.###}");
        Assert(t >= 5.0, $"低张力需持续约 5s 才脱钩，实际 {t:0.##}s");
    }

    private static void SuccessPriority()
    {
        var cfg = new FishConfig
        {
            Id = "prio-test",
            DisplayName = "测试鱼",
            WaitMinSeconds = 0.5,
            WaitMaxSeconds = 0.6,
            BiteWindowSeconds = 1.0,
            ResultDisplaySeconds = 0.3,
            FightInitialProgress = 1.0,
            HookProtectionSeconds = 0.0,
            DangerThreshold = 0.0,
            DangerGraceSeconds = 0.0,
        };
        var s = new FishingSession(cfg, 1);
        ReachBite(s);
        s.Hook();
        s.Advance(Step, false);
        Assert(s.Phase == FishingPhase.Result && s.IsSuccess, $"同帧满足成功与断线条件时应判成功，实际 {s.Failure}");
    }

    private static void PauseFreezes()
    {
        // 等待阶段暂停：计时冻结，恢复后继续原阶段
        var s = new FishingSession(FastConfig(), 21);
        Assert(s.Cast(), "Cast 应成功");
        s.Advance(Step, false);
        s.Pause(PauseReason.Manual);
        Assert(s.IsPaused && s.Phase == FishingPhase.Waiting && s.PhaseBeforePause == FishingPhase.Waiting, "等待中应可暂停并记录原阶段");

        for (int i = 0; i < 200; i++)
            s.Advance(Step, false); // 10s 模拟时间
        Assert(s.Phase == FishingPhase.Waiting, "暂停期间等待计时不应推进");

        s.Resume();
        double t = StepUntil(s, () => s.Phase == FishingPhase.Bite, () => false, 2);
        Assert(s.Phase == FishingPhase.Bite && t <= 0.65, $"恢复后应继续原等待阶段并很快进入鱼讯，用时 {t:0.###}s");

        // 遛鱼阶段暂挂：张力、进度、阶段全部冻结
        s.Hook();
        for (int i = 0; i < 6; i++)
            s.Advance(Step, true);
        double tension = s.Tension;
        double progress = s.Progress;
        s.Pause(PauseReason.LeftArea);
        Assert(s.IsPaused && s.PhaseBeforePause == FishingPhase.Fighting, "遛鱼中应可暂挂");

        for (int i = 0; i < 100; i++)
            s.Advance(Step, true); // 暂停期间无论持有与否都不推进
        Assert(s.Phase == FishingPhase.Fighting && s.Tension == tension && s.Progress == progress, "暂停期间张力/进度/阶段都不应变化");

        s.Resume();
        s.Advance(Step, true);
        Assert(s.Tension > tension, "恢复后应继续原遛鱼阶段");
    }

    private static void LargeDeltaDropped()
    {
        var s = new FishingSession(FastConfig(), 31);
        Assert(s.Cast(), "Cast 应成功");

        s.Advance(30.0, false); // 休眠/卡顿级大间隔：只能按 MaxStepSeconds=0.1 处理
        Assert(s.Phase == FishingPhase.Waiting, "大间隔不应直接推进等待阶段");

        StepUntil(s, () => s.Phase == FishingPhase.Bite, () => false, 2);
        s.Hook();
        s.Advance(60.0, true);
        Assert(s.Phase == FishingPhase.Fighting, "大间隔不应直接把遛鱼推进到失败");
        Assert(s.Tension <= 0.35 + 0.6 * 0.1 + 1e-9, $"大间隔只应推进 0.1s，张力={s.Tension:0.###}");
    }

    private static void DefaultTiming()
    {
        var cfg = new FishConfig { Id = "crucian", DisplayName = "鲫鱼" };
        Assert(cfg.WaitMinSeconds == 60 && cfg.WaitMaxSeconds == 180, "默认等待范围应为 60–180s");
        Assert(cfg.BiteWindowSeconds >= 6 && cfg.BiteWindowSeconds <= 8, "默认鱼讯窗口应在 6–8s");

        double minFight = double.MaxValue;
        double maxFight = 0;
        foreach (int seed in new[] { 101, 202, 303, 404, 505 })
        {
            var s = new FishingSession(cfg, seed);
            Assert(s.Cast(), "Cast 应成功");
            double wait = StepUntil(s, () => s.Phase == FishingPhase.Bite, () => false, 200);
            Assert(s.Phase == FishingPhase.Bite, $"seed={seed} 应在 200s 内进入鱼讯");
            Assert(wait >= 60 - 1e-9 && wait <= 180 + Step + 1e-9, $"seed={seed} 等待时长越界：{wait:0.##}s");

            Assert(s.Hook(), "抬竿应成功");
            // 简易“正常玩家”策略：张力高或冲刺预警时松开，其余按住
            double fight = StepUntil(s, () => s.Phase != FishingPhase.Fighting, () => s.Tension < 0.6 && !s.IsTelegraphing, 120);
            Assert(s.IsSuccess, $"seed={seed} 正常策略应成功，实际 {s.Failure}（{fight:0.##}s）");
            minFight = Math.Min(minFight, fight);
            maxFight = Math.Max(maxFight, fight);
        }

        // 目标：普通鱼成功遛鱼 10–20 秒（留 1.5s 边界余量）
        Assert(minFight >= 8.5 && maxFight <= 21.5, $"默认参数下成功遛鱼应在 10–20s 附近，实测 {minFight:0.#}~{maxFight:0.#}s");
        Console.WriteLine($"       实测（5 个种子，正常策略）：成功遛鱼 {minFight:0.#}~{maxFight:0.#}s");
    }

    private static void SeedDeterminism()
    {
        static double WaitTime(int seed)
        {
            var s = new FishingSession(FastConfig(), seed);
            return ReachBite(s);
        }

        static (double tension, double progress) Trace(int seed)
        {
            var s = new FishingSession(FastConfig(), seed);
            ReachBite(s);
            s.Hook();
            for (int i = 0; i < 40; i++)
                s.Advance(Step, i % 3 != 0);
            return (s.Tension, s.Progress);
        }

        Assert(WaitTime(42) == WaitTime(42), "同一种子等待时长应一致");
        var a = Trace(42);
        var b = Trace(42);
        var c = Trace(43);
        Assert(a.tension == b.tension && a.progress == b.progress, "同一种子遛鱼轨迹应完全一致");
        Assert(WaitTime(42) != WaitTime(43) || a.tension != c.tension || a.progress != c.progress, "不同种子应产生不同过程");
    }

    // ---------- 基础设施 ----------

    private static FishConfig FastConfig() => new()
    {
        Id = "test",
        DisplayName = "测试鱼",
        WaitMinSeconds = 0.5,
        WaitMaxSeconds = 0.6,
        BiteWindowSeconds = 1.0,
        ResultDisplaySeconds = 0.3,
    };

    private static double ReachBite(FishingSession s)
    {
        Assert(s.Cast(), "Cast 应成功");
        double t = StepUntil(s, () => s.Phase == FishingPhase.Bite, () => false, 2);
        Assert(s.Phase == FishingPhase.Bite, "应进入鱼讯");
        return t;
    }

    private static double StepUntil(FishingSession s, Func<bool> stop, Func<bool> reelHeld, double maxSeconds = 500)
    {
        double t = 0;
        while (!stop() && t < maxSeconds)
        {
            s.Advance(Step, reelHeld());
            t += Step;
        }
        return t;
    }

    private static void Run(string name, Action body)
    {
        try
        {
            body();
            _passed++;
            Console.WriteLine($"[PASS] {name}");
        }
        catch (Exception ex)
        {
            _failed++;
            Console.WriteLine($"[FAIL] {name}");
            Console.WriteLine($"       {ex.Message}");
        }
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition)
            throw new Exception(message);
    }
}
