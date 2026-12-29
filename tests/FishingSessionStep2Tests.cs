using System;
using System.Collections.Generic;
using FinTale.Fishing;

namespace FinTale.Tests;

/// <summary>
/// 第二步：松手抽鱼、直收跳过遛鱼、品质移除距离加成、成功事件一次触发与鱼行为方向偏好。
/// </summary>
internal static partial class Program
{
    private static void DrawHappensAtReleaseCast()
    {
        var fish = FastConfig();
        fish.DisplayName = "抽中的鱼";
        var requests = new List<CastDrawRequest>();
        int draws = 0;
        var s = new FishingSession(fish, 5, request =>
        {
            draws++;
            requests.Add(request);
            return FishDrawResult.Ok(fish);
        });

        Assert(s.BeginCharge(), "应可开始蓄力");
        Hold(s, 0.3, true);
        Assert(draws == 0 && s.LastDrawRequest == null, "蓄力中不应抽鱼");
        Assert(s.CancelFishing() && draws == 0 && s.Phase == FishingPhase.Idle, "取消蓄力不应消耗抽鱼机会");

        Assert(s.BeginCharge(), "再次蓄力");
        Hold(s, 0.2, true); // 0.2 / 0.8 = 0.25，近岸
        Assert(s.ReleaseCast(), "松手应抽鱼并成功抛竿");
        Assert(draws == 1 && requests.Count == 1, "松手时应只抽一次鱼");
        Assert(requests[0].Zone == FishZone.Near && Math.Abs(requests[0].RawPower - 0.25) < 1e-6,
            $"应按松手力度请求近岸：power={requests[0].RawPower:0.###} zone={requests[0].Zone}");
        Assert(s.Phase == FishingPhase.Casting && s.FishDisplayName == fish.DisplayName, "抽到鱼后进入抛竿飞行");

        Assert(s.CancelFishing() && draws == 1, "收杆不重新抽鱼或消耗机会");

        Assert(s.BeginCharge(), "第三次蓄力");
        Hold(s, 0.4, true); // 0.4 / 0.8 = 0.5，中距离
        Assert(s.ReleaseCast() && requests[1].Zone == FishZone.Middle, "0.5 应为中距离");
        Assert(s.CancelFishing(), "收杆");

        Assert(s.BeginCharge(), "第四次蓄力");
        Hold(s, 0.7, true); // 0.7 / 0.8 = 0.875，远水
        Assert(s.ReleaseCast() && requests[2].Zone == FishZone.Far, "0.875 应为远水");
        Assert(draws == 3 && s.LastDrawRequest is { Zone: FishZone.Far }, "每次松手各抽一次，取消不额外抽");
    }

    private static void DrawFailureCancelsCast()
    {
        var cfg = FastConfig();
        int attempts = 0;
        var s = new FishingSession(cfg, 8, _ =>
        {
            attempts++;
            return attempts switch
            {
                1 => FishDrawResult.Fail("当前条件下没有可钓的鱼"),
                2 => FishDrawResult.Fail("场景配置错误", isConfigError: true),
                _ => FishDrawResult.Ok(cfg),
            };
        });

        Assert(s.BeginCharge(), "开始蓄力");
        Hold(s, 0.2, true);
        Assert(!s.ReleaseCast(), "无候选时松手应取消本竿");
        Assert(s.Phase == FishingPhase.Idle && s.LastDrawError == "当前条件下没有可钓的鱼" && !s.LastDrawConfigError,
            "无候选应回到待机并记录原因");
        Assert(attempts == 1 && s.Catch == null, "失败不应产生渔获");

        Assert(s.BeginCharge(), "再次蓄力");
        Hold(s, 0.2, true);
        Assert(!s.ReleaseCast() && s.Phase == FishingPhase.Idle, "配置错误同样取消本竿");
        Assert(s.LastDrawError == "场景配置错误" && s.LastDrawConfigError, "应标记配置错误供记录");
        Assert(attempts == 2, "失败后重新蓄力不应重复抽鱼");

        Assert(s.BeginCharge(), "第三次蓄力");
        Hold(s, 0.2, true);
        Assert(s.LastDrawError == null, "重新蓄力应清除上次错误");
        Assert(s.ReleaseCast() && s.Phase == FishingPhase.Casting, "恢复正常后应能抛竿");
        Assert(attempts == 3, "每次松手尝试一次抽鱼");
    }

