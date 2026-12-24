using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using FinTale.Fishing;
using FinTale.Gameplay;
using FinTale.Inventory;

namespace FinTale.Tests;

/// <summary>
/// 第一步：配置导入、时段天气筛选、力度分区、权重抽取与保底、难度预设、直收校验与品质计算。
/// </summary>
internal static partial class Program
{
    /// <summary>覆盖跨夜、换日余量和退出前已公布的天气。</summary>
    private static void ClockTransitions()
    {
        var clock = new FishingClock(1, new ClockState(0, FishingWeather.Sunny, 1, FishingWeather.Sunny));
        Assert(clock.TimelineMinute == 360, "从早晨六点开始");
        Assert(FishingClock.RunsInView(true, false) && FishingClock.RunsInView(false, false)
            && FishingClock.RunsInView(false, true), "钓场和悬浮球正常走时");
        if (FishingClock.RunsInView(true, true))
            clock.Advance(2400);
        Assert(clock.State.Seconds == 0 && clock.State.Streak == 1, "面板停留一整天不改变时间和天气");
        clock.Advance(120);
        Assert(clock.TimelineMinute == 420, "现实两分钟走一小时");
        clock.Advance(2040);
        Assert(clock.TimelineMinute == 1440, "午夜仍属于当天");
        clock.Advance(239.5);
        Assert(clock.TimelineMinute == 1559, "凌晨一点五十九仍可钓");
        var cast = clock.Condition;
        Assert(clock.Advance(0.5) && clock.TimelineMinute == 360, "两点换日");
        Assert(clock.State.Streak == 2 && clock.State.Forecast == FishingWeather.Rain, "连续晴天后必下雨");
        var resumed = new FishingClock(7, clock.State);
        Assert(resumed.State == clock.State, "重启保留预报");
        resumed.Advance(2402.5);
        Assert(resumed.State.Weather == FishingWeather.Rain && resumed.State.Streak == 1
            && resumed.TimelineMinute == 361 && resumed.State.Seconds == 2.5, "跨日保留余量");
        Assert(cast.Weather == FishingWeather.Sunny && cast.TimelineMinute == 1559, "松手条件保持不变");
        var invalid = new FishingClock(2, new ClockState(double.NaN, "bad", 3, "bad"));
        Assert(invalid.State.Seconds == 0 && invalid.State.Streak == 1, "异常进度回退");
    }

    /// <summary>用跨午夜的专用饵验证提示，不允许预览干扰下一竿。</summary>
    private static void BaitAvailability()
    {
        var fish = new FishSpecies
        {
            Id = "rare", DisplayName = "夜鱼", Profile = FishProfiles.Expert, RequiresCatch = "parent",
            Windows = new[] { AvailabilityWindow.Parse("19:00-02:00") }, Weather = FishingWeather.Rain
        };
        var parent = new FishSpecies { Id = "parent", DisplayName = "鲤鱼" };
        var other = new FishSpecies { Id = "other" };
        var scene = MakeScene("河流", new SceneSlot("rare", FishZone.Far, 1),
            new SceneSlot("parent", FishZone.Near, 1), new SceneSlot("other", FishZone.Far, 2));
        var catalog = new FishCatalog(new[] { fish, parent, other }, new[] { scene, MakeScene("海洋") });
        var picker = new FishPoolPicker(catalog, 11);
        var night = new FishingCondition(1470, FishingWeather.Rain, true, true);
        var away = picker.DescribeBait("rare", "海洋", night);
        Assert(!away.CanUse && away.Location.Contains("河流") && away.Status.Contains("切换"), "异地提示钓场");
        var locked = picker.DescribeBait("rare", "河流", night);
        Assert(!locked.CanUse && locked.Status.Contains("鲤鱼"), "告知前置鱼");
        picker.MarkLit("河流", "parent");
        var day = picker.DescribeBait("rare", "河流", new FishingCondition(600, FishingWeather.Sunny, true, true));
        Assert(!day.CanUse && day.Status.Contains("时段") && day.Status.Contains("雨天"), "同时说明时间天气");
        var ready = picker.DescribeBait("rare", "河流", night);
        Assert(ready.CanUse && ready.Location.Contains("远水") && ready.Conditions.Contains("19:00–02:00"), "跨夜可用");
        var control = new FishPoolPicker(catalog, 11);
        control.MarkLit("河流", "parent");
        for (int i = 0; i < 10; i++)
            Assert(picker.Draw("河流", FishZone.Far, night) == control.Draw("河流", FishZone.Far, night), "预览不耗随机数");
        picker.MarkLit("河流", "rare");
        picker.RestoreDuplicateCount("河流", FishZone.Far, FishingRules.DuplicateLimit);
        var blocked = picker.DescribeBait("rare", "河流", night);
        Assert(!blocked.CanUse && blocked.Status.Contains("保底"), "保底排除目标时灰显");
        Assert(picker.DescribeBait(Tackle.Universal, "河流", night).CanUse, "通用饵不受专用饵条件限制");
    }

    private static void RulesMatchCatalogJson()
    {
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(CatalogJsonPath()));
        JsonElement root = document.RootElement;
        JsonElement rules = root.GetProperty("rules");

        // 规则数值唯一来源是 fintale-catalog.json；修改 JSON 后需重新运行 tools/import_fish_catalog.py 生成 FishingRules.Generated.cs。
        Assert(FishingRules.DefaultUseTime == rules.GetProperty("use_time").GetBoolean(),
            "时间筛选应与规则一致（修改 JSON 后请重新运行 tools/import_fish_catalog.py）");
        Assert(FishingRules.DefaultUseWeather == rules.GetProperty("use_weather").GetBoolean(),
            "天气筛选应与规则一致（修改 JSON 后请重新运行 tools/import_fish_catalog.py）");
        Assert(root.GetProperty("duplicate_limit").GetInt32() == FishingRules.DuplicateLimit && FishingRules.DuplicateLimit == 4,
            "保底次数应为 4");
        Assert(Math.Abs(rules.GetProperty("bite_seconds").GetDouble() - FishingRules.BiteWindowSeconds) < 1e-9,
            "鱼讯窗口应与规则一致");
        Assert(Math.Abs(rules.GetProperty("bar_half_height").GetDouble() - FishingRules.BarHalfHeight) < 1e-9,
            "统一条长应与配置一致");
        Assert(Math.Abs(rules.GetProperty("initial_progress").GetDouble() - FishingRules.InitialProgress) < 1e-9,
            "初始进度应与规则一致");
        Assert(rules.GetProperty("perfect_rank_bonus").GetInt32() == FishingRules.PerfectRankBonus,
            "完美升档应与规则一致");
        Assert(ParseClockMinutes(rules.GetProperty("day_start").GetString()!) == FishingRules.DayStartClockMinute
            && ParseClockMinutes(rules.GetProperty("day_end").GetString()!) == FishingRules.DayEndClockMinute
            && FishingRules.DayEndTimelineMinute == 24 * 60 + FishingRules.DayEndClockMinute
            && FishingRules.DayLengthMinutes == FishingRules.DayEndTimelineMinute - FishingRules.DayStartClockMinute,
            "游戏日起止与时间轴常量应与规则一致（修改 JSON 后请重新运行 tools/import_fish_catalog.py）");
        Assert(rules.GetProperty("real_minutes_per_game_day").GetInt32() == (int)FishingRules.RealMinutesPerGameDay,
            "现实 40 分钟一个游戏日应一致");
        Assert(rules.GetProperty("max_consecutive_same_weather_days").GetInt32() == FishingRules.MaxConsecutiveSameWeatherDays,
            "连续同天气天数应一致");
        Assert(FishingRules.WeatherCodes.SequenceEqual(
                rules.GetProperty("weather_codes").EnumerateArray().Select(e => e.GetString()!)),
            "天气代码应一致");
        Assert(FishingRules.QualityOrder.SequenceEqual(
                rules.GetProperty("quality_order").EnumerateArray().Select(e => e.GetString()!)),
            "品质顺序应一致");
        Assert(FishingRules.QualityNames.SequenceEqual(
                rules.GetProperty("quality_names").EnumerateArray().Select(e => e.GetString()!))
            && ItemQuality.Names.SequenceEqual(FishingRules.QualityNames),
            "品质名称应与规则一致并供库存共用（修改 JSON 后请重新运行 tools/import_fish_catalog.py）");

        JsonElement quality = rules.GetProperty("quality_percent");
        Assert(quality.EnumerateObject().Count() == FishingRules.QualityPercent.Count, "鱼竿档位数量应一致");
        foreach (JsonProperty rod in quality.EnumerateObject())
        {
            int[] actual = rod.Value.EnumerateArray().Select(e => e.GetInt32()).ToArray();
            Assert(FishingRules.QualityPercent.TryGetValue(rod.Name, out int[]? expected), $"缺少鱼竿规则：{rod.Name}");
            Assert(expected!.SequenceEqual(actual), $"鱼竿 {rod.Name} 品质概率不一致");
            Assert(actual.Sum() == 100, $"鱼竿 {rod.Name} 品质概率之和应为 100");
        }

