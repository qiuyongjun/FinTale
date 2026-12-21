using System;
using System.Collections.Generic;
using System.Text;
using FinTale.Fishing;

namespace FinTale.Tests;

/// <summary>
/// T2 钓鱼核心的自动化验证（控制台运行器，无外部依赖）：
///   dotnet run --project tests/FinTale.Tests.csproj
/// 遛鱼为星露谷式升降条（按住上浮/松开下沉，接鱼条与鱼重叠时进度上升、否则下降；无暂停/暂挂）。
/// 覆盖：状态流转不卡死、漏鱼/脱钩失败路径、升降条物理与边界、重叠判定与进度增减规则、
/// 冲刺预警先于冲刺、大间隔保护、默认参数时序范围（等待 60–180s、鱼讯 6–8s、遛鱼 10–20s）、随机种子可复现。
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
        Run("抛竿蓄力：按住越久力度越大、落点越远、有最小距离保护", ChargePowerAndCastDistance);
        Run("升降条物理：按住上浮、松开下沉、上下限夹取", BarPhysics);
        Run("不操作一直松开→进度耗尽→脱钩(HookOff)", EscapeWhenIgnored);
        Run("重叠才涨进度、离开就掉进度（静止鱼逐段验证）", OverlapProgressRule);
        Run("冲刺前约 0.7s 有预警，冲刺结束/结算后不再报预警", TelegraphBeforeDash);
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
        Assert(Math.Abs(s.BarCenter - 0.5) < 1e-9 && Math.Abs(s.FishPosition - 0.5) < 1e-9, "接鱼条与鱼应从配置初始位置开始");
        Assert(Math.Abs(s.Progress - 0.25) < 1e-9, "初始进度应取配置值");
        Assert(s.IsOverlap, "初始应在重叠状态（避免刚上钩就掉进度）");

        double fight = StepUntil(s, () => s.Phase != FishingPhase.Fighting, () => Track(s), 120);
        Assert(s.Phase == FishingPhase.Result && s.IsSuccess, $"跟住鱼应成功，实际 Phase={s.Phase} Failure={s.Failure} t={fight:0.##}");
        Assert(s.Progress >= 1.0 - 1e-9, "成功后进度应为 1");
        Assert(!s.IsTelegraphing && !s.IsDashing, "结算后不应再报告冲刺/预警");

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
        Assert(s.BeginCharge(), "失败后应能再次蓄力抛竿（状态不卡死）");
    }

    private static void ChargePowerAndCastDistance()
    {
        var cfg = FastConfig();

        // 满蓄力：封顶 1.0，距离 1.0；蓄力期间不会自动抛竿，飞行期间不会提前进入等待
        var s = new FishingSession(cfg, 1);
        Assert(s.Phase == FishingPhase.Idle, "初始应待机");
        Assert(!s.ReleaseCast(), "待机时松手不应抛竿");
        Assert(s.BeginCharge(), "待机可开始蓄力");
        Assert(s.Phase == FishingPhase.Charging && Math.Abs(s.ChargePower) < 1e-12, "蓄力应从 0 开始");
        Hold(s, 3.0, true);
        Assert(s.Phase == FishingPhase.Charging, "一直按住应保持蓄力，不会自动抛竿");
        Assert(Math.Abs(s.ChargePower - 1.0) < 1e-9, $"蓄满应封顶 1.0：{s.ChargePower:0.###}");
        Assert(s.ReleaseCast() && s.Phase == FishingPhase.Casting, "松开应抛竿进入飞行");
        Assert(Math.Abs(s.LastCastPower - 1.0) < 1e-9 && Math.Abs(s.CastDistanceT - 1.0) < 1e-9, "满力度落点应为最远（距离 1.0）");
        s.Advance(0.2, false);
        Assert(s.Phase == FishingPhase.Casting, "飞行 0.45s 内不应提前进入等待");
        StepUntil(s, () => s.Phase == FishingPhase.Waiting, () => false, 2);
        Assert(s.Phase == FishingPhase.Waiting, "飞行结束应进入等待");

        // 半蓄力：力度约 0.5，距离按线性映射落在中段
        var half = new FishingSession(cfg, 2);
        half.BeginCharge();
        Hold(half, 0.55, true);
        double powerBeforeRelease = half.ChargePower;
        Assert(powerBeforeRelease > 0.45 && powerBeforeRelease < 0.55, $"按住约半个蓄力时间力度应约 0.5：{powerBeforeRelease:0.###}");
        Assert(half.ReleaseCast(), "半蓄力松手也应抛竿");
        Assert(Math.Abs(half.CastDistanceT - half.DistanceTFor(half.LastCastPower)) < 1e-12, "落点距离应按力度线性映射");
        Assert(half.CastDistanceT > cfg.MinCastPowerT && half.CastDistanceT < 0.6, $"半力度落点应在中近段：{half.CastDistanceT:0.###}");

        // 轻点：力度很小但受最小落点距离保护；力度越大距离越远（单调）
        var tap = new FishingSession(cfg, 3);
        tap.BeginCharge();
        Hold(tap, 0.05, true);
        tap.ReleaseCast();
        Assert(tap.LastCastPower > 0 && tap.LastCastPower < 0.1, $"轻点力度应很小：{tap.LastCastPower:0.###}");
        Assert(tap.CastDistanceT >= cfg.MinCastPowerT - 1e-9, "轻点也不能抛到岸上（最小落点保护）");
        Assert(tap.CastDistanceT < half.CastDistanceT && half.CastDistanceT < 1.0, "力气越大抛得越远（单调）");
    }

    private static void BarPhysics()
    {
        var cfg = FastConfig();
        cfg.FightInitialProgress = 0.5;
        cfg.ProgressGainPerSecond = 0.00001;
        cfg.ProgressDecayPerSecond = 0.00001;
        var s = new FishingSession(cfg, 3);
        ReachBite(s);
        s.Hook();

        double half = cfg.BarHalfHeight;
        Assert(Math.Abs(s.BarCenter - 0.5) < 1e-9, "初始接鱼条应在 0.5");

        Hold(s, 0.3, true);
        Assert(Math.Abs(s.BarCenter - (0.5 + cfg.BarRiseSpeed * 0.3)) < 1e-6, $"按住应上浮：{s.BarCenter:0.####}");

        double before = s.BarCenter;
        Hold(s, 0.2, false);
        Assert(s.BarCenter < before && Math.Abs(s.BarCenter - (before - cfg.BarFallSpeed * 0.2)) < 1e-6, $"松开应下沉：{before:0.####} → {s.BarCenter:0.####}");

        Hold(s, 2.0, true);
        Assert(Math.Abs(s.BarCenter - (1 - half)) < 1e-9, $"上浮应夹在 1-半高：{s.BarCenter:0.####}");

        Hold(s, 3.0, false);
        Assert(Math.Abs(s.BarCenter - half) < 1e-9, $"下沉应夹在 低限：{s.BarCenter:0.####}");
        Assert(s.Phase == FishingPhase.Fighting, "物理测试期间应仍在遛鱼");
    }

    private static void EscapeWhenIgnored()
    {
        var s = new FishingSession(FastConfig(), 7);
        ReachBite(s);
        s.Hook();

        double t = StepUntil(s, () => s.Phase != FishingPhase.Fighting, () => false, 20);
        Assert(s.Failure == FailureReason.HookOff, $"一直不按应脱钩，实际 {s.Failure}");
        Assert(s.Progress <= 1e-9, $"应由进度耗尽触发，进度={s.Progress:0.###}");
        Assert(t >= 1.0 && t <= 12.0, $"脱钩用时异常：{t:0.##}s");
        Console.WriteLine($"       一直松开：约 {t:0.##}s 后脱钩（seed=7）");
    }

    private static void OverlapProgressRule()
    {
        // 静止鱼：不移动、不拉扯、不冲刺，位置恒为 0.5
        var cfg = FastConfig();
        cfg.CalmMoveMin = 0;
        cfg.CalmMoveMax = 0;
        cfg.PullIntervalMin = 9999;
        cfg.PullIntervalMax = 9999;
        cfg.DashFirstDelayMin = 9999;
        cfg.DashFirstDelayMax = 9999;
        cfg.MaxDashes = 0;

        var s = new FishingSession(cfg, 5);
        ReachBite(s);
        s.Hook();
        double p0 = s.Progress;
        double gain = cfg.ProgressGainPerSecond * Step;
        double decay = cfg.ProgressDecayPerSecond * Step;

        // 阶段 1：重叠（初始 bar=0.5 → 松开 0.2s 后 bar=0.372，|0.5-0.372|=0.128 ≤ 0.155 仍重叠）
        StepChecked(s, 4, false, expectOverlap: true);
        Assert(Math.Abs(s.Progress - (p0 + 4 * gain)) < 1e-9, $"重叠 0.2s 进度应 +4×{gain:0.####}，实际 {s.Progress:0.####}");

        // 阶段 2：继续松开 12 步（0.6s）：接鱼条先移动再判重叠，第 1 步 bar 0.372→0.34 即脱离重叠，
        // 之后落到底（0.11），全程进度持续流失
        double p1 = s.Progress;
        for (int i = 0; i < 12; i++)
        {
            double before = s.Progress;
            s.Advance(Step, false);
            Assert(!s.IsOverlap, $"松开期间不应重叠（第 {i + 1} 步）");
            Assert(s.Progress < before, $"未重叠时应掉进度（第 {i + 1} 步）");
        }
        Assert(Math.Abs(s.BarCenter - 0.11) < 1e-9, $"接鱼条应落到底：{s.BarCenter:0.###}");
        Assert(Math.Abs(s.Progress - (p1 - 12 * decay)) < 1e-9, $"阶段 2 进度应为 p1-12×decay，实际 {s.Progress:0.####}");

        // 阶段 3：按住上浮直到重新重叠，重叠中进度回升
        StepUntil(s, () => s.IsOverlap, () => true, 2);
        Assert(s.IsOverlap, "按住上浮后应重新重叠");
        double pOverlap = s.Progress;
        s.Advance(Step, true); // 重叠中继续按住一步（bar 0.362→0.398，仍在重叠区）
        Assert(s.IsOverlap && s.Progress > pOverlap, $"重新重叠后进度应回升：{pOverlap:0.####} → {s.Progress:0.####}");
        Assert(Math.Abs(s.FishPosition - 0.5) < 1e-12, "静止鱼位置应保持 0.5");

        static void StepChecked(FishingSession s, int steps, bool hold, bool expectOverlap)
        {
            for (int i = 0; i < steps; i++)
            {
                bool overlapBefore = s.IsOverlap;
                Assert(overlapBefore == expectOverlap, $"步骤前重叠状态应为 {expectOverlap}");
                double before = s.Progress;
                s.Advance(Step, hold);
                double delta = s.Progress - before;
                Assert(expectOverlap ? delta > 0 : delta < 0, $"重叠={expectOverlap} 时进度变化方向不对：Δ={delta:0.######}");
            }
        }
    }

    private static void TelegraphBeforeDash()
    {
        var s = new FishingSession(FastConfig(), 101);
        ReachBite(s);
        s.Hook();

        var telegraphStarts = new List<double>();
        var dashStarts = new List<double>();
        bool prevTelegraph = false, prevDash = false;
        double t = 0;
        while (s.Phase == FishingPhase.Fighting && t < 30)
        {
            s.Advance(Step, Track(s));
            t += Step;
            if (s.IsTelegraphing && !prevTelegraph)
                telegraphStarts.Add(t);
            if (s.IsDashing && !prevDash)
                dashStarts.Add(t);
            prevTelegraph = s.IsTelegraphing;
            prevDash = s.IsDashing;
        }

        Assert(dashStarts.Count >= 1, $"本轮应至少出现一次冲刺（t={t:0.##}）");
        foreach (double dashStart in dashStarts)
        {
            bool matched = false;
            foreach (double telegraphStart in telegraphStarts)
            {
                double lead = dashStart - telegraphStart;
                if (lead >= 0.55 && lead <= 0.85)
                    matched = true;
            }
            Assert(matched, $"冲刺 @{dashStart:0.##}s 前应有约 0.7s 的预警（预警开始：{string.Join(",", telegraphStarts)}）");
        }
        Assert(telegraphStarts.Count >= dashStarts.Count, "每次冲刺前都应有预警");
    }

    private static void LargeDeltaDropped()
    {
        var s = new FishingSession(FastConfig(), 31);
        Assert(s.BeginCharge(), "BeginCharge 应成功");

        s.Advance(30.0, true); // 休眠/卡顿级大间隔：只能按 MaxStepSeconds=0.1 处理
        Assert(s.Phase == FishingPhase.Charging, "大间隔不应自动抛竿");
        Assert(s.ChargePower <= 0.1 / 1.1 + 1e-9, $"大间隔只应推进 0.1s 蓄力：{s.ChargePower:0.###}");

        Assert(s.ReleaseCast(), "ReleaseCast 应成功");
        s.Advance(60.0, false);
        Assert(s.Phase == FishingPhase.Casting, "大间隔不应直接跳过飞行阶段");

        StepUntil(s, () => s.Phase == FishingPhase.Bite, () => false, 3);
        s.Hook();
        s.Advance(60.0, false);
        Assert(s.Phase == FishingPhase.Fighting, "大间隔不应直接推进遛鱼到结算");
        Assert(Math.Abs(s.BarCenter - (0.5 - 0.64 * 0.1)) < 1e-6, $"大间隔只应推进 0.1s，bar={s.BarCenter:0.###}");
    }

    private static void DefaultTiming()
    {
        var cfg = new FishConfig { Id = "crucian", DisplayName = "鲫鱼" };
        Assert(cfg.WaitMinSeconds == 60 && cfg.WaitMaxSeconds == 180, "默认等待范围应为 60–180s");
        Assert(cfg.BiteWindowSeconds >= 6 && cfg.BiteWindowSeconds <= 8, "默认鱼讯窗口应在 6–8s");
        Assert(Math.Abs(cfg.FightInitialBar - cfg.FightInitialFish) <= cfg.BarHalfHeight + cfg.FishHalfHeight, "默认初始位置应保证开局重叠");

        double minFight = double.MaxValue;
        double maxFight = 0;
        foreach (int seed in new[] { 101, 202, 303, 404, 505 })
        {
            var s = new FishingSession(cfg, seed);
            Cast(s, 0.5);
            double wait = StepUntil(s, () => s.Phase == FishingPhase.Bite, () => false, 200);
            Assert(s.Phase == FishingPhase.Bite, $"seed={seed} 应在 200s 内进入鱼讯");
            Assert(wait >= 60 - 1e-9 && wait <= 180 + Step + 1e-9, $"seed={seed} 等待时长越界：{wait:0.##}s");

            Assert(s.Hook(), "抬竿应成功");
            // 简易“正常玩家”策略：接鱼条追着鱼走（鱼偏上就按住，偏下就松开）
            double fight = StepUntil(s, () => s.Phase != FishingPhase.Fighting, () => Track(s), 120);
            Assert(s.IsSuccess, $"seed={seed} 正常跟踪应成功，实际 {s.Failure}（{fight:0.##}s）");
            minFight = Math.Min(minFight, fight);
            maxFight = Math.Max(maxFight, fight);
        }

        // 目标：普通鱼成功遛鱼 10–20 秒（留 1.5s 边界余量）
        Assert(minFight >= 8.5 && maxFight <= 21.5, $"默认参数下成功遛鱼应在 10–20s 附近，实测 {minFight:0.#}~{maxFight:0.#}s");
        Console.WriteLine($"       实测（5 个种子，简单跟踪策略）：成功遛鱼 {minFight:0.#}~{maxFight:0.#}s");
    }

    private static void SeedDeterminism()
    {
        static double WaitTime(int seed)
        {
            var s = new FishingSession(FastConfig(), seed);
            return ReachBite(s);
        }

        static List<(double pos, double progress)> Trace(int seed)
        {
            var result = new List<(double, double)>();
            var s = new FishingSession(FastConfig(), seed);
            ReachBite(s);
            s.Hook();
            for (int i = 0; i < 120 && s.Phase == FishingPhase.Fighting; i++)
            {
                s.Advance(Step, i % 4 < 2); // 固定的按/松节奏，只比较鱼与进度本身
                result.Add((s.FishPosition, s.Progress));
            }
            return result;
        }

        Assert(WaitTime(42) == WaitTime(42), "同一种子等待时长应一致");
        var a = Trace(42);
        var b = Trace(42);
        var c = Trace(43);
        Assert(a.Count > 0 && a.Count == b.Count, "同一种子轨迹长度应一致");
        for (int i = 0; i < a.Count; i++)
            Assert(a[i].pos == b[i].pos && a[i].progress == b[i].progress, "同一种子遛鱼轨迹应完全一致");
        bool differs = WaitTime(42) != WaitTime(43) || a.Count != c.Count;
        for (int i = 0; !differs && i < a.Count; i++)
            differs = a[i].pos != c[i].pos || a[i].progress != c[i].progress;
        Assert(differs, "不同种子应产生不同过程");
    }

    // ---------- 基础设施 ----------

    /// <summary>简单的“正常玩家”跟踪策略：鱼在接鱼条上方就按住上浮，否则松开下沉。</summary>
    private static bool Track(FishingSession s) => s.FishPosition > s.BarCenter;

    private static FishConfig FastConfig() => new()
    {
        Id = "test",
        DisplayName = "测试鱼",
        WaitMinSeconds = 0.5,
        WaitMaxSeconds = 0.6,
        BiteWindowSeconds = 1.0,
        ResultDisplaySeconds = 0.3,
    };

    private static void Cast(FishingSession s, double holdSeconds)
    {
        Assert(s.BeginCharge(), "BeginCharge 应成功");
        int steps = (int)Math.Round(holdSeconds / Step);
        for (int i = 0; i < steps; i++)
            s.Advance(Step, true);
        Assert(s.ReleaseCast(), "ReleaseCast 应成功");
        double flight = StepUntil(s, () => s.Phase == FishingPhase.Waiting, () => false, 5);
        Assert(s.Phase == FishingPhase.Waiting, "抛竿飞行后应进入等待");
        Assert(flight >= 0.45 - 1e-9 && flight <= 0.6, $"飞行应约 0.45s，实际 {flight:0.###}");
    }

    private static double ReachBite(FishingSession s, double holdSeconds = 0.5)
    {
        Cast(s, holdSeconds);
        double t = StepUntil(s, () => s.Phase == FishingPhase.Bite, () => false, 2);
        Assert(s.Phase == FishingPhase.Bite, "应进入鱼讯");
        return t;
    }

    private static void Hold(FishingSession s, double seconds, bool hold)
    {
        int steps = (int)Math.Round(seconds / Step);
        for (int i = 0; i < steps; i++)
            s.Advance(Step, hold);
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