    private static void DirectCatchSkipsFightAndNormalQuality()
    {
        FishConfig direct = DifficultyPresets.BuildConfig(MakeDirectFish("green_algae", 15));
        direct.WaitMinSeconds = 0.5;
        direct.WaitMaxSeconds = 0.5;
        direct.BiteWindowSeconds = 1.0;
        var s = new FishingSession(direct, 17);
        int settled = 0;
        FishCatch? caught = null;
        s.CatchSettled += fish =>
        {
            settled++;
            caught = fish;
        };

        ReachBite(s);
        Assert(s.Phase == FishingPhase.Bite, "直收类仍应等待并进入鱼讯");
        Assert(s.Hook(), "鱼讯抬竿应成功");
        Assert(s.Phase == FishingPhase.Result && s.IsSuccess, "直收类应跳过遛鱼直接进入成功结算");
        Assert(caught != null && ReferenceEquals(s.Catch, caught) && caught.Quality == "普通" && caught.Price == 15,
            "直收类应固定普通品质与普通价，并在成功时触发事件");
        Assert(settled == 1, "直收成功只触发一次成功事件");
        Assert(s.DismissResult() && s.Phase == FishingPhase.Idle && s.Catch == null && settled == 1,
            "关闭结算不应再次触发成功事件");

        ReachBite(s);
        Assert(s.Hook() && s.IsSuccess && settled == 2, "第二次直收成功应再触发一次事件");
    }

    private static void SuccessEventFiresOnce()
    {
        var cfg = FastConfig();
        cfg.QualityRule = QualityRules.Rod;
        var s = new FishingSession(cfg, 12345);
        int settled = 0;
        FishCatch? shared = null;
        s.CatchSettled += fish =>
        {
            settled++;
            shared = fish;
        };
        ReachBite(s);
        s.Hook();
        StepUntil(s, () => s.Phase == FishingPhase.Result, () => Track(s), 60);
        Assert(s.IsSuccess && settled == 1 && ReferenceEquals(shared, s.Catch), "遛鱼成功应恰好触发一次成功事件");
        Hold(s, 0.5, false);
        Assert(s.Phase == FishingPhase.Result && settled == 1, "结算展示期间不应重复触发成功事件");
        Assert(s.DismissResult() && settled == 1, "关闭结算不应重复触发成功事件");
        Assert(s.PressScene() && s.Phase == FishingPhase.Charging, "关闭结算后再点击应开始蓄力");

        var missed = new FishingSession(FastConfig(), 7);
        int missedSettled = 0;
        missed.CatchSettled += _ => missedSettled++;
        ReachBite(missed);
        Hold(missed, 1.1, false);
        Assert(missed.Failure == FailureReason.MissedBite && missedSettled == 0, "漏鱼失败不应触发成功事件");
    }

    private static void CastPowerDoesNotAffectCatchQuality()
    {
        foreach (int seed in new[] { 5, 42, 2024 })
        {
            var low = new FishingSession(FastConfig(), seed);
            var high = new FishingSession(FastConfig(), seed);
            Cast(low, 0.15); // 轻抛近岸
            Cast(high, 0.7); // 高力度远水
            Assert(low.LastCastPower < 1.0 / 3.0 && high.LastCastPower >= 2.0 / 3.0,
                $"两竿应落在不同力度段：low={low.LastCastPower:0.###} high={high.LastCastPower:0.###}");
            Assert(low.CastDistanceT < high.CastDistanceT, "实际落点距离应仍由力度决定");

            StepUntil(low, () => low.Phase == FishingPhase.Bite, () => false, 2);
            StepUntil(high, () => high.Phase == FishingPhase.Bite, () => false, 2);
            low.Hook();
            high.Hook();
            StepUntil(low, () => low.Phase != FishingPhase.Fighting, () => Track(low), 60);
            StepUntil(high, () => high.Phase != FishingPhase.Fighting, () => Track(high), 60);
            Assert(low.IsSuccess && high.IsSuccess, "两竿简单跟踪均应成功");
            Assert(low.Catch!.Quality == high.Catch!.Quality && low.Catch.Price == high.Catch.Price,
                $"同种子同操作下品质不应受落点距离影响：{low.Catch.Quality}/{low.Catch.Price} vs {high.Catch.Quality}/{high.Catch.Price}");
        }
    }