        JsonElement profiles = rules.GetProperty("profiles");
        Assert(profiles.EnumerateObject().Count() == FishingRules.Profiles.Count, "难度档位数量应一致");
        foreach (JsonProperty entry in profiles.EnumerateObject())
        {
            Assert(FishingRules.Profiles.TryGetValue(entry.Name, out DifficultyProfile? profile), $"缺少难度档位：{entry.Name}");
            JsonElement value = entry.Value;
            Assert(profile!.Label == value.GetProperty("label").GetString(), $"{entry.Name} 标签不一致");
            Assert(profile.MaxDifficulty == value.GetProperty("max_difficulty").GetInt32(), $"{entry.Name} 难度上限不一致");
            double[] wait = value.GetProperty("wait_seconds").EnumerateArray().Select(e => e.GetDouble()).ToArray();
            Assert(Math.Abs(profile.WaitMinSeconds - wait[0]) < 1e-9 && Math.Abs(profile.WaitMaxSeconds - wait[1]) < 1e-9,
                $"{entry.Name} 等待区间不一致");
            Assert(profile.WaitMinSeconds > 0 && profile.WaitMaxSeconds <= 30, $"{entry.Name} 等待区间应不超过 30 秒");
            if (entry.Name == FishProfiles.Direct)
            {
                Assert(value.EnumerateObject().All(prop => prop.Name is "label" or "max_difficulty" or "wait_seconds"),
                    "直收档不应包含遛鱼参数");
                continue;
            }

            Assert(Math.Abs(profile.IntervalScale - value.GetProperty("interval_scale").GetDouble()) < 1e-9,
                $"{entry.Name} 停顿与冲刺间隔倍率不一致");
            Assert(Math.Abs(profile.ProgressGainPerSecond - value.GetProperty("progress_gain_per_second").GetDouble()) < 1e-9,
                $"{entry.Name} 进度增速不一致");
            Assert(Math.Abs(profile.ProgressDecayPerSecond - value.GetProperty("progress_decay_per_second").GetDouble()) < 1e-9,
                $"{entry.Name} 进度回退不一致");
            double[] calm = value.GetProperty("calm_speed").EnumerateArray().Select(e => e.GetDouble()).ToArray();
            Assert(Math.Abs(profile.CalmSpeedMin - calm[0]) < 1e-9 && Math.Abs(profile.CalmSpeedMax - calm[1]) < 1e-9,
                $"{entry.Name} 游动速度不一致");
            Assert(profile.MaxDashes == value.GetProperty("max_dashes").GetInt32(), $"{entry.Name} 最多冲刺不一致");
            Assert(Math.Abs(profile.DashTelegraphSeconds - value.GetProperty("dash_telegraph_seconds").GetDouble()) < 1e-9,
                $"{entry.Name} 冲刺预警不一致");
        }

        JsonElement modifiers = rules.GetProperty("behavior_modifiers");
        Assert(modifiers.EnumerateObject().Count() == FishingRules.BehaviorModifiers.Count, "行为修正数量应一致");
        foreach (JsonProperty entry in modifiers.EnumerateObject())
        {
            Assert(FishingRules.BehaviorModifiers.TryGetValue(entry.Name, out BehaviorModifier? modifier),
                $"缺少行为修正：{entry.Name}");
            int delta = entry.Value.TryGetProperty("max_dashes_delta", out JsonElement d) ? d.GetInt32() : 0;
            double down = entry.Value.TryGetProperty("down_chance", out JsonElement dc) ? dc.GetDouble() : 0.5;
            Assert(modifier!.MaxDashesDelta == delta, $"行为 {entry.Name} 冲刺修正不一致");
            Assert(Math.Abs((modifier.DownChance ?? 0.5) - down) < 1e-9, $"行为 {entry.Name} 向下概率不一致");
        }

        JsonElement items = root.GetProperty("items");
        Assert(items.EnumerateObject().Count() == 77, "应有 77 种渔获");
        int slotTotal = 0;
        foreach (JsonProperty scene in root.GetProperty("scenes").EnumerateObject())
        {
            foreach (JsonElement slot in scene.Value.EnumerateArray())
            {
                slotTotal++;
                string fishId = slot.GetProperty("id").GetString()!;
                Assert(items.TryGetProperty(fishId, out JsonElement item), $"场景引用了未知鱼种：{fishId}");
                int weight = slot.GetProperty("weight").GetInt32();
                Assert(weight > 0, $"鱼种 {fishId} 权重应大于 0");
                string zone = slot.GetProperty("zone").GetString()!;
                Assert(zone is "near" or "middle" or "far", $"鱼种 {fishId} 分区无效：{zone}");
                if (item.GetProperty("mode").GetString() == FishModes.Direct)
                {
                    Assert(item.GetProperty("difficulty").ValueKind == JsonValueKind.Null, $"直收鱼 {fishId} 不应有难度分值");
                    Assert(item.GetProperty("profile").GetString() == FishProfiles.Direct, $"直收鱼 {fishId} 应使用 direct 档位");
                    Assert(item.GetProperty("quality_rule").GetString() == QualityRules.NormalOnly, $"直收鱼 {fishId} 应固定普通品质");
                }
                else
                {
                    Assert(FishingRules.ProfileForDifficulty(item.GetProperty("difficulty").GetInt32())
                        == item.GetProperty("profile").GetString(), $"鱼种 {fishId} 难度档位与分值不一致");
                }
                foreach (JsonElement window in item.GetProperty("availability").GetProperty("windows").EnumerateArray())
                {
                    string windowText = $"{window[0].GetString()}-{window[1].GetString()}";
                    AvailabilityWindow.Parse(windowText);
                }
            }
        }
        Assert(slotTotal == 80, $"图鉴格应为 80，实际 {slotTotal}");
        Assert(root.GetProperty("scenes").GetProperty("river").GetArrayLength() == 26
            && root.GetProperty("scenes").GetProperty("ocean").GetArrayLength() == 32
            && root.GetProperty("scenes").GetProperty("underground").GetArrayLength() == 22,
            "三场景图鉴数应为 26/32/22");

        // 全铱星目标：排除「其他」类固定普通品质条目，河流 24、海洋 30、地下河 20，共 74 格。
        int iridiumTotal = 0;
        foreach ((string sceneId, int expected) in new[] { ("river", 24), ("ocean", 30), ("underground", 20) })
        {
            int eligible = 0;
            foreach (JsonElement slot in root.GetProperty("scenes").GetProperty(sceneId).EnumerateArray())
            {
                string fishId = slot.GetProperty("id").GetString()!;
                string qualityRule = items.GetProperty(fishId).TryGetProperty("quality_rule", out JsonElement rule)
                    ? rule.GetString()!
                    : QualityRules.Rod;
                if (qualityRule != QualityRules.NormalOnly)
                    eligible++;
            }
            Assert(eligible == expected, $"{sceneId} 可铱星图鉴格应为 {expected}，实际 {eligible}");
            iridiumTotal += eligible;
        }
        Assert(iridiumTotal == 74, $"全铱星目标总数应为 74，实际 {iridiumTotal}");