    private static void BehaviorDirectionPreferenceAndBoundary()
    {
        static FishConfig Calm(double downChance, double start)
        {
            var cfg = FastConfig();
            cfg.FishMargin = 0.1;
            cfg.FightInitialFish = start;
            cfg.CalmSpeedMin = 0.4;
            cfg.CalmSpeedMax = 0.4;
            cfg.CalmPauseMin = 0;
            cfg.CalmPauseMax = 0;
            cfg.CalmMoveMin = 0.06;
            cfg.CalmMoveMax = 0.06;
            cfg.PullIntervalMin = 9999;
            cfg.PullIntervalMax = 9999;
            cfg.DashFirstDelayMin = 9999;
            cfg.DashFirstDelayMax = 9999;
            cfg.MaxDashes = 0;
            cfg.DownChance = downChance;
            return cfg;
        }

        static (int Down, int Up) CountDirections(double downChance)
        {
            var behavior = new FishBehavior(Calm(downChance, 0.5), new Random(42));
            behavior.Sample(0);
            double previous = behavior.Position;
            int down = 0, up = 0;
            for (double t = 0.05; t <= 20; t += 0.05)
            {
                behavior.Sample(t);
                if (behavior.Position < previous - 1e-9)
                    down++;
                else if (behavior.Position > previous + 1e-9)
                    up++;
                previous = behavior.Position;
            }
            return (down, up);
        }

        (int sinkerDown, int sinkerUp) = CountDirections(0.85);
        (int floaterDown, int floaterUp) = CountDirections(0.15);
        Assert(sinkerDown > sinkerUp * 2, $"高向下概率应明显更常向下：下={sinkerDown} 上={sinkerUp}");
        Assert(floaterUp > floaterDown * 2, $"低向下概率应明显更常向上：下={floaterDown} 上={floaterUp}");

        var bottom = new FishBehavior(Calm(1.0, 0.1), new Random(1));
        bottom.Sample(0.05);
        Assert(bottom.Position > 0.1 + 1e-6, $"底部边界应朝水域内（向上）移动：{bottom.Position:0.###}");

        var top = new FishBehavior(Calm(0.0, 0.9), new Random(1));
        top.Sample(0.05);
        Assert(top.Position < 0.9 - 1e-6, $"顶部边界应朝水域内（向下）移动：{top.Position:0.###}");

        // 难度预设生成的行为参数直接驱动运动时间线与冲刺次数
        FishConfig sinker = DifficultyPresets.BuildConfig(MakeFish("sinker_fish", behavior: "sinker"));
        FishConfig floater = DifficultyPresets.BuildConfig(MakeFish("floater_fish", behavior: "floater"));
        Assert(Math.Abs(sinker.DownChance - 0.65) < 1e-9 && Math.Abs(floater.DownChance - 0.35) < 1e-9,
            "下坠/漂浮预设应给出方向偏好");
        FishConfig smooth = DifficultyPresets.BuildConfig(
            MakeFish("smooth_fish", profile: FishProfiles.Normal, difficulty: 35, behavior: "smooth"));
        FishConfig dart = DifficultyPresets.BuildConfig(
            MakeFish("dart_fish", profile: FishProfiles.Normal, difficulty: 35, behavior: "dart"));
        Assert(smooth.MaxDashes == 2 && dart.MaxDashes == 4, "平滑/猛冲预设应改变冲刺次数");
    }

    /// <summary>超过 300 秒时间线窗口后鱼仍应继续运动，且同种子续生结果可复现。</summary>
    private static void BehaviorExtendsBeyondHorizon()
    {
        var cfg = new FishConfig();
        var behavior = new FishBehavior(cfg, new Random(7));
        var positions = new HashSet<double>();
        for (double t = 301; t <= 315; t += 0.25)
        {
            behavior.Sample(t);
            positions.Add(Math.Round(behavior.Position, 6));
        }
        Assert(positions.Count > 1, $"超过 300 秒后鱼不应停在最后位置（不同位置数 {positions.Count}）");

        var first = new FishBehavior(cfg, new Random(9));
        var second = new FishBehavior(cfg, new Random(9));
        first.Sample(345.5);
        second.Sample(345.5);
        Assert(Math.Abs(first.Position - second.Position) < 1e-12,
            $"超过 300 秒的续生时间线应同种子可复现：{first.Position:0.######} vs {second.Position:0.######}");
    }
}