        // 河流初始概率与说明中的示例一致：按区权重之和计算。
        var river = new Dictionary<string, (string Zone, int Weight)>();
        foreach (JsonElement slot in root.GetProperty("scenes").GetProperty("river").EnumerateArray())
            river[slot.GetProperty("id").GetString()!] = (slot.GetProperty("zone").GetString()!, slot.GetProperty("weight").GetInt32());
        int nearTotal = river.Where(kv => kv.Value.Zone == "near").Sum(kv => kv.Value.Weight);
        int middleTotal = river.Where(kv => kv.Value.Zone == "middle").Sum(kv => kv.Value.Weight);
        int farTotal = river.Where(kv => kv.Value.Zone == "far").Sum(kv => kv.Value.Weight);
        Assert(nearTotal == 123 && middleTotal == 105 && farTotal == 100,
            $"河流各段权重和异常：{nearTotal}/{middleTotal}/{farTotal}");
        Assert(river["carp"].Weight == 25 && Math.Abs(river["carp"].Weight / (double)nearTotal - 0.2033) < 0.0001,
            "鲤鱼初始概率应为 20.33%");
        Assert(river["sunfish"].Weight == 20 && Math.Abs(river["sunfish"].Weight / (double)nearTotal - 0.1626) < 0.0001,
            "太阳鱼初始概率应为 16.26%");
        Assert(river["bream"].Weight == 14 && Math.Abs(river["bream"].Weight / (double)nearTotal - 0.1138) < 0.0001,
            "鲷鱼初始概率应为 11.38%");
        Assert(river["chub"].Weight == 25 && Math.Abs(river["chub"].Weight / (double)middleTotal - 0.2381) < 0.0001,
            "鲢鱼初始概率应为 23.81%");
        Assert(river["midnight_carp"].Weight == 8 && Math.Abs(river["midnight_carp"].Weight / (double)middleTotal - 0.0762) < 0.0001,
            "午夜鲤鱼初始概率应为 7.62%");
        Assert(river["catfish"].Weight == 6 && Math.Abs(river["catfish"].Weight / (double)middleTotal - 0.0571) < 0.0001,
            "鲶鱼初始概率应为 5.71%");
        Assert(river["lingcod"].Weight == 6 && Math.Abs(river["lingcod"].Weight / (double)farTotal - 0.06) < 0.0001,
            "蛇齿单线鱼初始概率应为 6.00%");
    }

    private static void ZoneBoundaries()
    {
        Assert(CastZones.ZoneFor(0) == FishZone.Near, "力度 0 应为近岸");
        Assert(CastZones.ZoneFor(1.0 / 3.0 - 1e-9) == FishZone.Near, "1/3 略小应为近岸");
        Assert(CastZones.ZoneFor(1.0 / 3.0) == FishZone.Middle, "1/3 应为中距离");
        Assert(CastZones.ZoneFor(2.0 / 3.0 - 1e-9) == FishZone.Middle, "2/3 略小应为中距离");
        Assert(CastZones.ZoneFor(2.0 / 3.0) == FishZone.Far, "2/3 应为远水");
        Assert(CastZones.ZoneFor(1) == FishZone.Far, "力度 1 应为远水");
        Assert(CastZones.ZoneFor(-0.5) == FishZone.Near && CastZones.ZoneFor(1.5) == FishZone.Far, "越界力度应按 0–1 夹取");
        Assert(CastZones.Label(FishZone.Near) == "近岸" && CastZones.Label(FishZone.Middle) == "中距离"
            && CastZones.Label(FishZone.Far) == "远水", "分区名称应正确");

        CastSnapshot snapshot = CastSnapshot.Capture("river", 1.0 / 3.0, 720, FishingWeather.Sunny);
        Assert(snapshot.SceneId == "river" && snapshot.Zone == FishZone.Middle && snapshot.RawPower == 1.0 / 3.0,
            "松手快照应记录场景、原始力度与分区");
        Assert(snapshot.Rod == FishingRods.Default && FishingRods.Default == FishingRods.Bamboo,
            "首版默认鱼竿应为竹鱼竿");
        Assert(snapshot.Condition.UseTime && snapshot.Condition.UseWeather, "快照默认开启时间与天气开关");
    }

    private static void AvailabilityTimeAndWindows()
    {
        FishSpecies catfish = MakeFish("catfish", weather: FishingWeather.Rain,
            windows: new[] { AvailabilityWindow.Parse("06:00-00:00") });
        FishSpecies midnight = MakeFish("midnight_carp",
            windows: new[] { AvailabilityWindow.Parse("22:00-02:00") });
        FishSpecies albacore = MakeFish("albacore",
            windows: new[] { AvailabilityWindow.Parse("06:00-11:00"), AvailabilityWindow.Parse("18:00-02:00") });
        FishSpecies allDay = MakeFish("all_day");

        Assert(IsTimeAvailable(catfish, 6, 0) && IsTimeAvailable(catfish, 23, 59), "鲶鱼 06:00 与 23:59 应可钓");
        Assert(!IsTimeAvailable(catfish, 5, 59) && !IsTimeAvailable(catfish, 0, 0) && !IsTimeAvailable(catfish, 1, 0),
            "鲶鱼 00:00 截止，之后至 06:00 不可钓");
        Assert(!IsTimeAvailable(midnight, 21, 59), "午夜鲤鱼 22:00 前不可钓");
        Assert(IsTimeAvailable(midnight, 22, 0) && IsTimeAvailable(midnight, 23, 59), "午夜鲤鱼 22:00 起可钓");
        Assert(IsTimeAvailable(midnight, 0, 0) && IsTimeAvailable(midnight, 1, 59), "午夜鲤鱼跨午夜至次日 01:59 可钓");
        Assert(!IsTimeAvailable(midnight, 2, 0), "午夜鲤鱼到次日 02:00 截止");
        Assert(!IsTimeAvailable(albacore, 5, 59) && IsTimeAvailable(albacore, 6, 0) && IsTimeAvailable(albacore, 10, 59),
            "青花鱼第一段 06:00–11:00 左闭右开");
        Assert(!IsTimeAvailable(albacore, 11, 0) && !IsTimeAvailable(albacore, 17, 59),
            "青花鱼 11:00 至 18:00 前不可钓");
        Assert(IsTimeAvailable(albacore, 18, 0) && IsTimeAvailable(albacore, 1, 59) && !IsTimeAvailable(albacore, 2, 0),
            "青花鱼第二段 18:00–次日 02:00 左闭右开");
        Assert(IsTimeAvailable(allDay, 6, 0) && IsTimeAvailable(allDay, 12, 0) && IsTimeAvailable(allDay, 1, 59),
            "全天鱼在游戏日内任意时刻可钓");
        Assert(!IsTimeAvailable(allDay, 5, 59) && !IsTimeAvailable(allDay, 2, 0), "游戏日 06:00–次日 02:00 之外不刷新");

        FishingCondition ignoreTime = FishingCondition.FromClock(5, 59, FishingWeather.Sunny, false, false);
        Assert(FishAvailability.Check(catfish, ignoreTime).IsAvailable, "时间开关关闭时忽略不可钓时段");
        AvailabilityCheck timedOut = FishAvailability.Check(catfish,
            FishingCondition.FromClock(1, 0, FishingWeather.Rain, true, false));
        Assert(!timedOut.TimeMet && timedOut.PrerequisiteMet && timedOut.WeatherMet, "判定结果应区分未满足的条件");
    }

    private static void WeatherSwitchCombinations()
    {
        FishSpecies sunny = MakeFish("sunfish", weather: FishingWeather.Sunny,
            windows: new[] { AvailabilityWindow.Parse("06:00-19:00") });
        FishSpecies anyWeather = MakeFish("any_weather");

        Assert(Available(sunny, 12, 0, FishingWeather.Rain, false, false), "两个开关关闭时天气与时段都不限制");
        Assert(Available(sunny, 20, 0, FishingWeather.Rain, false, false), "两个开关关闭时时段不限制");

        Assert(Available(sunny, 20, 0, FishingWeather.Sunny, false, true), "仅天气开启：晴天 20:00 仍可钓");
        Assert(!Available(sunny, 12, 0, FishingWeather.Rain, false, true), "仅天气开启：雨天太阳鱼不可钓");
        Assert(Available(anyWeather, 12, 0, FishingWeather.Rain, false, true), "不限天气的鱼在雨天可钓");

        Assert(Available(sunny, 12, 0, FishingWeather.Rain, true, false), "仅时间开启：12:00 忽略雨天");
        Assert(!Available(sunny, 20, 0, FishingWeather.Sunny, true, false), "仅时间开启：19:00 后太阳鱼不可钓");

        Assert(Available(sunny, 12, 0, FishingWeather.Sunny, true, true), "两个开关开启：晴天 12:00 可钓");
        Assert(!Available(sunny, 12, 0, FishingWeather.Rain, true, true), "两个开关开启：雨天不可钓");
        Assert(!Available(sunny, 20, 0, FishingWeather.Sunny, true, true), "两个开关开启：19:00 后不可钓");

        AvailabilityCheck bothBad = FishAvailability.Check(sunny,
            FishingCondition.FromClock(20, 0, FishingWeather.Rain, true, true));
        Assert(!bothBad.TimeMet && !bothBad.WeatherMet && bothBad.PrerequisiteMet, "应分别给出缺少的时段与天气");
    }

    private static void PrerequisiteAndSecondGeneration()
    {
        FishSpecies parent = MakeFish("legend");
        FishSpecies child = MakeFish("legend_ii", requires: "legend");
        SceneCatalog sceneA = MakeScene("a",
            new SceneSlot("legend", FishZone.Far, 1), new SceneSlot("legend_ii", FishZone.Far, 1));
        SceneCatalog sceneB = MakeScene("b",
            new SceneSlot("legend", FishZone.Far, 1), new SceneSlot("legend_ii", FishZone.Far, 1));
        var catalog = new FishCatalog(new[] { parent, child }, new[] { sceneA, sceneB });
        var picker = new FishPoolPicker(catalog, 7);
        FishingCondition condition = DefaultCondition();

        Assert(!FishAvailability.Check(child, condition).PrerequisiteMet, "未钓获前置时二代应显示缺少前置");
        PickResult first = picker.DrawWithRoll("a", FishZone.Far, condition, 0);
        Assert(first.Success && first.Fish!.Id == "legend", "未钓到前置时二代不应进入候选");
        Throws<ArgumentOutOfRangeException>(() => picker.DrawWithRoll("a", FishZone.Far, condition, 1),
            "前置未满足时候选仅剩一代（权重和 1）");
        Assert(!picker.IsLit("a", "legend"), "抽鱼本身不应点亮图鉴");

        Assert(picker.RecordCatch("a", FishZone.Far, "legend"), "首次钓获前置应为新鱼");
        Assert(FishAvailability.Check(child, condition, picker.LocalCaught("a")).PrerequisiteMet, "当地钓获前置后应满足前置");
        PickResult second = picker.DrawWithRoll("a", FishZone.Far, condition, 1);
        Assert(second.Success && second.Fish!.Id == "legend_ii", "一代首次钓获后二代应立即进入候选");

        Assert(picker.DrawWithRoll("b", FishZone.Far, condition, 0).Fish?.Id == "legend", "其他场景仍应只出前置");
        Throws<ArgumentOutOfRangeException>(() => picker.DrawWithRoll("b", FishZone.Far, condition, 1),
            "前置只认当地钓获，场景 b 的二代仍不可钓");

        var restored = new FishPoolPicker(catalog, 1);
        restored.MarkLit("a", "legend");
        Assert(restored.IsLit("a", "legend") && !restored.IsLit("b", "legend"), "读档点亮只影响指定场景");
        Assert(restored.DrawWithRoll("a", FishZone.Far, condition, 1).Fish?.Id == "legend_ii", "恢复已点亮前置后二代可钓");
    }

    private static void WeightedDrawAndStableOrder()
    {
        FishSpecies a = MakeFish("a");
        FishSpecies b = MakeFish("b");
        FishSpecies c = MakeFish("c");
        SceneCatalog scene = MakeScene("s",
            new SceneSlot("a", FishZone.Near, 25),
            new SceneSlot("b", FishZone.Near, 20),
            new SceneSlot("c", FishZone.Near, 5));
        var catalog = new FishCatalog(new[] { a, b, c }, new[] { scene });
        var picker = new FishPoolPicker(catalog, 42);
        FishingCondition condition = DefaultCondition();

        Assert(picker.DrawWithRoll("s", FishZone.Near, condition, 0).Fish?.Id == "a", "点数 0 应落在第一个鱼种");
        Assert(picker.DrawWithRoll("s", FishZone.Near, condition, 24).Fish?.Id == "a", "点数 24 仍应为 a（权重 25）");
        Assert(picker.DrawWithRoll("s", FishZone.Near, condition, 25).Fish?.Id == "b", "点数 25 应进入 b（累加边界）");
        Assert(picker.DrawWithRoll("s", FishZone.Near, condition, 44).Fish?.Id == "b", "点数 44 仍应为 b");
        Assert(picker.DrawWithRoll("s", FishZone.Near, condition, 45).Fish?.Id == "c", "点数 45 应进入 c");
        Assert(picker.DrawWithRoll("s", FishZone.Near, condition, 49).Fish?.Id == "c", "点数 49 仍应为 c");
        Throws<ArgumentOutOfRangeException>(() => picker.DrawWithRoll("s", FishZone.Near, condition, -1), "负数点数应被拒绝");
        Throws<ArgumentOutOfRangeException>(() => picker.DrawWithRoll("s", FishZone.Near, condition, 50), "超出权重和的点数应被拒绝");
        Assert(picker.DuplicateCount("s", FishZone.Near) == 0 && !picker.IsLit("s", "a"), "抽鱼不应改变保底或图鉴状态");

        var pickerA = new FishPoolPicker(catalog, 12345);
        var pickerB = new FishPoolPicker(catalog, 12345);
        for (int i = 0; i < 20; i++)
            Assert(pickerA.Draw("s", FishZone.Near, condition).Fish!.Id == pickerB.Draw("s", FishZone.Near, condition).Fish!.Id,
                "同种子随机序列应可复现");
    }

    /// <summary>场景和鱼种都必须能从无前置的条目开始逐步解锁。</summary>
    private static void CatalogPrerequisites()
    {
        var a = new SceneSlot("a", FishZone.Near, 1);
        var b = new SceneSlot("b", FishZone.Far, 1);
        var valid = new[] { MakeFish("a"), MakeFish("b", requires: "a") };
        var together = new[] { MakeScene("river", b, a) };
        new FishCatalog(valid, together).ValidatePrerequisites();
        var split = new FishCatalog(valid, new[] { MakeScene("river", a), MakeScene("ocean", b) });
        Throws<InvalidOperationException>(split.ValidatePrerequisites, "不能依赖其他钓场的前置鱼");
        var loop = new FishCatalog(new[] { MakeFish("a", requires: "b"), valid[1] }, together);
        Throws<InvalidOperationException>(loop.ValidatePrerequisites, "鱼种相互依赖应报错");
        var scenes = new FishCatalog(valid, new[]
        {
            new SceneCatalog { Id = "river", PrerequisiteScene = "ocean" },
            new SceneCatalog { Id = "ocean", PrerequisiteScene = "river" },
        });
        Throws<InvalidOperationException>(scenes.ValidatePrerequisites, "场景相互依赖应报错");
    }

    private static void NoCandidateAndConfigError()
    {
        FishSpecies any = MakeFish("any");
        FishSpecies rainy = MakeFish("rainy", weather: FishingWeather.Rain,
            windows: new[] { AvailabilityWindow.Parse("06:00-00:00") });
        FishSpecies farOnly = MakeFish("far_only");
        SceneCatalog scene = MakeScene("s",
            new SceneSlot("any", FishZone.Near, 1), new SceneSlot("rainy", FishZone.Near, 1),
            new SceneSlot("far_only", FishZone.Far, 1));
        SceneCatalog rainyOnly = MakeScene("rainy_only", new SceneSlot("rainy", FishZone.Near, 1));
        SceneCatalog broken = MakeScene("broken", new SceneSlot("missing", FishZone.Near, 1));
        SceneCatalog zeroWeight = MakeScene("zero", new SceneSlot("any", FishZone.Near, 0));
        SceneCatalog mixed = MakeScene("mixed", new SceneSlot("any", FishZone.Near, 1),
            new SceneSlot("missing", FishZone.Near, 2));
        SceneCatalog overflow = MakeScene("overflow", new SceneSlot("any", FishZone.Near, int.MaxValue),
            new SceneSlot("rainy", FishZone.Near, 1));
        var catalog = new FishCatalog(new[] { any, rainy, farOnly },
            new[] { scene, rainyOnly, broken, zeroWeight, mixed, overflow });

        var picker = new FishPoolPicker(catalog, 1);
        FishingCondition sunnyWeatherOn = FishingCondition.FromClock(12, 0, FishingWeather.Sunny, false, true);
        FishingCondition sunnyAllOff = DefaultCondition();

        PickResult filtered = picker.DrawWithRoll("s", FishZone.Near, sunnyWeatherOn, 0);
        Assert(filtered.Success && filtered.Fish!.Id == "any", "天气过滤后只应抽到不限天气的鱼（不绕过条件发鱼）");
        Throws<ArgumentOutOfRangeException>(() => picker.DrawWithRoll("s", FishZone.Near, sunnyWeatherOn, 1),
            "雨天鱼被过滤后候选权重和应只剩 1");

        PickResult noCandidate = picker.DrawWithRoll("rainy_only", FishZone.Near, sunnyWeatherOn, 0);
        Assert(noCandidate.Status == PickStatus.NoCandidate && noCandidate.Fish == null
            && !string.IsNullOrEmpty(noCandidate.Error), "无候选应返回可提示的原因");
        PickResult noZone = picker.DrawWithRoll("s", FishZone.Middle, sunnyAllOff, 0);
        Assert(noZone.Status == PickStatus.NoCandidate, "该力度段无鱼时应取消本竿并提示换力度");
        PickResult unknownScene = picker.DrawWithRoll("nope", FishZone.Near, sunnyAllOff, 0);
        Assert(unknownScene.Status == PickStatus.ConfigError && !unknownScene.Success, "未知场景应报配置错误");
        PickResult missingFish = picker.DrawWithRoll("broken", FishZone.Near, sunnyAllOff, 0);
        Assert(missingFish.Status == PickStatus.ConfigError && missingFish.Error!.Contains("不存在"),
            "引用不存在的鱼种应报配置错误");
        Assert(picker.Draw("mixed", FishZone.Near, sunnyAllOff).Status == PickStatus.ConfigError,
            "部分配置损坏不能让剩余鱼种瓜分权重");
        Assert(picker.Draw("overflow", FishZone.Near, sunnyAllOff).Status == PickStatus.ConfigError,
            "权重总和越界应返回配置错误");
        PickResult badWeight = picker.DrawWithRoll("zero", FishZone.Near, sunnyAllOff, 0);
        Assert(badWeight.Status == PickStatus.ConfigError && badWeight.Error!.Contains("权重"),
            "无效权重导致无候选时应报配置错误");
        Assert(picker.DuplicateCount("s", FishZone.Near) == 0 && picker.LocalCaught("s").Count == 0,
            "失败的抽取不应消耗保底或点亮图鉴");
    }

    private static void GuaranteeAfterFourDuplicates()
    {
        FishSpecies a = MakeFish("a");
        FishSpecies b = MakeFish("b");
        FishSpecies c = MakeFish("c");
        SceneCatalog scene = MakeScene("s",
            new SceneSlot("a", FishZone.Near, 50),
            new SceneSlot("b", FishZone.Near, 20),
            new SceneSlot("c", FishZone.Near, 10));
        SceneCatalog other = MakeScene("t", new SceneSlot("a", FishZone.Near, 1));
        var catalog = new FishCatalog(new[] { a, b, c }, new[] { scene, other });
        var picker = new FishPoolPicker(catalog, 99);
        FishingCondition condition = DefaultCondition();

        Assert(picker.RecordCatch("s", FishZone.Near, "a"), "首次钓获 a 应为新鱼并清零计数");
        for (int i = 1; i <= 3; i++)
        {
            Assert(!picker.RecordCatch("s", FishZone.Near, "a"), "重复钓获 a 不是新鱼");
            Assert(picker.DuplicateCount("s", FishZone.Near) == i, $"重复 {i} 条后计数应为 {i}");
        }
        PickResult normal = picker.DrawWithRoll("s", FishZone.Near, condition, 0);
        Assert(normal.Fish?.Id == "a" && !normal.UsedGuarantee, "重复 3 条时仍应按正常权重抽取");

        Assert(!picker.RecordCatch("s", FishZone.Near, "a"), "第 4 条重复不应是新鱼");
        Assert(picker.DuplicateCount("s", FishZone.Near) == 4, "连续 4 条重复后计数应达到 4");
        PickResult guaranteeB = picker.DrawWithRoll("s", FishZone.Near, condition, 0);
        Assert(guaranteeB.Success && guaranteeB.Fish!.Id == "b" && guaranteeB.UsedGuarantee,
            "保底触发时应只从可钓新鱼中按权重抽取");
        Assert(picker.DrawWithRoll("s", FishZone.Near, condition, 19).Fish?.Id == "b", "保底权重边界：b 为 0–19");
        Assert(picker.DrawWithRoll("s", FishZone.Near, condition, 20).Fish?.Id == "c", "保底权重边界：c 为 20–29");
        Assert(picker.DrawWithRoll("s", FishZone.Near, condition, 29).Fish?.Id == "c", "保底权重边界：29 仍为 c");
        Throws<ArgumentOutOfRangeException>(() => picker.DrawWithRoll("s", FishZone.Near, condition, 30),
            "保底池总权重应只含未点亮新鱼（20+10=30）");
        Assert(picker.DuplicateCount("s", FishZone.Near) == 4 && !picker.IsLit("s", "b"),
            "抽取保底不改变计数或点亮图鉴（取消蓄力/漏鱼不消耗机会）");

        Assert(picker.DrawWithRoll("t", FishZone.Near, condition, 0).Fish?.Id == "a", "切换场景应正常抽到另一场景的鱼");
        Assert(picker.DuplicateCount("s", FishZone.Near) == 4, "切换场景不丢失原场景保底机会");

        Assert(picker.RecordCatch("s", FishZone.Near, "b"), "首次点亮 b 应重置该段保底");
        Assert(picker.DuplicateCount("s", FishZone.Near) == 0, "首次点亮本段条目后计数应清零");
        PickResult afterReset = picker.DrawWithRoll("s", FishZone.Near, condition, 0);
        Assert(afterReset.Fish?.Id == "a" && !afterReset.UsedGuarantee, "重置后恢复正常权重");

        for (int i = 0; i < 4; i++)
            Assert(!picker.RecordCatch("s", FishZone.Near, "a"), "连续重复 a 应累加计数");
        Assert(picker.DuplicateCount("s", FishZone.Near) == 4, "再次达到 4 条重复");
        PickResult guaranteeC = picker.DrawWithRoll("s", FishZone.Near, condition, 0);
        Assert(guaranteeC.Success && guaranteeC.Fish!.Id == "c" && guaranteeC.UsedGuarantee,
            "只剩一个未点亮条目时保底应必得该鱼");
        Assert(picker.RecordCatch("s", FishZone.Near, "c"), "点亮最后一条鱼");
        Assert(picker.DuplicateCount("s", FishZone.Near) == 0, "点亮新鱼重置计数");

        for (int i = 0; i < 4; i++)
            Assert(!picker.RecordCatch("s", FishZone.Near, "a"), "集齐后重复仍累加计数");
        Assert(picker.DuplicateCount("s", FishZone.Near) == 4, "集齐后计数停在 4");
        PickResult allCollected = picker.DrawWithRoll("s", FishZone.Near, condition, 70);
        Assert(allCollected.Success && allCollected.Fish!.Id == "c" && !allCollected.UsedGuarantee,
            "本段集齐后应恢复正常权重");
        Assert(picker.DuplicateCount("s", FishZone.Near) == 4, "无可用新鱼时计数保持在 4");

        Throws<InvalidOperationException>(() => picker.RecordCatch("s", FishZone.Far, "c"), "分区不匹配的钓获应报配置错误");
    }

    private static void GuaranteeKeepsChanceWhenNewFishUnavailable()
    {
        FishSpecies a = MakeFish("a");
        FishSpecies b = MakeFish("b", weather: FishingWeather.Rain,
            windows: new[] { AvailabilityWindow.Parse("06:00-00:00") });
        FishSpecies c = MakeFish("c", windows: new[] { AvailabilityWindow.Parse("22:00-02:00") });
        SceneCatalog scene = MakeScene("s",
            new SceneSlot("a", FishZone.Near, 50),
            new SceneSlot("b", FishZone.Near, 20),
            new SceneSlot("c", FishZone.Near, 10));
        var picker = new FishPoolPicker(new FishCatalog(new[] { a, b, c }, new[] { scene }), 3);

        Assert(picker.RecordCatch("s", FishZone.Near, "a"), "首次点亮 a");
        for (int i = 0; i < 4; i++)
            Assert(!picker.RecordCatch("s", FishZone.Near, "a"), "累积 4 条重复");
        Assert(picker.DuplicateCount("s", FishZone.Near) == 4, "保底机会已就绪");

        FishingCondition sunnyNoon = FishingCondition.FromClock(12, 0, FishingWeather.Sunny, true, true);
        PickResult p1 = picker.DrawWithRoll("s", FishZone.Near, sunnyNoon, 0);
        Assert(p1.Success && p1.Fish!.Id == "a" && !p1.UsedGuarantee,
            "新鱼因天气/时段均不可钓时应照常抽取合格池");
        Assert(p1.GuaranteeHint == "测试鱼 · 雨天 06:00–24:00，测试鱼 · 22:00–02:00",
            $"保底待命应提示鱼名与完整条件：{p1.GuaranteeHint}");
        Assert(picker.DuplicateCount("s", FishZone.Near) == 4, "无可用新鱼时计数应停在 4");
        Assert(!picker.IsLit("s", "b") && !picker.IsLit("s", "c"), "未钓获时不应点亮新鱼");

        FishingCondition rainNoon = FishingCondition.FromClock(12, 0, FishingWeather.Rain, true, true);
        PickResult p2 = picker.DrawWithRoll("s", FishZone.Near, rainNoon, 0);
        Assert(p2.Success && p2.Fish!.Id == "b" && p2.UsedGuarantee && p2.GuaranteeHint == null,
            "天气满足后应立即兑现保底，只抽可钓的新鱼 b");
        Assert(picker.RecordCatch("s", FishZone.Near, "b"), "点亮 b 并清零计数");
        for (int i = 0; i < 4; i++)
            Assert(!picker.RecordCatch("s", FishZone.Near, "a"), "再次累积 4 条重复");
        Assert(picker.DuplicateCount("s", FishZone.Near) == 4, "再次达到 4");

        PickResult p3 = picker.DrawWithRoll("s", FishZone.Near, rainNoon, 0);
        Assert(p3.Success && p3.Fish!.Id == "a" && !p3.UsedGuarantee,
            "雨天中午 c 仍不在可钓时段，保底继续保留并正常抽取");
        Assert(p3.GuaranteeHint == "测试鱼 · 22:00–02:00",
            $"剩余保底待命条件应指向时段：{p3.GuaranteeHint}");
        Assert(picker.DuplicateCount("s", FishZone.Near) == 4, "保底计数停在 4");

        FishingCondition rainNight = FishingCondition.FromClock(22, 30, FishingWeather.Rain, true, true);
        PickResult p4 = picker.DrawWithRoll("s", FishZone.Near, rainNight, 0);
        Assert(p4.Success && p4.Fish!.Id == "c" && p4.UsedGuarantee && p4.GuaranteeHint == null,
            "时间满足后保底仍保留并抽到最后一个新条目 c");
    }

    /// <summary>保底待命提示（前置条件）与 FishCatchPool 对触发/待命信息的透传。</summary>
    private static void GuaranteeHints()
    {
        FishSpecies a = MakeFish("a", name: "测试鱼");
        FishSpecies parent = MakeFish("parent", name: "传说之鱼");
        FishSpecies child = MakeFish("child", requires: "parent", name: "传说之鱼二代");
        SceneCatalog scene = MakeScene("s",
            new SceneSlot("a", FishZone.Near, 10),
            new SceneSlot("child", FishZone.Near, 10),
            new SceneSlot("parent", FishZone.Far, 10));
        var catalog = new FishCatalog(new[] { a, parent, child }, new[] { scene });
        var picker = new FishPoolPicker(catalog, 9);
        FishingCondition condition = DefaultCondition();

        Assert(picker.RecordCatch("s", FishZone.Near, "a"), "首次点亮近岸 a");
        for (int i = 0; i < 4; i++)
            Assert(!picker.RecordCatch("s", FishZone.Near, "a"), "连续重复 a 累计保底");
        Assert(picker.DuplicateCount("s", FishZone.Near) == 4, "近岸保底机会已就绪");

        PickResult blocked = picker.DrawWithRoll("s", FishZone.Near, condition, 0);
        Assert(blocked.Success && blocked.Fish!.Id == "a" && !blocked.UsedGuarantee
            && blocked.GuaranteeHint == "传说之鱼二代 · 需先钓到传说之鱼",
            $"前置未满足时应保留保底并提示下一可钓条件：{blocked.GuaranteeHint}");

        Assert(picker.RecordCatch("s", FishZone.Far, "parent"), "在远水钓到前置");
        PickResult ready = picker.DrawWithRoll("s", FishZone.Near, condition, 0);
        Assert(ready.Success && ready.Fish!.Id == "child" && ready.UsedGuarantee && ready.GuaranteeHint == null,
            "前置满足后近岸保底应立刻抽到二代且不再带待命提示");
        Assert(picker.RecordCatch("s", FishZone.Near, "child") && picker.DuplicateCount("s", FishZone.Near) == 0,
            "点亮新鱼后该段保底计数清零");

        // FishCatchPool 应把保底触发与待命条件透传给调用方
        var configs = new Dictionary<string, FishConfig>
        {
            ["a"] = DifficultyPresets.BuildConfig(a),
            ["parent"] = DifficultyPresets.BuildConfig(parent),
            ["child"] = DifficultyPresets.BuildConfig(child),
        };
        CastSnapshot near = CastSnapshot.Capture("s", 0.1, FishingRules.ToTimelineMinute(12, 0), FishingWeather.Sunny);
        CastSnapshot far = CastSnapshot.Capture("s", 0.9, FishingRules.ToTimelineMinute(12, 0), FishingWeather.Sunny);
        var pool = new FishCatchPool(catalog, configs, "s", 17);
        pool.RecordCatch(near, "a");
        for (int i = 0; i < 4; i++)
            pool.RecordCatch(near, "a");
        FishDrawResult poolBlocked = pool.Draw(near);
        Assert(poolBlocked.Success && poolBlocked.Fish!.Id == "a" && !poolBlocked.UsedGuarantee
            && poolBlocked.GuaranteeHint == "传说之鱼二代 · 需先钓到传说之鱼",
            $"FishCatchPool 应透传保底待命条件：{poolBlocked.GuaranteeHint}");
        pool.RecordCatch(far, "parent");
        FishDrawResult poolReady = pool.Draw(near);
        Assert(poolReady.Success && poolReady.Fish!.Id == "child" && poolReady.UsedGuarantee
            && poolReady.GuaranteeHint == null,
            "FishCatchPool 应透传保底触发结果");
    }

    private static void SnapshotAcrossTimeWeather()
    {
        FishSpecies sunfish = MakeFish("sunfish", weather: FishingWeather.Sunny,
            windows: new[] { AvailabilityWindow.Parse("06:00-19:00") });
        FishSpecies catfish = MakeFish("catfish", weather: FishingWeather.Rain,
            windows: new[] { AvailabilityWindow.Parse("06:00-00:00") });
        FishSpecies midnight = MakeFish("midnight", windows: new[] { AvailabilityWindow.Parse("22:00-02:00") });
        SceneCatalog scene = MakeScene("river",
            new SceneSlot("sunfish", FishZone.Near, 10),
            new SceneSlot("catfish", FishZone.Near, 20),
            new SceneSlot("midnight", FishZone.Near, 30));
        var picker = new FishPoolPicker(new FishCatalog(new[] { sunfish, catfish, midnight }, new[] { scene }), 5);

        CastSnapshot snapshot = CastSnapshot.Capture(
            "river", 0.2, FishingRules.ToTimelineMinute(18, 59), FishingWeather.Sunny, true, true);
        Assert(snapshot.Zone == FishZone.Near && snapshot.Condition.TimelineMinute == 1139, "松手快照应固定在 18:59");
        Assert(picker.DrawWithRoll(snapshot, 9).Fish?.Id == "sunfish", "18:59 晴天近岸只应抽到太阳鱼");
        Throws<ArgumentOutOfRangeException>(() => picker.DrawWithRoll(snapshot, 10),
            "快照候选只有太阳鱼（权重 10）");

        FishingCondition later = FishingCondition.FromClock(20, 0, FishingWeather.Rain, true, true);
        Assert(!FishAvailability.Check(sunfish, later).IsAvailable, "20:00 雨天太阳鱼已不可钓");
        PickResult afterTimeChange = picker.DrawWithRoll(snapshot, 0);
        Assert(afterTimeChange.Fish?.Id == "sunfish" && !afterTimeChange.UsedGuarantee,
            "后续时段/天气变化不影响松手时已选的鱼（不重抽）");

        CastSnapshot rainSnapshot = CastSnapshot.Capture(
            "river", 0.2, FishingRules.ToTimelineMinute(20, 0), FishingWeather.Rain, true, true);
        Assert(picker.DrawWithRoll(rainSnapshot, 0).Fish?.Id == "catfish", "雨天 20:00 快照应抽到鲶鱼");
        Throws<ArgumentOutOfRangeException>(() => picker.DrawWithRoll(rainSnapshot, 20),
            "雨天 20:00 候选只有鲶鱼（权重 20）");
    }

    private static void DifficultyProfilesAndBehaviorModifiers()
    {
        string[] order = { FishProfiles.Easy, FishProfiles.Normal, FishProfiles.Hard, FishProfiles.Expert, FishProfiles.Master };
        int[] difficulties = { 15, 35, 55, 75, 95 };
        for (int i = 0; i < order.Length; i++)
        {
            string profileKey = order[i];
            DifficultyProfile profile = FishingRules.Profiles[profileKey];
            FishSpecies fish = MakeFish("f", profile: profileKey, difficulty: difficulties[i]);
            FishConfig cfg = DifficultyPresets.BuildConfig(fish);

            Assert(cfg.Profile == profileKey && cfg.Difficulty == difficulties[i], "应保留鱼种档位与难度分值");
            Assert(Math.Abs(cfg.WaitMinSeconds - profile.WaitMinSeconds) < 1e-9
                && Math.Abs(cfg.WaitMaxSeconds - profile.WaitMaxSeconds) < 1e-9,
                $"{profileKey} 等待区间应按难度档位派生");
            Assert(Math.Abs(new FishingSession(cfg, 42).BarHalfHeight - FishingRules.BarHalfHeight) < 1e-9, $"{profileKey} 收鱼条半高不一致");
            Assert(Math.Abs(cfg.ProgressGainPerSecond - profile.ProgressGainPerSecond) < 1e-9, $"{profileKey} 进度增速不一致");
            Assert(Math.Abs(cfg.ProgressDecayPerSecond - profile.ProgressDecayPerSecond) < 1e-9, $"{profileKey} 进度回退不一致");
            Assert(Math.Abs(cfg.CalmSpeedMin - profile.CalmSpeedMin) < 1e-9
                && Math.Abs(cfg.CalmSpeedMax - profile.CalmSpeedMax) < 1e-9, $"{profileKey} 游动速度不一致");
            Assert(cfg.MaxDashes == profile.MaxDashes, $"{profileKey} 混合型冲刺次数应等于档位值");
            Assert(Math.Abs(cfg.DashTelegraphSeconds - profile.DashTelegraphSeconds) < 1e-9, $"{profileKey} 冲刺预警不一致");

            // 其余运动参数沿用鲤鱼基准
            Assert(Math.Abs(cfg.BarRiseSpeed - 0.76) < 1e-9 && Math.Abs(cfg.BarFallSpeed - 0.62) < 1e-9, "收鱼条升降速度应沿用鲤鱼基准");
            Assert(Math.Abs(cfg.FishHalfHeight - 0.045) < 1e-9 && Math.Abs(cfg.FightInitialProgress - 0.25) < 1e-9,
                "鱼标半高与初始进度应沿用鲤鱼基准");
            Assert(Math.Abs(cfg.DashSpeed - 1.25) < 1e-9 && Math.Abs(cfg.LateFightSpeedBoost - 0.5) < 1e-9
                && Math.Abs(cfg.LateFightStartProgress - 0.6) < 1e-9, "冲刺速度与后期加压应沿用鲤鱼基准");
            Assert(Math.Abs(cfg.CalmPauseMin - 0.2 * profile.IntervalScale) < 1e-9 && Math.Abs(cfg.CalmPauseMax - 0.55 * profile.IntervalScale) < 1e-9
                && Math.Abs(cfg.CalmMoveMin - 0.1) < 1e-9 && Math.Abs(cfg.CalmMoveMax - 0.28) < 1e-9,
                "平稳游动停留/距离应沿用鲤鱼基准");
            Assert(Math.Abs(cfg.PullIntervalMin - 3.5) < 1e-9 && Math.Abs(cfg.PullIntervalMax - 5.5) < 1e-9
                && Math.Abs(cfg.PullBurstAmplitude - 0.08) < 1e-9 && Math.Abs(cfg.PullBurstStepSeconds - 0.24) < 1e-9
                && cfg.PullBurstStepsMin == 2 && cfg.PullBurstStepsMax == 4,
                "周期拉扯参数应沿用鲤鱼基准");
            Assert(Math.Abs(cfg.DashFirstDelayMin - 4.0) < 1e-9 && Math.Abs(cfg.DashFirstDelayMax - 6.0) < 1e-9
                && Math.Abs(cfg.DashIntervalMin - 5.0 * profile.IntervalScale) < 1e-9 && Math.Abs(cfg.DashIntervalMax - 8.0 * profile.IntervalScale) < 1e-9,
                "冲刺延迟/间隔应沿用鲤鱼基准");
            Assert(Math.Abs(cfg.BiteWindowSeconds - 7) < 1e-9 && Math.Abs(cfg.CastChargeSeconds - 0.8) < 1e-9
                && Math.Abs(cfg.CastFlightSeconds - 0.45) < 1e-9 && Math.Abs(cfg.MinCastPowerT - 0.15) < 1e-9,
                "鱼讯与抛竿参数应沿用鲤鱼基准");
            Assert(Math.Abs(cfg.DownChance - 0.5) < 1e-9 && !cfg.IsDirect && cfg.QualityRule == QualityRules.Rod,
                "混合型默认向下概率 0.5，品质随竿");
            Assert(cfg.BasePrice == 30 && cfg.SilverPrice == 37 && cfg.GoldPrice == 45 && cfg.IridiumPrice == 60,
                "应保留鱼种四档售价");

            FishConfig smooth = DifficultyPresets.BuildConfig(MakeFish("smooth", profile: profileKey, difficulty: difficulties[i], behavior: "smooth"));
            FishConfig dart = DifficultyPresets.BuildConfig(MakeFish("dart", profile: profileKey, difficulty: difficulties[i], behavior: "dart"));
            FishConfig sinker = DifficultyPresets.BuildConfig(MakeFish("sinker", profile: profileKey, difficulty: difficulties[i], behavior: "sinker"));
            FishConfig floater = DifficultyPresets.BuildConfig(MakeFish("floater", profile: profileKey, difficulty: difficulties[i], behavior: "floater"));
            Assert(smooth.MaxDashes == profile.MaxDashes - 1, $"{profileKey} 平滑型应少一次冲刺");
            Assert(dart.MaxDashes == profile.MaxDashes + 1, $"{profileKey} 猛冲型应多一次冲刺");
            Assert(Math.Abs(smooth.DownChance - 0.5) < 1e-9 && Math.Abs(dart.DownChance - 0.5) < 1e-9, "平滑/猛冲不改变向下概率");
            Assert(Math.Abs(sinker.DownChance - 0.65) < 1e-9, "下坠型向下概率应为 65%");
            Assert(Math.Abs(floater.DownChance - 0.35) < 1e-9, "漂浮型向下概率应为 35%");
        }

        FishSpecies overrideWait = MakeFish("carp", profile: FishProfiles.Easy, difficulty: 15, waitMin: 12, waitMax: 24);
        FishConfig overrideCfg = DifficultyPresets.BuildConfig(overrideWait);
        Assert(Math.Abs(overrideCfg.WaitMinSeconds - 12) < 1e-9 && Math.Abs(overrideCfg.WaitMaxSeconds - 24) < 1e-9,
            "显式等待覆盖应优先于档位等待");

        Assert(FishingRules.ProfileForDifficulty(-1) == FishProfiles.Direct
            && FishingRules.ProfileForDifficulty(0) == FishProfiles.Direct, "0 分及以下为直收档");
        Assert(FishingRules.ProfileForDifficulty(1) == FishProfiles.Easy
            && FishingRules.ProfileForDifficulty(30) == FishProfiles.Easy, "1–30 分为简单");
        Assert(FishingRules.ProfileForDifficulty(31) == FishProfiles.Normal
            && FishingRules.ProfileForDifficulty(50) == FishProfiles.Normal, "31–50 分为普通");
        Assert(FishingRules.ProfileForDifficulty(51) == FishProfiles.Hard
            && FishingRules.ProfileForDifficulty(70) == FishProfiles.Hard, "51–70 分为较难");
        Assert(FishingRules.ProfileForDifficulty(71) == FishProfiles.Expert
            && FishingRules.ProfileForDifficulty(90) == FishProfiles.Expert, "71–90 分为困难");
        Assert(FishingRules.ProfileForDifficulty(91) == FishProfiles.Master
            && FishingRules.ProfileForDifficulty(110) == FishProfiles.Master, "91–110 分为极难");
        Throws<ArgumentOutOfRangeException>(() => FishingRules.ProfileForDifficulty(111), "超过 110 分应报错");

        Throws<InvalidOperationException>(() => DifficultyPresets.BuildConfig(
            MakeFish("bad_difficulty", profile: FishProfiles.Normal, difficulty: 30)), "难度分值与档位不匹配应报错");
        Throws<InvalidOperationException>(() => DifficultyPresets.BuildConfig(
            MakeFish("bad_difficulty_high", profile: FishProfiles.Easy, difficulty: 31)), "分值超过档位上限应报错");
        Throws<InvalidOperationException>(() => DifficultyPresets.BuildConfig(
            MakeFish("bad_profile", profile: "unknown", difficulty: 15)), "未知难度档位应报错");
        Throws<InvalidOperationException>(() => DifficultyPresets.BuildConfig(
            MakeFish("bad_behavior", behavior: "swim")), "未知行为标签应报错");
        Throws<InvalidOperationException>(() => DifficultyPresets.BuildConfig(
            MakeFish("bad_weather", weather: "snow")), "未知天气应报错");
        Throws<InvalidOperationException>(() => DifficultyPresets.BuildConfig(
            MakeFish("missing_price", silver: 0)), "缺少完整四档售价应报错");
        Throws<InvalidOperationException>(() => DifficultyPresets.BuildConfig(new FishSpecies
        {
            Id = "bad_window", DisplayName = "坏窗口", Profile = FishProfiles.Easy, Difficulty = 15, Behavior = "mixed",
            QualityRule = QualityRules.Rod, Price = new FishPrice { Normal = 30, Silver = 37, Gold = 45, Iridium = 60 },
            SizeMinCm = 10, SizeMaxCm = 20, Windows = new[] { new AvailabilityWindow(900, 600) },
        }), "起点不早于终点的时段应报错");
    }

    private static void DirectSpeciesValidation()
    {
        FishSpecies algae = MakeDirectFish("green_algae", 15);
        FishConfig cfg = DifficultyPresets.BuildConfig(algae);
        Assert(cfg.IsDirect && cfg.QualityRule == QualityRules.NormalOnly && cfg.Profile == FishProfiles.Direct,
            "直收类应标记直收、固定普通品质与 direct 档位");
        Assert(cfg.Difficulty == 0 && cfg.Category == FishCategories.Other && cfg.Behavior == "",
            "直收类不应有难度分值、行为标签应为空");
        Assert(Math.Abs(cfg.WaitMinSeconds - 5) < 1e-9 && Math.Abs(cfg.WaitMaxSeconds - 10) < 1e-9,
            "直收类等待应为 5–10 秒");
        Assert(Math.Abs(cfg.BiteWindowSeconds - 7) < 1e-9, "直收类鱼讯窗口应为 7 秒");
        Assert(cfg.BasePrice == 15 && cfg.SilverPrice == 0 && cfg.GoldPrice == 0 && cfg.IridiumPrice == 0,
            "直收类只使用普通价");
        Assert(cfg.SizeMinCm == 0 && cfg.SizeMaxCm == 0, "直收类无尺寸");

        Throws<InvalidOperationException>(() => DifficultyPresets.BuildConfig(new FishSpecies
        {
            Id = "bad_rule", DisplayName = "坏藻", Mode = FishModes.Direct, Profile = FishProfiles.Direct,
            QualityRule = QualityRules.Rod, Price = new FishPrice { Normal = 15 },
        }), "直收类不能使用随竿品质规则");
        Throws<InvalidOperationException>(() => DifficultyPresets.BuildConfig(new FishSpecies
        {
            Id = "bad_price", DisplayName = "坏藻", Mode = FishModes.Direct, Profile = FishProfiles.Direct,
            QualityRule = QualityRules.NormalOnly, Price = new FishPrice { Normal = 0 },
        }), "直收类缺少普通价应报错");
        Throws<InvalidOperationException>(() => DifficultyPresets.BuildConfig(new FishSpecies
        {
            Id = "bad_size", DisplayName = "坏藻", Mode = FishModes.Direct, Profile = FishProfiles.Direct,
            QualityRule = QualityRules.NormalOnly, Price = new FishPrice { Normal = 15 }, SizeMinCm = 1, SizeMaxCm = 5,
        }), "直收类不应配置尺寸");
        Throws<InvalidOperationException>(() => DifficultyPresets.BuildConfig(new FishSpecies
        {
            Id = "bad_diff", DisplayName = "坏藻", Mode = FishModes.Direct, Profile = FishProfiles.Direct,
            QualityRule = QualityRules.NormalOnly, Price = new FishPrice { Normal = 15 }, Difficulty = 5,
        }), "直收类不应配置难度分值");
        Throws<InvalidOperationException>(() => DifficultyPresets.BuildConfig(new FishSpecies
        {
            Id = "bad_mode", DisplayName = "坏鱼", Mode = "other", Profile = FishProfiles.Easy, Difficulty = 15,
            Behavior = "mixed", QualityRule = QualityRules.Rod,
            Price = new FishPrice { Normal = 30, Silver = 37, Gold = 45, Iridium = 60 }, SizeMinCm = 10, SizeMaxCm = 20,
        }), "未知获取方式应报错");
    }

    private static void QualityRollsAllRodsAndPerfect()
    {
        foreach (KeyValuePair<string, int[]> entry in FishingRules.QualityPercent)
        {
            string rod = entry.Key;
            int[] baseCounts = entry.Value;
            Assert(baseCounts.Sum() == 100, $"鱼竿 {rod} 概率和应为 100");
            int[] actual = new int[4];
            int[] perfectActual = new int[4];
            for (int roll = 0; roll < 100; roll++)
            {
                int rank = QualityCalculator.RollRank(rod, roll);
                actual[rank]++;
                Assert(QualityCalculator.FinalRank(QualityRules.Rod, rod, roll, false) == rank,
                    "非完美时最终品质应等于基础抽档");
                int perfectRank = QualityCalculator.FinalRank(QualityRules.Rod, rod, roll, true);
                perfectActual[perfectRank]++;
            }
            Assert(actual.SequenceEqual(baseCounts),
                $"鱼竿 {rod} 品质点数分布应为 {string.Join('/', baseCounts)}，实际 {string.Join('/', actual)}");
            int[] expectedPerfect = { 0, baseCounts[0], baseCounts[1], baseCounts[2] + baseCounts[3] };
            Assert(perfectActual.SequenceEqual(expectedPerfect),
                $"鱼竿 {rod} 完美升档分布应为 {string.Join('/', expectedPerfect)}，实际 {string.Join('/', perfectActual)}");
        }

        FishSpecies fish = MakeFish("carp", normal: 30, silver: 37, gold: 45, iridium: 60);
        Assert(QualityCalculator.Resolve(fish, FishingRods.Bamboo, 0, false) == ("普通", 30), "竹竿 0 点应为普通 30");
        Assert(QualityCalculator.Resolve(fish, FishingRods.Bamboo, 70, false) == ("银星", 37), "竹竿 70 点应为银星 37");
        Assert(QualityCalculator.Resolve(fish, FishingRods.Bamboo, 95, false) == ("金星", 45), "竹竿 95 点应为金星 45");
        Assert(QualityCalculator.Resolve(fish, FishingRods.Bamboo, 95, true) == ("铱星", 60), "竹竿金星完美应升铱星 60");
        Assert(QualityCalculator.Resolve(fish, FishingRods.Bamboo, 70, true) == ("金星", 45), "竹竿银星完美应升金星 45");
        Assert(QualityCalculator.Resolve(fish, FishingRods.Bamboo, 0, true) == ("银星", 37), "竹竿普通完美应升银星 37");
        Assert(QualityCalculator.Resolve(fish, FishingRods.Iron, 99, false) == ("铱星", 60), "铁竿 99 点应为铱星 60");
        Assert(QualityCalculator.Resolve(fish, FishingRods.Iron, 99, true) == ("铱星", 60), "铱星完美不再升档");
        for (int rank = 0; rank < 4; rank++)
            Assert(QualityCalculator.QualityName(rank) == FishingRules.QualityNames[rank], "品质名称应正确");

        FishSpecies direct = MakeDirectFish("green_algae", 15);
        for (int roll = 0; roll < 100; roll++)
        {
            Assert(QualityCalculator.FinalRank(direct, FishingRods.Bamboo, roll, false) == 0, "直收类不随点数改变品质");
            Assert(QualityCalculator.FinalRank(direct, FishingRods.Iridium, roll, true) == 0, "直收类完美也不升档");
            Assert(QualityCalculator.Resolve(direct, FishingRods.Iridium, roll, true) == ("普通", 15),
                "直收类固定普通价");
        }

        Throws<ArgumentOutOfRangeException>(() => QualityCalculator.RollRank(FishingRods.Bamboo, -1), "点数 -1 应被拒绝");
        Throws<ArgumentOutOfRangeException>(() => QualityCalculator.RollRank(FishingRods.Bamboo, 100), "点数 100 应被拒绝");
        Throws<ArgumentException>(() => QualityCalculator.RollRank("wood", 0), "未知鱼竿应被拒绝");
        Throws<ArgumentException>(() => QualityCalculator.FinalRank("unknown", FishingRods.Bamboo, 0, false), "未知品质规则应被拒绝");
        Throws<ArgumentOutOfRangeException>(() => QualityCalculator.QualityName(4), "品质等级 4 应被拒绝");
        Throws<ArgumentOutOfRangeException>(() => QualityCalculator.PriceFor(fish, 4), "售价等级 4 应被拒绝");
    }

    // ---------- 测试辅助 ----------

    private static string CatalogJsonPath()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null)
        {
            string candidate = Path.Combine(directory.FullName, "docs", "reference", "stardew-fish", "fintale-catalog.json");
            if (File.Exists(candidate))
                return candidate;
            directory = directory.Parent;
        }
        throw new Exception("找不到配置草案 docs/reference/stardew-fish/fintale-catalog.json");
    }

    private static int ParseClockMinutes(string clock)
    {
        string[] parts = clock.Split(':');
        return int.Parse(parts[0]) * 60 + int.Parse(parts[1]);
    }

    private static FishSpecies MakeFish(
        string id,
        string weather = FishingWeather.Any,
        AvailabilityWindow[]? windows = null,
        string profile = FishProfiles.Easy,
        int difficulty = 15,
        string behavior = "mixed",
        string requires = "",
        string name = "测试鱼",
        int normal = 30,
        int silver = 37,
        int gold = 45,
        int iridium = 60,
        double waitMin = 0,
        double waitMax = 0) => new()
    {
        Id = id,
        DisplayName = name,
        Description = "测试用鱼",
        SpritePath = $"res://assets/art/fish/{id}.png",
        Category = FishCategories.Common,
        Mode = FishModes.Fight,
        Difficulty = difficulty,
        Profile = profile,
        Behavior = behavior,
        QualityRule = QualityRules.Rod,
        Price = new FishPrice { Normal = normal, Silver = silver, Gold = gold, Iridium = iridium },
        SizeMinCm = 10,
        SizeMaxCm = 20,
        RequiresCatch = requires,
        Weather = weather,
        Windows = windows ?? Array.Empty<AvailabilityWindow>(),
        WaitMinSeconds = waitMin,
        WaitMaxSeconds = waitMax,
    };

    private static FishSpecies MakeDirectFish(string id, int normalPrice) => new()
    {
        Id = id,
        DisplayName = "直收物",
        Description = "直收类测试",
        SpritePath = $"res://assets/art/fish/{id}.png",
        Category = FishCategories.Other,
        Mode = FishModes.Direct,
        Difficulty = 0,
        Profile = FishProfiles.Direct,
        Behavior = "",
        QualityRule = QualityRules.NormalOnly,
        Price = new FishPrice { Normal = normalPrice },
        SizeMinCm = 0,
        SizeMaxCm = 0,
        Weather = FishingWeather.Any,
    };

    private static SceneCatalog MakeScene(string id, params SceneSlot[] slots) => new()
    {
        Id = id,
        DisplayName = id,
        Slots = slots,
    };

    private static FishingCondition DefaultCondition() =>
        new(FishingRules.ToTimelineMinute(12, 0), FishingWeather.Sunny, false, false);

    private static bool IsTimeAvailable(FishSpecies fish, int hour, int minute)
    {
        FishingCondition condition = FishingCondition.FromClock(hour, minute, FishingWeather.Sunny, true, false);
        return FishAvailability.Check(fish, condition).TimeMet;
    }

    private static bool Available(FishSpecies fish, int hour, int minute, string weather, bool useTime, bool useWeather)
    {
        FishingCondition condition = FishingCondition.FromClock(hour, minute, weather, useTime, useWeather);
        return FishAvailability.Check(fish, condition).IsAvailable;
    }

    private static void Throws<T>(Action action, string message) where T : Exception
    {
        try
        {
            action();
        }
        catch (T)
        {
            return;
        }
        catch (Exception ex)
        {
            throw new Exception($"{message}（抛出了 {ex.GetType().Name}：{ex.Message}）");
        }
        throw new Exception(message);
    }
}
