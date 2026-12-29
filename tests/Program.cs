using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using FinTale.Audio;
using FinTale.Desktop;
using FinTale.Fishing;
using FinTale.Inventory;

namespace FinTale.Tests;

/// <summary>
/// T2 钓鱼核心的自动化验证（控制台运行器，无外部依赖）：
///   dotnet run --project tests/FinTale.Tests.csproj
/// 遛鱼为星露谷式升降条（按住上浮/松开下沉，接鱼条与鱼重叠时进度上升、否则下降；无暂停/暂挂）。
/// 覆盖：状态流转不卡死、漏鱼/脱钩失败路径、蓄力条来回摆动与落点距离（含 MAX 命中窗口）、升降条物理与边界、重叠判定与进度增减规则、
/// 冲刺预警先于冲刺、后期加压（进度越高鱼越快且只升不降、后期越强越难）、大间隔保护、默认参数时序范围（等待 5–30s 且上限 30s、鱼讯 6–8s、遛鱼 10–20s）、随机种子可复现。
/// </summary>
internal static partial class Program
{
    private const double Step = 0.05;
    private static int _passed;
    private static int _failed;

    private static int Main()
    {
        Console.OutputEncoding = Encoding.UTF8;

        Run("音效：悬浮球、静音和仅咬钩模式", SoundModes);
        Run("音效：抛竿、冲刺预警和入篓只在动作发生时响", SoundTiming);
        Run("音效：收竿、直收、新发现与漏鱼", SoundOutcomes);
        Run("配乐：缺专属曲或主题曲时回落到已有曲目且不静音", MusicTrackFallback);
        Run("鱼饵提示与实际时段、天气、钓场、前置和保底一致", BaitAvailability);
        Run("鱼饵、浮漂与渔具存档", TackleShop);
        Run("商店升级、抛竿快照与装备存档", RodShop);
        Run("渔获品质与每竿抽鱼", CatchRules);
        Run("完整流程：抛竿→等待→鱼讯→抬竿→遛鱼→成功→回待机", FullSuccessFlow);
        Run("漏鱼：鱼讯超时→失败(MissedBite)→点击回待机且可再次抛竿", MissedBite);
        Run("抛竿蓄力：力度条来回摆动、松开锁定力度定远近、有最小距离保护", ChargePowerAndCastDistance);
        Run("抛竿基准参数：不随上一竿鱼种变化，浮漂等级越界夹取", CastParamsStayBaseline);
        Run("鱼行为时间线：超过 300 秒后继续运动且同种子可复现", BehaviorExtendsBeyondHorizon);
        Run("鱼咬钩前可收杆，咬钩后必须钓上来或跑鱼", RetrieveFishingRod);
        Run("场景点击按阶段收杆、抬竿、结算结束后重抛", SceneClicks);
        Run("悬浮球标记：是否抛竿（等鱼）与是否有鱼（鱼咬钩）", BallStateMarkers);
        Run("升降条物理：按住上浮、松开下沉、上下限夹取", BarPhysics);
        Run("不操作一直松开→进度耗尽→脱钩(HookOff)", EscapeWhenIgnored);
        Run("重叠才涨进度、离开就掉进度（静止鱼逐段验证）", OverlapProgressRule);
        Run("冲刺前约 0.7s 有预警，冲刺结束/结算后不再报预警", TelegraphBeforeDash);
        Run("大时间间隔（休眠模拟）不直接推进玩法", LargeDeltaDropped);
        Run("默认参数：等待 5–30s（上限 30s）、鱼讯 6–8s、遛鱼目标 10–20s（多种子）", DefaultTiming);
        Run("遛鱼后期：进度越高鱼越快、只升不降、后期加速越大越难", LateFightEscalation);
        Run("同一种子可复现、不同种子过程不同", SeedDeterminism);
        Run("鱼篓库存：同鱼种同品质堆叠、不同品质分格、数量与价值统计", InventoryStackingAndStats);
        Run("鱼篓库存：按鱼种分组、同鱼种品质从高到低排序", InventorySortOrder);
        Run("鱼篓库存：本地 JSON 存档往返、缺失/损坏容错、重复格合并", InventorySaveRoundTrip);
        Run("鱼篓库存：移除接口（后续出售/消耗预留）", InventoryRemove);
        Run("存档守卫：损坏存档先备份再允许覆盖，缺失存档正常新建", InventoryCorruptBackup);
        Run("存档守卫：版本过高或暂时读取失败时禁止覆盖原存档", InventorySaveProtection);
        Run("存档读取：仅文件不存在按新游戏处理，无权限或不可读路径禁止覆盖", InventoryLoadMissingOnlyWhenAbsent);
        Run("单实例：命名互斥锁阻止第二个实例，退出后可重新获取", SingleInstanceBlocksSecondInstance);
        Run("鱼篓库存：出售单条/整格、锁定不可出售、金币累计", InventorySellAndLock);
        Run("鱼篓库存：一键出售跳过锁定格并计入金币", InventorySellAllUnlocked);
        Run("鱼篓库存：v1 旧存档兼容读取（金币 0、未锁定）", InventoryLegacySaveCompatibility);
        Run("鱼篓库存：排序与筛选查询（单价/数量/总价、品质与未锁定）", InventoryQuerySortAndFilter);
        Run("鱼篓库存：异常存档严格校验（空对象/缺失字段/空列表判损坏）", InventorySaveStrictValidation);
        Run("鱼篓库存：异常条目与越界金币先备份原文件再恢复", InventorySaveRecoveryBacksUp);
        Run("鱼篓库存：数量/单价/金币上限与溢出保护（失败保持原状态）", InventoryOverflowGuards);
        Run("存档会话：保存失败待保存状态、退避重试与禁止写入处理", InventorySaveSessionRetries);
        Run("游戏时钟跨夜、换日与预报恢复", ClockTransitions);
        Run("配置草案与规则常量、场景权重一致", RulesMatchCatalogJson);
        Run("力度分区：近岸/中距离/远水分界与快照", ZoneBoundaries);
        Run("时段筛选：端点、跨午夜、双窗口与全天", AvailabilityTimeAndWindows);
        Run("天气条件与时间/天气四个开关组合", WeatherSwitchCombinations);
        Run("前置钓获与二代：只认当地已钓获", PrerequisiteAndSecondGeneration);
        Run("权重抽取：稳定顺序与整数累加边界", WeightedDrawAndStableOrder);
        Run("图鉴前置：本地依赖与循环检查", CatalogPrerequisites);
        Run("无候选/配置错误：取消本竿且不改变状态", NoCandidateAndConfigError);
        Run("保底：连续 4 条重复后只抽可钓新鱼", GuaranteeAfterFourDuplicates);
        Run("保底：新鱼暂不可钓时保留机会，计数停在 4", GuaranteeKeepsChanceWhenNewFishUnavailable);
        Run("跨时段/天气不重抽：使用松手快照", SnapshotAcrossTimeWeather);
        Run("难度预设与行为修正：参数表、基准与校验", DifficultyProfilesAndBehaviorModifiers);
        Run("直收类：单独校验、固定普通品质与等待区间", DirectSpeciesValidation);
        Run("品质计算：四档鱼竿 100 个点数与完美升档", QualityRollsAllRodsAndPerfect);
        Run("抽鱼时点：松手才抽，取消蓄力不消耗随机数", DrawHappensAtReleaseCast);
        Run("抽鱼失败：取消本竿并记录错误，不消耗道具", DrawFailureCancelsCast);
        Run("直收：鱼讯抬竿跳过遛鱼直接成功结算", DirectCatchSkipsFightAndNormalQuality);
        Run("成功事件：每次成功只触发一次 CatchSettled", SuccessEventFiresOnce);
        Run("品质不受落点距离影响：同种子同操作结果一致", CastPowerDoesNotAffectCatchQuality);
        Run("行为方向偏好与边界朝水域内移动", BehaviorDirectionPreferenceAndBoundary);
        Run("鱼获长度：按尺寸范围独立生成，直收无长度", CatchLengthUsesSizeRangeAndIndependentRng);
        Run("钓场：切换鱼池、保底与存档", SceneSwitchPreservesProgress);
        Run("图鉴：本地纪录、已读、分场景与解锁资格", CompendiumRecordsAndUnlock);
        Run("图鉴：场景集齐、全铱星收集与 80 格总进度", CompendiumOverallProgress);
        Run("保底提示：待命条件与条件满足后兑现", GuaranteeHints);
        Run("图鉴：存档导出读入、无效条目与旧档迁移", CompendiumSaveLoadAndMigration);
        Run("图鉴读档：未解锁场景不能成为上次场景", CompendiumLastSceneRequiresUnlock);
        Run("存档 v3：图鉴段往返、严格校验与异常恢复", InventorySaveV3CompendiumValidation);
        Run("存档 v3：丢弃未知鱼种/场景图鉴记录前先备份，备份失败禁止覆盖", CompendiumDiscardBacksUpBeforeOverwrite);
        Run("存档会话：补存重试保留 v3 图鉴数据", SaveSessionRetryPreservesCompendium);

        Console.WriteLine($"==== {_passed} 通过 / {_failed} 失败 ====");
        return _failed == 0 ? 0 : 1;
    }

    /// <summary>固定随机落点验证饵效，并逐档检查满配高度。</summary>
    private static void TackleShop()
    {
        var target = new FishSpecies { Id = "rare", Profile = FishProfiles.Master, Weather = FishingWeather.Rain };
        var direct = new FishSpecies { Id = "weed", Mode = FishModes.Direct };
        var catalog = new FishCatalog(new[] { target, direct }, new[]
        {
            new SceneCatalog { Id = "test", Slots = new[] {
                new SceneSlot("rare", FishZone.Near, 2), new SceneSlot("weed", FishZone.Near, 5) } }
        });
        var picker = new FishPoolPicker(catalog, 1);
        var cast = new CastSnapshot("test", 0, FishZone.Near, new FishingCondition(600, FishingWeather.Rain, false, true));
        Assert(picker.DrawWithRoll(cast, 2).Fish == direct, "空钩维持原权重");
        var common = cast with { Bait = Tackle.Universal };
        var special = cast with { Bait = "rare" };
        Assert(picker.DrawWithRoll(common, 3).Fish == target && picker.DrawWithRoll(common, 4).Fish == direct, "通用饵双倍");
        Assert(picker.DrawWithRoll(special, 5).Fish == target && picker.DrawWithRoll(special, 6).Fish == direct
            && picker.Draw(special).BaitUsed == "rare", "专用饵三倍");
        Assert(picker.Draw(special with { Condition = cast.Condition with { Weather = FishingWeather.Sunny } }).BaitUsed == "",
            "天气不符不扣饵");
        picker.MarkLit("test", "rare");
        picker.RestoreDuplicateCount("test", FishZone.Near, FishingRules.DuplicateLimit);
        var guaranteed = picker.Draw(special);
        Assert(guaranteed.UsedGuarantee && guaranteed.Fish == direct && guaranteed.BaitUsed == "", "保底优先");
        var inv = new InventoryService();
        inv.Load(Array.Empty<InventoryItem>(), 29250, FishingRods.Iridium);
        Assert(!inv.TryUpgradeFloat(2) && inv.TryUpgradeFloat(1) && inv.TryUpgradeFloat(2)
            && inv.TryUpgradeFloat(3) && !inv.TryUpgradeFloat(4), "浮漂逐级购买");
        Assert(!inv.TryBuyBait("weed", catalog) && inv.TryBuyBait(Tackle.Universal, catalog)
            && inv.TryBuyBait("rare", catalog) && inv.Gold == 0 && !inv.TryBuyBait("rare", catalog), "核价与扣款");
        Assert(inv.TryEquipBait("") && !inv.TryConsumeBait("rare") && inv.TryEquipBait("rare"), "卸下和切换");
        for (int n = 0; n < Tackle.Pack; n++)
            Assert(inv.TryConsumeBait("rare"), "每竿一颗");
        Assert(inv.Gear.Active == "" && inv.TryEquipBait(Tackle.Universal), "耗尽自动卸下");
        for (var rod = FishingRods.Find(FishingRods.Bamboo); rod != null; rod = FishingRods.Next(rod.Id))
        {
            double previousGain = 0;
            for (int level = 1; level < Tackle.Floats.Count; level++)
            {
                double gain = Tackle.HalfHeight(rod, level) / Tackle.HalfHeight(rod, level - 1) - 1;
                Assert(gain > previousGain, $"{rod.Name} 的浮漂升级增幅应逐级提高");
                previousGain = gain;
            }
        }
        foreach (var key in FishingRules.Profiles.Keys)
        {
            if (key == FishProfiles.Direct)
                continue;
            var cfg = FastConfig();
            cfg.Profile = key;
            var basic = new FishingSession(cfg, 42);
            Assert(Math.Abs(basic.BarHalfHeight * 2 - 0.23) < 1e-10, $"{key} 基础条长统一为 23%");
            var session = new FishingSession(cfg, 42, rod: inv.Rod) { FloatLevel = inv.Gear.FloatLevel };
            Assert(session.BeginCharge() && session.ReleaseCast(), "抛竿成功");
            session.FloatLevel = 0;
            Assert(session.CastFloatLevel == 3, "抛出后浮漂外观保持不变");
            Assert(Math.Abs(session.BarHalfHeight * 2 - 1.0 / 3) < 1e-10, "满配锁定三分之一");
        }
        string path = Path.GetTempFileName();
        try
        {
            Assert(InventorySave.Save(path, inv.Items, inv.Gold, out _, null, inv.Rod, inv.Gear), "保存渔具");
            var saved = InventorySave.Load(path);
            Assert(saved.Status == InventoryLoadStatus.Ok && saved.Gear.Active == Tackle.Universal
                && saved.Gear.Count(Tackle.Universal) == 10 && saved.Gear.FloatLevel == 3, "恢复鱼饵和浮漂");
            var json = JsonNode.Parse(File.ReadAllText(path))!;
            var gear = json["gear"]!;
            json["version"] = 5;
            gear["floatLevel"] = 2;
            File.WriteAllText(path, json.ToJsonString());
            var migrated = InventorySave.Load(path);
            Assert(migrated.Status == InventoryLoadStatus.Ok && migrated.Gear.FloatLevel == 3
                && migrated.Gear.Active == Tackle.Universal, "旧档星辉漂仍保留满级与鱼饵");
            gear["floatLevel"] = 3;
            File.WriteAllText(path, json.ToJsonString());
            var bad = InventorySave.Load(path);
            Assert(bad.NeedsBackup && bad.Gear.FloatLevel == 0 && bad.Rod == inv.Rod
                && bad.Gear.Active == Tackle.Universal, "v5 越界浮漂触发备份，保留鱼竿和鱼饵");
            json["version"] = InventorySave.CurrentVersion;
            gear["stock"]!["rare"] = "损坏";
            gear["active"] = "rare";
            File.WriteAllText(path, json.ToJsonString());
            var partial = InventorySave.Load(path);
            Assert(partial.NeedsBackup && partial.Gear.FloatLevel == 3 && partial.Gear.Active == ""
                && partial.Gear.Count("rare") == 0 && partial.Gear.Count(Tackle.Universal) == 10,
                "损坏的鱼饵自动卸下，保留其他库存和浮漂");
            gear.AsObject().Remove("floatLevel");
            gear["stock"]!.AsObject().Remove("rare");
            gear["active"] = "";
            File.WriteAllText(path, json.ToJsonString());
            Assert(InventorySave.Load(path).NeedsBackup, "缺失浮漂等级时先备份原档");
        }
        finally { File.Delete(path); }
    }

    /// <summary>从卖鱼到满级，并检查旧档、异常装备和抛竿中途升级。</summary>
    private static void RodShop()
    {
        var inv = new InventoryService();
        inv.Add(new InventoryItem { ItemId = "carp", UnitPrice = 40, Count = 800 });
        Assert(!inv.TryUpgradeRod(FishingRods.Iron) && inv.Gold == 0 && inv.Rod == FishingRods.Bamboo,
            "余额不足不能升级");
        Assert(inv.TrySellAllUnlocked(out _) && inv.Gold == 32000, "卖鱼获得金币");
        Assert(!inv.TryUpgradeRod(FishingRods.Gold) && inv.Gold == 32000, "不能跳级");
        var session = new FishingSession(FastConfig(), 42);
        Assert(session.BeginCharge() && session.ReleaseCast(), "竹竿抛出");
        Assert(inv.TryUpgradeRod(FishingRods.Iron) && !inv.TryUpgradeRod(FishingRods.Iron)
            && inv.Gold == 29000, "重复确认只扣一次");
        double original = session.BarHalfHeight;
        session.EquipRod(inv.Rod);
        Assert(session.BarHalfHeight == original, "等鱼时升级不影响本竿接鱼条");
        Assert(session.CastRod == FishingRods.Bamboo && session.CancelFishing()
            && session.BeginCharge() && session.ReleaseCast() && session.CastRod == FishingRods.Iron,
            "新竿从下次抛竿生效");
        Assert(Math.Abs(session.BarHalfHeight - original * 1.03) < 1e-9, "铁竿增加 3%");
        foreach (var (id, factor) in new[] { (FishingRods.Gold, 1.06), (FishingRods.Iridium, 1.09) })
        {
            var upgraded = new FishingSession(FastConfig(), 42, rod: id);
            Assert(upgraded.BeginCharge() && upgraded.ReleaseCast()
                && Math.Abs(upgraded.BarHalfHeight - original * factor) < 1e-9, "高级鱼竿的条长加成不叠加");
        }
        Assert(inv.TryUpgradeRod(FishingRods.Gold) && inv.Gold == 20000
            && inv.TryUpgradeRod(FishingRods.Iridium) && inv.Gold == 0, "刚好足够升到满级");
        Assert(FishingRods.Next(inv.Rod) == null && !inv.TryUpgradeRod(FishingRods.Iridium), "满级停止升级");

        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, """{"version":3,"gold":3050,"items":[],"compendium":{"records":[],"duplicates":[],"unlockedScenes":[],"lastScene":"river"}}""");
            var old = InventorySave.Load(path);
            inv.Load(old.Items, old.Gold, old.Rod);
            Assert(old.Status == InventoryLoadStatus.Ok && inv.Rod == FishingRods.Bamboo
                && inv.TryUpgradeRod(FishingRods.Iron), "旧档从竹竿开始");
            Assert(InventorySave.Save(path, inv.Items, inv.Gold, out _, old.Compendium, inv.Rod), "保存升级");
            var saved = InventorySave.Load(path);
            Assert(saved.Status == InventoryLoadStatus.Ok && saved.Rod == FishingRods.Iron && saved.Gold == 50,
                "保存装备和扣款后的余额");
            File.WriteAllText(path, File.ReadAllText(path).Replace("iron", "unknown"));
            var recovered = InventorySave.Load(path);
            Assert(recovered.NeedsBackup && recovered.Rod == FishingRods.Bamboo && recovered.Gold == 50,
                "异常鱼竿触发备份并保留金币");
        }
        finally
        {
            File.Delete(path);
        }
    }


    /// <summary>检查竹竿品质规则（70/25/5/0 与完美升档）、松手抽鱼、连续重抛和失败不发奖。</summary>
    private static void CatchRules()
    {
        var fish = FastConfig();
        fish.BasePrice = 30;
        fish.SilverPrice = 37;
        fish.GoldPrice = 45;
        fish.IridiumPrice = 60;
        fish.QualityRule = QualityRules.Rod;
        var prices = new[] { 30, 37, 45, 60 };
        int[] odds = { 70, 25, 5, 0 };
        int roll = 0;
        for (int rank = 0; rank < odds.Length; rank++)
        for (int i = 0; i < odds[rank]; i++, roll++)
        {
            var normal = FishCatch.Create(fish, FishingRods.Bamboo, roll, false);
            var perfect = FishCatch.Create(fish, FishingRods.Bamboo, roll, true);
            Assert(normal.Price == prices[rank], $"竹竿基础品质概率异常：点数 {roll}");
            Assert(perfect.Price == prices[Math.Min(rank + 1, 3)], "完美遛鱼升一级，铱星封顶");
        }
        Assert(FishCatch.Create(fish, FishingRods.Bamboo, 99, false).Quality == "金星", "竹竿非完美 99 点应为金星");
        Assert(FishCatch.Create(fish, FishingRods.Bamboo, 99, true).Quality == "铱星", "竹竿完美时金星应升为铱星");

        FishConfig direct = DifficultyPresets.BuildConfig(MakeDirectFish("green_algae", 15));
        FishCatch directCatch = FishCatch.Create(direct, FishingRods.Iridium, 99, true);
        Assert(directCatch.Quality == "普通" && directCatch.Price == 15, "直收类固定普通品质与普通价");

        var other = FastConfig();
        other.DisplayName = "第二种鱼";
        int draws = 0;
        var s = new FishingSession(other, 12, _ => FishDrawResult.Ok(++draws == 1 ? fish : other));
        ReachBite(s, 1.1);
        Assert(draws == 1 && s.FishDisplayName == fish.DisplayName, "首竿应在松手时抽一次并保持整竿不变");
        s.Hook();
        StepUntil(s, () => s.Phase == FishingPhase.Result, () => Track(s), 60);
        Assert(s.Catch?.Name == fish.DisplayName && s.Catch.Price is 30 or 37 or 45 or 60, "首竿只能结算抽中的鱼");
        ReachBite(s);
        Assert(draws == 2 && s.FishDisplayName == other.DisplayName && s.Catch == null, "重抛应在松手时重新抽鱼并清空旧渔获");
        Hold(s, 1.1, false);
        Assert(s.Failure == FailureReason.MissedBite && s.Catch == null, "漏鱼无渔获");
    }

    /// <summary>检查所有音效在托盘模式和窗口形态下的权限。</summary>
    private static void SoundModes()
    {
        foreach (SoundCue cue in Enum.GetValues<SoundCue>())
        foreach (bool expanded in new[] { true, false })
        {
            bool bite = cue == SoundCue.Bite;
            Assert(!FishingCues.CanPlay(SoundMode.Muted, cue, expanded), $"静音仍播放 {cue}");
            Assert(FishingCues.CanPlay(SoundMode.BiteOnly, cue, expanded) == bite, $"仅鱼讯模式异常 {cue}");
            Assert(FishingCues.CanPlay(SoundMode.All, cue, expanded) == (expanded || bite), $"音效范围异常 {cue}");
        }
    }

    /// <summary>配乐选曲：专属曲优先，其次 theme，缺 theme 时按固定顺序回落到已有曲目而不是全场静音。</summary>
    private static void MusicTrackFallback()
    {
        string[] all = { "theme", "river", "ocean", "underground" };
        Assert(MusicTracks.SelectKey(all, "ocean") == "ocean", "有专属曲时优先用本钓场曲目");
        Assert(MusicTracks.SelectKey(all, "unknown") == "theme", "缺专属曲时回落到 theme");

        string[] partial = { "ocean", "river" };
        Assert(MusicTracks.SelectKey(partial, "river") == "river", "部分曲目下本钓场专属曲仍生效");
        Assert(MusicTracks.SelectKey(partial, "underground") == "river",
            "缺 theme 与其他钓场专属曲时应回落到固定顺序的已有曲目");
        Assert(MusicTracks.SelectKey(new[] { "river", "ocean" }, "underground") == "river",
            "回落结果不应依赖输入集合顺序");

        Assert(MusicTracks.SelectKey(new[] { "underground" }, "river") == "underground",
            "只有地下河配乐时在默认河流场景也应能播放");
        Assert(MusicTracks.SelectKey(Array.Empty<string>(), "river") == null, "没有曲目时返回 null");
    }

    /// <summary>同一帧重复同步模拟暂停，冲刺次数与实际预警逐次对齐。</summary>
    private static void SoundTiming()
    {
        var s = new FishingSession(FastConfig(), 101);
        var cues = new FishingCues();
        s.BeginCharge();
        Assert(cues.Update(s, false, false) == SoundCue.Charge, "蓄力开始");
        Hold(s, .8, true);
        Assert(cues.Update(s, false, false) == SoundCue.Max, "满力提示");
        Assert(cues.Update(s, false, false) == null, "满力不能连响");
        s.ReleaseCast();
        Assert(cues.Update(s, false, false) == SoundCue.Cast, "松手挥竿");
        StepUntil(s, () => s.Phase == FishingPhase.Waiting, () => false, 1);
        Assert(cues.Update(s, false, false) == SoundCue.Splash, "入水");
        StepUntil(s, () => s.Phase == FishingPhase.Bite, () => false, 2);
        Assert(cues.Update(s, false, false) == SoundCue.Bite, "咬钩");
        Assert(cues.Update(s, false, false) == null, "展开后不补播咬钩");
        s.Hook();
        Assert(cues.Update(s, false, false) == SoundCue.Hook, "抬竿");
        int warnings = 0, reels = 0;
        for (int i = 0; i < 600 && s.Phase == FishingPhase.Fighting; i++)
        {
            bool warning = s.IsTelegraphing;
            s.Advance(Step, Track(s));
            SoundCue? cue = cues.Update(s, false, false);
            Assert((cue == SoundCue.Warning) == (!warning && s.IsTelegraphing), "预警时机不符");
            if (cue == SoundCue.Warning) warnings++;
            if (cue == SoundCue.Reel) reels++;
            if (s.IsSuccess) Assert(cue == SoundCue.Landing, "鱼跃出水");
            Assert(cues.Update(s, false, false) == null, "同一状态重复播放");
        }
        Assert(s.IsSuccess && warnings > 0 && reels is > 0 and <= 3, "预警或卷线频率异常");
        Assert(cues.Update(s, true, false) == SoundCue.Basket, "鱼落入鱼篓");
        Assert(cues.Update(s, true, false) == null, "停留在结算页重复播放");
    }

    /// <summary>取消蓄力不响水花，直收没有遛鱼过程，失败没有入篓奖励。</summary>
    private static void SoundOutcomes()
    {
        var config = FastConfig();
        config.IsDirect = true;
        var s = new FishingSession(config, 45);
        var cues = new FishingCues();
        s.BeginCharge();
        cues.Update(s, false, false);
        s.CancelFishing();
        Assert(cues.Update(s, false, false) == null, "取消蓄力应安静");
        Cast(s, .1);
        cues.Update(s, false, false);
        s.CancelFishing();
        Assert(cues.Update(s, false, false) == SoundCue.Reel, "手动收竿");
        ReachBite(s);
        cues.Update(s, false, false);
        s.Hook();
        Assert(cues.Update(s, false, true) == SoundCue.Landing, "直收出水");
        Assert(cues.Update(s, true, true) == SoundCue.Discovery, "发现新鱼");
        s.DismissResult();
        Assert(cues.Update(s, false, true) == SoundCue.Close, "关闭结算");
        ReachBite(s);
        cues.Update(s, false, true);
        Hold(s, 1.2, false);
        Assert(cues.Update(s, false, true) == SoundCue.Escape, "漏鱼不能沿用上一竿的奖励");
    }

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

        s.Advance(5, false);
        Assert(s.Phase == FishingPhase.Result && s.Catch != null, "成功结算应持续显示，不能自动消失");
        Assert(s.DismissResult() && s.Phase == FishingPhase.Idle && s.Catch == null, "点击后应关闭结算并回到待机");
    }

    private static void MissedBite()
    {
        var s = new FishingSession(FastConfig(), 7);
        ReachBite(s);

        double t = StepUntil(s, () => s.Phase == FishingPhase.Result, () => false, 5);
        Assert(s.Failure == FailureReason.MissedBite && !s.IsSuccess, $"漏鱼应为 MissedBite，实际 {s.Failure}");
        Assert(t >= 1.0 - 1e-9 && t <= 1.2, $"鱼讯窗口约 1s，实际 {t:0.###}");

        Assert(s.PressScene() && s.Phase == FishingPhase.Idle, "漏鱼提示出现后应能立即关闭");
        Assert(s.BeginCharge(), "失败后应能再次蓄力抛竿（状态不卡死）");
    }

    private static void ChargePowerAndCastDistance()
    {
        var cfg = FastConfig();
        double span = cfg.CastChargeSeconds;
        double hold = cfg.CastMaxHoldSeconds;
        Assert(Math.Abs(span - 0.8) < 1e-9, $"默认蓄力单程应加快到 0.8s，实际 {span:0.###}s");
        Assert(Math.Abs(hold - 0.05) < 1e-9, $"默认峰值停留应由 CastMaxHoldSeconds 配置为 0.05s，实际 {hold:0.###}s");

        // 来回摆动：先摆到满，再落回 0，再重新上升；全程保持蓄力、不会自动抛竿
        var s = new FishingSession(cfg, 1);
        Assert(s.Phase == FishingPhase.Idle, "初始应待机");
        Assert(!s.ReleaseCast(), "待机时松手不应抛竿");
        Assert(s.BeginCharge(), "待机可开始蓄力");
        Assert(s.Phase == FishingPhase.Charging && Math.Abs(s.ChargePower) < 1e-12, "蓄力应从 0 开始");
        Hold(s, span, true);
        Assert(s.Phase == FishingPhase.Charging, "一直按住应保持蓄力，不会自动抛竿");
        Assert(Math.Abs(s.ChargePower - 1.0) < 1e-6, $"按住一个单程时间应摆到满力度：{s.ChargePower:0.###}");
        Hold(s, span + hold, true);
        Assert(s.Phase == FishingPhase.Charging, "回摆时也应保持蓄力");
        Assert(s.ChargePower < 0.02, $"峰值停留结束后再按住一个单程时间应落回 0：{s.ChargePower:0.###}");
        double minSeen = 1, maxSeen = 0;
        for (int i = 0; i < 80; i++)
        {
            s.Advance(Step, true);
            minSeen = Math.Min(minSeen, s.ChargePower);
            maxSeen = Math.Max(maxSeen, s.ChargePower);
        }
        Assert(minSeen >= 0 && maxSeen <= 1 && minSeen < 0.2 && maxSeen > 0.8, $"长按应反复在 0~1 间摆动：{minSeen:0.##}~{maxSeen:0.##}");

        // 更难命中 MAX：0.8s 单程 + 峰值仅 0.05s，力度 ≥0.99 的窗口收窄到约 0.066s（旧 1.1s+0.1s 约 0.122s）
        static double MeasureMaxWindow(FishConfig c)
        {
            var scan = new FishingSession(c, 9);
            scan.BeginCharge();
            double cycle = 2 * c.CastChargeSeconds + c.CastMaxHoldSeconds;
            int steps = (int)Math.Round(cycle / 0.001) + 1;
            double window = 0;
            for (int i = 0; i < steps; i++)
            {
                scan.Advance(0.001, true);
                if (scan.ChargePower >= FishConfig.MaxCastThreshold)
                    window += 0.001;
            }
            return window;
        }
        double maxWindow = MeasureMaxWindow(cfg);
        double expectedWindow = hold + 2 * span * (1 - FishConfig.MaxCastThreshold);
        Assert(Math.Abs(maxWindow - expectedWindow) < 0.005, $"MAX 命中窗口应约 {expectedWindow:0.000}s，实际 {maxWindow:0.000}s");
        Assert(maxWindow > 0.055 && maxWindow < 0.08, $"0.8s 单程 + 0.05s 峰值下 MAX 窗口应明显收窄：{maxWindow:0.000}s");

        // 峰值停留来自配置：单独调短 CastMaxHoldSeconds，MAX 窗口随之缩短
        var shortHoldCfg = FastConfig();
        shortHoldCfg.CastMaxHoldSeconds = 0.02;
        double shortWindow = MeasureMaxWindow(shortHoldCfg);
        Assert(shortWindow < maxWindow - 0.02
            && Math.Abs(shortWindow - (0.02 + 2 * span * (1 - FishConfig.MaxCastThreshold))) < 0.005,
            $"峰值停留应读取 CastMaxHoldSeconds：0.02s 时窗口 {shortWindow:0.000}s");

        // 满力：摆到顶时松开 → 力度 1.0、距离 1.0；飞行 0.45s 内不会提前进入等待
        var full = new FishingSession(cfg, 2);
        full.BeginCharge();
        Hold(full, span, true);
        Hold(full, hold, true);
        Assert(Math.Abs(full.ChargePower - 1.0) < 1e-6, "MAX 标记出现时应有短暂的满力命中时间");
        Assert(full.ReleaseCast() && full.Phase == FishingPhase.Casting, "摆到满力时松开应抛竿进入飞行");
        Assert(Math.Abs(full.LastCastPower - 1.0) < 1e-6 && Math.Abs(full.CastDistanceT - 1.0) < 1e-6, "满力度落点应为最远（距离 1.0）");
        full.Advance(0.2, false);
        Assert(full.Phase == FishingPhase.Casting, "飞行 0.45s 内不应提前进入等待");
        StepUntil(full, () => full.Phase == FishingPhase.Waiting, () => false, 2);
        Assert(full.Phase == FishingPhase.Waiting, "飞行结束应进入等待");

        // 去程半力：按住约半个单程，力度约 0.5，距离按线性映射落在中段
        var halfUp = new FishingSession(cfg, 3);
        halfUp.BeginCharge();
        Hold(halfUp, span * 0.5, true);
        double powerUp = halfUp.ChargePower;
        Assert(powerUp > 0.45 && powerUp < 0.55, $"去程按住约半个单程力度应约 0.5：{powerUp:0.###}");
        Assert(halfUp.ReleaseCast(), "半蓄力松手也应抛竿");
        Assert(Math.Abs(halfUp.CastDistanceT - halfUp.DistanceTFor(halfUp.LastCastPower)) < 1e-12, "落点距离应按力度线性映射");
        Assert(halfUp.CastDistanceT > cfg.MinCastPowerT && halfUp.CastDistanceT < 0.6, $"半力度落点应在中近段：{halfUp.CastDistanceT:0.###}");

        // 回程半力：摆到顶后回落约半个单程，力度同样约 0.5，落点与去程一致
        var halfDown = new FishingSession(cfg, 4);
        halfDown.BeginCharge();
        Hold(halfDown, span * 1.5 + hold, true);
        double powerDown = halfDown.ChargePower;
        Assert(powerDown > 0.45 && powerDown < 0.55, $"回程按住一个半单程力度应约 0.5：{powerDown:0.###}");
        Assert(halfDown.ReleaseCast(), "回程半力松手也应抛竿");
        Assert(Math.Abs(halfDown.LastCastPower - halfUp.LastCastPower) < 0.02, "去程与回程同一力度松开应得到相同力度");
        Assert(Math.Abs(halfDown.CastDistanceT - halfUp.CastDistanceT) < 0.02, "同一力度落点应一致");

        // 轻点：力度很小但受最小落点距离保护；力度越小落点越近（单调）
        var tap = new FishingSession(cfg, 5);
        tap.BeginCharge();
        Hold(tap, 0.05, true);
        tap.ReleaseCast();
        Assert(tap.LastCastPower > 0 && tap.LastCastPower < 0.1, $"轻点力度应很小：{tap.LastCastPower:0.###}");
        Assert(tap.CastDistanceT >= cfg.MinCastPowerT - 1e-9, "轻点也不能抛到岸上（最小落点保护）");
        Assert(tap.CastDistanceT < halfUp.CastDistanceT && halfUp.CastDistanceT < 1.0, "力气越大抛得越远（单调）");
    }

    /// <summary>蓄力与抛竿参数应来自会话基准配置，而不是上一竿抽中的鱼；浮漂等级越界时夹取到合法档位。</summary>
    private static void CastParamsStayBaseline()
    {
        var baseline = FastConfig();
        var previous = new FishConfig
        {
            Id = "previous", DisplayName = "上一竿",
            CastChargeSeconds = 2.5, CastMaxHoldSeconds = 0.4, CastFlightSeconds = 2.0,
            MinCastPowerT = 0.5, MaxStepSeconds = 0.05,
        };
        var next = new FishConfig
        {
            Id = "next", DisplayName = "下一竿",
            CastChargeSeconds = 0.2, CastMaxHoldSeconds = 0.2, CastFlightSeconds = 0.1,
            MinCastPowerT = 0.3, MaxStepSeconds = 0.02,
        };
        int draws = 0;
        var s = new FishingSession(baseline, 11, _ => FishDrawResult.Ok(++draws == 1 ? previous : next));

        // 第一竿抽到参数不同的“上一竿”鱼，收杆后该鱼配置仍留在会话中
        Assert(s.BeginCharge() && s.ReleaseCast() && s.Phase == FishingPhase.Casting, "第一竿应抛竿成功");
        Assert(s.CancelFishing() && s.Phase == FishingPhase.Idle, "飞行中收杆应回到待机");

        // 第二竿蓄力必须仍按基准配置（0.8s 单程）：半程力度约 0.5
        Assert(s.BeginCharge(), "第二竿应能开始蓄力");
        Hold(s, baseline.CastChargeSeconds * 0.5, true);
        Assert(s.ChargePower > 0.45 && s.ChargePower < 0.55, $"蓄力应使用基准单程 0.8s：{s.ChargePower:0.###}");
        Assert(s.ReleaseCast() && s.Phase == FishingPhase.Casting, "第二竿应抛竿成功");
        Assert(Math.Abs(s.CastDistanceT - s.DistanceTFor(s.LastCastPower)) < 1e-12, "落点距离应与力度线性映射");
        Assert(Math.Abs(s.DistanceTFor(0) - baseline.MinCastPowerT) < 1e-12,
            $"最小落点保护应取基准配置：{s.DistanceTFor(0):0.###}");
        Assert(Math.Abs(s.CastFlightSeconds - baseline.CastFlightSeconds) < 1e-12,
            "飞行时长应取基准配置");

        // 单次推进步长上限同样取基准配置（0.1s），不随上一竿鱼变化
        s.Advance(10.0, false);
        Assert(Math.Abs(s.PhaseTimeSeconds - baseline.MaxStepSeconds) < 1e-9,
            $"单步上限应取基准配置：{s.PhaseTimeSeconds:0.###}");

        Assert(new FishingSession(FastConfig(), 1) { FloatLevel = 99 }.FloatLevel == Tackle.Floats.Count - 1,
            "浮漂等级超过上限应夹取到最高档");
        Assert(new FishingSession(FastConfig(), 1) { FloatLevel = -5 }.FloatLevel == 0,
            "浮漂等级为负应夹取到最低档");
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

        double half = FishingRules.BarHalfHeight;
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

    private static void RetrieveFishingRod()
    {
        var charging = new FishingSession(FastConfig(), 10);
        charging.BeginCharge();
        Hold(charging, 0.4, true);
        Assert(charging.CancelFishing(), "蓄力时应能收杆");
        Assert(charging.Phase == FishingPhase.Idle && charging.ChargePower == 0, "收杆应清除蓄力并回到待机");
        Assert(!charging.CancelFishing(), "待机时重复收杆应无效");

        var waiting = new FishingSession(FastConfig(), 11);
        Cast(waiting, 0.5);
        Assert(waiting.CancelFishing() && waiting.Phase == FishingPhase.Idle, "等待鱼讯时应能收杆");
        Assert(waiting.BeginCharge(), "收杆后应能重新抛竿");

        var fighting = new FishingSession(FastConfig(), 12);
        ReachBite(fighting);
        Assert(!fighting.CancelFishing() && fighting.Phase == FishingPhase.Bite, "鱼咬钩后不能取消");
        fighting.Hook();
        Hold(fighting, 0.2, true);
        Assert(!fighting.CancelFishing() && fighting.Phase == FishingPhase.Fighting, "遛鱼时不能收杆");
    }

    /// <summary>按真实点击顺序检查同一输入不会同时收杆和抛竿。</summary>
    private static void SceneClicks()
    {
        var s = new FishingSession(FastConfig(), 12345);
        Assert(s.PressScene() && s.Phase == FishingPhase.Charging, "按下应开始蓄力");
        Assert(!s.PressScene() && s.ReleaseCast(), "蓄力只能由松开结束");
        Assert(s.PressScene() && s.Phase == FishingPhase.Idle, "飞行时可收回空钩");
        Assert(!s.ReleaseCast(), "收杆后松开不应再次抛竿");
        Cast(s, 0.5);
        Assert(s.PressScene() && !s.ReleaseCast() && s.Phase == FishingPhase.Idle, "等鱼时点击仅收杆");

        foreach (var expected in new[] { FailureReason.MissedBite, FailureReason.HookOff, FailureReason.None })
        {
            Assert(s.PressScene() && s.ReleaseCast(), "待机时可以抛竿");
            Assert(s.Failure == FailureReason.None && s.Progress == 0, "上轮结果不应残留");
            StepUntil(s, () => s.Phase == FishingPhase.Bite, () => false, 3);
            if (expected != FailureReason.MissedBite)
            {
                Assert(s.PressScene() && s.Phase == FishingPhase.Fighting, "鱼讯时点击直接抬竿");
                Assert(!s.PressScene() && !s.ReleaseCast(), "遛鱼中不能收杆或重抛");
            }
            StepUntil(s, () => s.Phase == FishingPhase.Result, () => expected == FailureReason.None && Track(s), 120);
            Assert(s.Phase == FishingPhase.Result && s.Failure == expected, "结算应符合本轮操作");
            if (expected != FailureReason.None)
            {
                string name = s.FishDisplayName;
                StepUntil(s, () => s.Phase == FishingPhase.Idle, () => false, 5);
                Assert(s.Phase == FishingPhase.Result && s.Failure == expected && s.Catch == null
                    && s.FishDisplayName == name, "跑鱼提示应保留本竿鱼名，不自动消失或生成渔获");
                Assert(s.PressScene() && s.Phase == FishingPhase.Idle && !s.ReleaseCast(), "点击只关闭跑鱼提示");
            }
        }
        Assert(s.PressScene() && s.Phase == FishingPhase.Idle, "成功后第一次点击只关闭结算");
        Assert(s.PressScene() && s.Phase == FishingPhase.Charging, "关闭结算后第二次点击才开始蓄力");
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
        // 让第五步明确越过重叠边界，避免浮点舍入决定结果。
        cfg.BarFallSpeed = 0.66;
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

        // 前四步仍在重叠区内。
        StepChecked(s, 4, false, expectOverlap: true);
        Assert(Math.Abs(s.Progress - (p0 + 4 * gain)) < 1e-9, $"重叠 0.2s 进度应 +4×{gain:0.####}，实际 {s.Progress:0.####}");

        // 继续松开后脱离重叠，直到触底都应持续掉进度。
        double p1 = s.Progress;
        for (int i = 0; i < 12; i++)
        {
            double before = s.Progress;
            s.Advance(Step, false);
            Assert(!s.IsOverlap, $"松开期间不应重叠（第 {i + 1} 步）");
            Assert(s.Progress < before, $"未重叠时应掉进度（第 {i + 1} 步）");
        }
        Assert(Math.Abs(s.BarCenter - s.BarHalfHeight) < 1e-9, $"接鱼条应落到底：{s.BarCenter:0.###}");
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
        // 分别在未加压与后期强加速（倍率最高 1.6）下验证：实际预警时长不因时间线加速而缩短
        foreach ((double startProgress, double boost) in new[] { (0.6, 0.0), (0.4, 0.6) })
        {
            var cfg = FastConfig();
            cfg.LateFightStartProgress = startProgress;
            cfg.LateFightSpeedBoost = boost;
            var s = new FishingSession(cfg, 101);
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

            Assert(dashStarts.Count >= 1, $"本轮应至少出现一次冲刺（boost={boost} t={t:0.##}）");
            foreach (double dashStart in dashStarts)
            {
                bool matched = false;
                foreach (double telegraphStart in telegraphStarts)
                {
                    double lead = dashStart - telegraphStart;
                    if (lead >= 0.55 && lead <= 0.85)
                        matched = true;
                }
                Assert(matched, $"冲刺 @{dashStart:0.##}s 前应有约 0.7s 的预警（boost={boost} 预警开始：{string.Join(",", telegraphStarts)}）");
            }
            Assert(telegraphStarts.Count >= dashStarts.Count, "每次冲刺前都应有预警");
        }
    }

    private static void LargeDeltaDropped()
    {
        var s = new FishingSession(FastConfig(), 31);
        Assert(s.BeginCharge(), "BeginCharge 应成功");

        s.Advance(30.0, true); // 休眠/卡顿级大间隔：只能按 MaxStepSeconds=0.1 处理
        Assert(s.Phase == FishingPhase.Charging, "大间隔不应自动抛竿");
        Assert(s.ChargePower <= 0.1 / new FishConfig().CastChargeSeconds + 1e-9, $"大间隔只应推进 0.1s 蓄力：{s.ChargePower:0.###}");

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
        DifficultyProfile easy = FishingRules.Profiles[FishProfiles.Easy];
        Assert(cfg.WaitMinSeconds == easy.WaitMinSeconds && cfg.WaitMaxSeconds == easy.WaitMaxSeconds,
            "默认等待范围应取简单档");
        Assert(FishingRules.Profiles.Values.All(p => p.WaitMaxSeconds <= 30),
            "所有难度档位的等待上限不应超过 30s");
        Assert(cfg.WaitMaxSeconds <= 30, "默认等待上限不应超过 30s");
        Assert(cfg.BiteWindowSeconds >= 6 && cfg.BiteWindowSeconds <= 8, "默认鱼讯窗口应在 6–8s");
        Assert(Math.Abs(cfg.FightInitialBar - cfg.FightInitialFish) <= FishingRules.BarHalfHeight + cfg.FishHalfHeight, "默认初始位置应保证开局重叠");

        double minFight = double.MaxValue;
        double maxFight = 0;
        foreach (int seed in new[] { 101, 202, 303, 404, 505 })
        {
            var s = new FishingSession(cfg, seed);
            Cast(s, 0.5);
            double wait = StepUntil(s, () => s.Phase == FishingPhase.Bite, () => false, 60);
            Assert(s.Phase == FishingPhase.Bite, $"seed={seed} 应在 60s 内进入鱼讯");
            Assert(wait >= easy.WaitMinSeconds - 1e-9 && wait <= easy.WaitMaxSeconds + Step + 1e-9,
                $"seed={seed} 等待时长越界：{wait:0.##}s");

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

    /// <summary>后期加压：进度越高鱼越挣扎（时间线加速），加压只升不降；加速参数越大后期越难。</summary>
    private static void LateFightEscalation()
    {
        static FishConfig StillFish(double boost)
        {
            var cfg = FastConfig();
            cfg.CalmMoveMin = 0;
            cfg.CalmMoveMax = 0;
            cfg.PullIntervalMin = 9999;
            cfg.PullIntervalMax = 9999;
            cfg.DashFirstDelayMin = 9999;
            cfg.DashFirstDelayMax = 9999;
            cfg.MaxDashes = 0;
            cfg.LateFightStartProgress = 0.5;
            cfg.LateFightSpeedBoost = boost;
            return cfg;
        }

        // 进度未到起始阈值：不加压
        var calm = new FishingSession(StillFish(0.6), 21);
        ReachBite(calm);
        calm.Hook();
        Assert(calm.LateFightIntensity == 0 && Math.Abs(calm.FishSpeedMultiplier - 1.0) < 1e-12,
            $"进度低于阈值时不应加压：intensity={calm.LateFightIntensity:0.###} speed={calm.FishSpeedMultiplier:0.###}");
        Hold(calm, 0.2, false);
        Assert(calm.LateFightIntensity == 0 && Math.Abs(calm.FishSpeedMultiplier - 1.0) < 1e-12,
            "进度仍在阈值下时鱼速倍率应保持 1");

        // 同一静止鱼、同一种子：贴住鱼把进度推到 0.8 以上；后期加速越大，时间线推进越快
        var easy = new FishingSession(StillFish(0.3), 5);
        var hard = new FishingSession(StillFish(0.6), 5);
        foreach (var s in new[] { easy, hard })
        {
            ReachBite(s);
            s.Hook();
        }
        double elapsed = 0;
        while ((easy.Progress < 0.8 || hard.Progress < 0.8) && easy.Phase == FishingPhase.Fighting && hard.Phase == FishingPhase.Fighting)
        {
            easy.Advance(Step, Track(easy));
            hard.Advance(Step, Track(hard));
            elapsed += Step;
        }
        Assert(easy.Phase == FishingPhase.Fighting && hard.Phase == FishingPhase.Fighting && easy.Progress >= 0.8 && hard.Progress >= 0.8,
            $"应仍在遛鱼且进度超过 0.8：easy={easy.Progress:0.###} hard={hard.Progress:0.###}");
        Assert(easy.LateFightIntensity > 0.5 && easy.LateFightIntensity < 1.0, $"进度 0.8 时应处于后期加压中段：{easy.LateFightIntensity:0.###}");
        Assert(Math.Abs(easy.Progress - hard.Progress) < 1e-9 && Math.Abs(easy.LateFightIntensity - hard.LateFightIntensity) < 1e-9,
            "静止鱼同期推进，两者进度与加压强度应一致");
        Assert(hard.FishSpeedMultiplier > easy.FishSpeedMultiplier + 0.1,
            $"后期加速参数越大倍率越高：easy={easy.FishSpeedMultiplier:0.###} hard={hard.FishSpeedMultiplier:0.###}");
        Assert(easy.BehaviorTimeSeconds > elapsed + 0.2,
            $"进入后期后鱼时间线应快于真实时间：timeline={easy.BehaviorTimeSeconds:0.###} real={elapsed:0.###}");
        Assert(hard.BehaviorTimeSeconds > easy.BehaviorTimeSeconds + 0.2,
            $"后期加速越大时间线推进越多：easy={easy.BehaviorTimeSeconds:0.###} hard={hard.BehaviorTimeSeconds:0.###}");

        // 进度回落但加压只升不降：鱼不会因为进度被打回去而放松
        double pressureAtPeak = hard.FishSpeedMultiplier;
        double progressAtPeak = hard.Progress;
        Hold(hard, 1.2, false);
        Assert(hard.Phase == FishingPhase.Fighting, "松手 1.2s 应仍在遛鱼");
        Assert(hard.Progress < progressAtPeak - 0.05, $"松手后进度应明显回落：{progressAtPeak:0.###} → {hard.Progress:0.###}");
        Assert(hard.FishSpeedMultiplier >= pressureAtPeak - 1e-9,
            $"后期加压只升不降：峰值倍率 {pressureAtPeak:0.###}，回落至 {hard.FishSpeedMultiplier:0.###}");
    }

    /// <summary>悬浮球只读 IsCastOut/HasFishOn：待机/蓄力/结算为空闲，飞行/等待为等鱼，鱼讯/遛鱼为鱼咬钩。</summary>
    private static void BallStateMarkers()
    {
        var s = new FishingSession(FastConfig(), 42);
        Assert(!s.IsCastOut && !s.HasFishOn, "待机应为空闲");

        Assert(s.BeginCharge(), "应可开始蓄力");
        Assert(!s.IsCastOut && !s.HasFishOn, "蓄力尚未抛竿，仍为空闲");
        Assert(s.ReleaseCast(), "蓄力中应可松手抛竿");
        Assert(s.Phase == FishingPhase.Casting && s.IsCastOut && !s.HasFishOn, "抛投飞行中应为等鱼");

        StepUntil(s, () => s.Phase == FishingPhase.Waiting, () => false, 2);
        Assert(s.Phase == FishingPhase.Waiting && s.IsCastOut && !s.HasFishOn, "等待鱼讯应为等鱼");

        StepUntil(s, () => s.Phase == FishingPhase.Bite, () => false, 2);
        Assert(s.Phase == FishingPhase.Bite && s.IsCastOut && s.HasFishOn, "鱼讯应为鱼咬钩");

        Assert(s.Hook(), "鱼讯期间应可抬竿");
        Assert(s.Phase == FishingPhase.Fighting && s.IsCastOut && s.HasFishOn, "遛鱼中应为鱼咬钩");
        Assert(!s.CancelFishing(), "遛鱼中收杆应失败");

        StepUntil(s, () => s.Phase == FishingPhase.Result, () => false, 60);
        Assert(s.Phase == FishingPhase.Result && !s.IsCastOut && !s.HasFishOn, "结算应回到空闲");
        Assert(s.PressScene() && s.Phase == FishingPhase.Idle && !s.IsCastOut && !s.HasFishOn, "脱钩后可立即点击回待机");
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

    private static void InventoryStackingAndStats()
    {
        var inv = new InventoryService();
        Assert(inv.IsEmpty && inv.SlotCount == 0 && inv.TotalCount == 0 && inv.TotalValue == 0, "新库存应为空");

        var silver = new FishCatch("carp", "鲤鱼", "常见的池鱼。", "res://assets/art/fish/carp.png", 15, "银星", 37);
        var silverAgain = silver with { };
        var gold = silver with { Quality = "金星", Price = 45 };
        inv.Add(InventoryItem.FromCatch(silver));
        inv.Add(InventoryItem.FromCatch(silverAgain));
        inv.Add(InventoryItem.FromCatch(gold));

        Assert(inv.SlotCount == 2, $"同鱼种不同品质应各占一格，实际 {inv.SlotCount} 格");
        InventoryItem? stack = inv.Find(ItemCategories.Fish, "carp", "银星");
        Assert(stack != null && stack.Count == 2 && stack.UnitPrice == 37 && stack.TotalValue == 74,
            "同鱼种同品质应合并数量并保留该品质单价");
        Assert(stack!.Category == ItemCategories.Fish && stack.DisplayName == "鲤鱼" && stack.Description == "常见的池鱼。"
            && stack.SpritePath == "res://assets/art/fish/carp.png" && stack.QualityRank == 1,
            "入库应保留鱼种展示信息与品质等级");
        Assert(inv.TotalCount == 3 && inv.TotalValue == 74 + 45,
            $"总数量/总价值应汇总所有格子：count={inv.TotalCount} value={inv.TotalValue}");

        var chub = new InventoryItem
        {
            ItemId = "chub", DisplayName = "鲢鱼", Quality = ItemQuality.Normal, UnitPrice = 50, Count = 4,
        };
        inv.Add(chub);
        Assert(inv.SlotCount == 3 && inv.TotalCount == 7 && inv.TotalValue == 74 + 45 + 200, "不同鱼种应另占一格并计入统计");
    }

    private static void InventorySortOrder()
    {
        var inv = new InventoryService();
        inv.Add(new InventoryItem { ItemId = "chub", DisplayName = "鲢鱼", Quality = "银星", UnitPrice = 62, Count = 1 });
        inv.Add(new InventoryItem { ItemId = "carp", DisplayName = "鲤鱼", Quality = "普通", UnitPrice = 30, Count = 1 });
        inv.Add(new InventoryItem { ItemId = "carp", DisplayName = "鲤鱼", Quality = "铱星", UnitPrice = 60, Count = 1 });
        inv.Add(new InventoryItem { ItemId = "carp", DisplayName = "鲤鱼", Quality = "金星", UnitPrice = 45, Count = 1 });
        inv.Add(new InventoryItem { ItemId = "carp", DisplayName = "鲤鱼", Quality = "银星", UnitPrice = 37, Count = 1 });

        string[] order = inv.Items.Select(i => $"{i.ItemId}:{i.Quality}").ToArray();
        string[] expected = { "carp:铱星", "carp:金星", "carp:银星", "carp:普通", "chub:银星" };
        Assert(order.SequenceEqual(expected), $"排序应为按鱼种分组、同鱼种品质从高到低：{string.Join(", ", order)}");
    }

    private static void InventorySaveRoundTrip()
    {
        string dir = Path.Combine(Path.GetTempPath(), "FinTaleTests_" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(dir, "inventory.json");
        try
        {
            var inv = new InventoryService();
            inv.Add(new InventoryItem
            {
                ItemId = "carp", DisplayName = "鲤鱼", Description = "常见的池鱼。",
                SpritePath = "res://assets/art/fish/carp.png", Quality = "金星", UnitPrice = 45, Count = 2,
            });
            inv.Add(new InventoryItem
            {
                ItemId = "chub", DisplayName = "鲢鱼", Description = "常见的淡水鱼。",
                SpritePath = "res://assets/art/fish/chub.png", Quality = "普通", UnitPrice = 50, Count = 1,
            });
            inv.Find(ItemCategories.Fish, "chub", "普通")!.Locked = true;

            Assert(InventorySave.Save(path, inv.Items, 88, out string? saveError) && saveError == null,
                $"保存存档应成功：{saveError}");
            Assert(File.Exists(path), "存档文件应写入磁盘");
            string json = File.ReadAllText(path);
            Assert(json.Contains("鲤鱼") && json.Contains("金星") && json.Contains("\"version\": 6")
                && json.Contains("\"gold\": 88") && json.Contains("\"locked\": true") && json.Contains("\"compendium\""),
                "存档应为可读 JSON（v6，含中文、金币、锁定状态与图鉴段）");

            InventoryLoadResult loaded = InventorySave.Load(path);
            List<InventoryItem> loadedItems = loaded.Items;
            Assert(loaded.Status == InventoryLoadStatus.Ok && loaded.Error == null && loadedItems.Count == 2,
                $"读档应成功：{loaded.Status} {loaded.Error}");
            var restored = new InventoryService();
            restored.Load(loadedItems, loaded.Gold);
            Assert(restored.SlotCount == inv.SlotCount && restored.TotalCount == inv.TotalCount
                && restored.TotalValue == inv.TotalValue && restored.Gold == 88, "读档后的库存统计与金币应与存档前一致");
            InventoryItem? carp = restored.Find(ItemCategories.Fish, "carp", "金星");
            Assert(carp != null && carp.Count == 2 && carp.UnitPrice == 45 && carp.DisplayName == "鲤鱼" && !carp.Locked,
                "读档应还原每格的物品信息、品质、数量与锁定状态");
            Assert(restored.Find(ItemCategories.Fish, "chub", "普通") is { Locked: true }, "锁定状态应随存档还原");

            InventoryLoadResult missing = InventorySave.Load(Path.Combine(dir, "missing.json"));
            Assert(missing.Status == InventoryLoadStatus.Missing && missing.Error == null && missing.Items.Count == 0,
                "没有存档时应返回 Missing 与空库存且不报错");

            File.WriteAllText(path, "{ 这不是合法 JSON");
            InventoryLoadResult corrupt = InventorySave.Load(path);
            Assert(corrupt.Status == InventoryLoadStatus.Corrupt && corrupt.Items.Count == 0 && !string.IsNullOrEmpty(corrupt.Error),
                "损坏存档应返回 Corrupt、空库存并报告错误");

            File.WriteAllText(path,
                "{\"version\":1,\"items\":[" +
                "{\"category\":\"fish\",\"itemId\":\"carp\",\"displayName\":\"鲤鱼\",\"quality\":\"银星\",\"unitPrice\":37,\"count\":2}," +
                "{\"category\":\"fish\",\"itemId\":\"carp\",\"displayName\":\"鲤鱼\",\"quality\":\"银星\",\"unitPrice\":37,\"count\":3}," +
                "{\"itemId\":\"\",\"quality\":\"普通\",\"unitPrice\":10,\"count\":1}," +
                "{\"itemId\":\"chub\",\"quality\":\"普通\",\"unitPrice\":50,\"count\":0}]}");
            InventoryLoadResult merged = InventorySave.Load(path);
            var mergedService = new InventoryService();
            mergedService.Load(merged.Items);
            Assert(merged.Status == InventoryLoadStatus.Recovered && merged.DroppedItemCount == 2
                && !string.IsNullOrEmpty(merged.Error) && merged.NeedsBackup
                && mergedService.SlotCount == 1 && mergedService.TotalCount == 5,
                $"重复格合并、异常条目计入恢复状态：status={merged.Status} dropped={merged.DroppedItemCount} slots={mergedService.SlotCount} count={mergedService.TotalCount}");
        }
        finally
        {
            if (Directory.Exists(dir))
                Directory.Delete(dir, true);
        }
    }

    private static void InventoryRemove()
    {
        var inv = new InventoryService();
        inv.Add(new InventoryItem
        {
            ItemId = "carp", DisplayName = "鲤鱼", Quality = "银星", UnitPrice = 37, Count = 3,
        });

        Assert(inv.TryRemove("carp", "银星", 2), "数量足够时应能扣除（为出售预留）");
        Assert(inv.TotalCount == 1 && inv.TotalValue == 37, "扣除后统计应更新");
        Assert(!inv.TryRemove("carp", "银星", 2), "数量不足时扣除应失败");
        Assert(inv.TotalCount == 1, "扣除失败不应修改库存");
        Assert(!inv.TryRemove("carp", "金星", 1), "品质不匹配时不应扣除");
        Assert(inv.TryRemove("carp", "银星", 1) && inv.IsEmpty && inv.SlotCount == 0 && inv.TotalValue == 0,
            "扣完最后一格应移除该格并回到空库存");
        Assert(!inv.TryRemove("carp", "银星", 1), "空库存不可再扣除");
    }

    private static void InventoryCorruptBackup()
    {
        string dir = NewTestDir();
        string path = Path.Combine(dir, "inventory.json");
        try
        {
            const string broken = "{ \"version\": 1, \"items\": [ { \"itemId\": \"carp\"";
            File.WriteAllText(path, broken);

            var store = new InventoryStore(path);
            InventoryLoadResult result = store.Load();
            Assert(result.Status == InventoryLoadStatus.Corrupt && result.Items.Count == 0,
                $"损坏存档应识别为 Corrupt：{result.Status}");
            Assert(store.CanSave && store.CorruptBackupPath != null && File.Exists(store.CorruptBackupPath),
                "损坏存档应先备份原文件再允许保存");
            Assert(File.ReadAllText(store.CorruptBackupPath!) == broken, "备份文件应与损坏原文件内容一致");
            Assert(File.Exists(path), "备份后原文件应保留到新存档写入");

            var inv = new InventoryService();
            inv.Add(new InventoryItem { ItemId = "carp", DisplayName = "鲤鱼", Quality = "普通", UnitPrice = 30, Count = 1 });
            Assert(store.Save(inv.Items, 0, out string? saveError) && saveError == null, $"备份后应允许保存新存档：{saveError}");
            InventoryLoadResult reloaded = InventorySave.Load(path);
            Assert(reloaded.Status == InventoryLoadStatus.Ok && reloaded.Items.Count == 1 && reloaded.Items[0].Count == 1,
                "备份后写入的新存档应可正常读回");
            Assert(File.ReadAllText(store.CorruptBackupPath!) == broken, "原损坏文件的备份不应被新存档改动");
            Assert(Directory.GetFiles(dir, "*.tmp").Length == 0, "保存后不应残留临时文件");

            string freshPath = Path.Combine(dir, "fresh.json");
            var freshStore = new InventoryStore(freshPath);
            InventoryLoadResult freshResult = freshStore.Load();
            Assert(freshResult.Status == InventoryLoadStatus.Missing && freshStore.CanSave,
                "没有存档时应返回 Missing 并允许保存");
            Assert(freshStore.Save(inv.Items, 0, out string? freshError) && freshError == null && File.Exists(freshPath),
                $"没有存档时应能创建新存档：{freshError}");
        }
        finally
        {
            DeleteTestDir(dir);
        }
    }

    private static void InventorySaveProtection()
    {
        string dir = NewTestDir();
        string path = Path.Combine(dir, "inventory.json");
        try
        {
            // 版本高于当前程序：读成空库存但禁止覆盖原文件
            const string future = "{\"version\":99,\"items\":[{\"itemId\":\"carp\",\"displayName\":\"鲤鱼\",\"quality\":\"金星\",\"unitPrice\":45,\"count\":7}]}";
            File.WriteAllText(path, future);
            var store = new InventoryStore(path);
            InventoryLoadResult result = store.Load();
            Assert(result.Status == InventoryLoadStatus.VersionTooNew && result.Version == 99 && result.Items.Count == 0,
                $"版本过高应识别为 VersionTooNew 并返回空库存：{result.Status} v{result.Version}");
            Assert(!store.CanSave && !string.IsNullOrEmpty(store.SaveBlockReason), "版本过高应禁止自动保存");

            var inv = new InventoryService();
            inv.Add(new InventoryItem { ItemId = "carp", DisplayName = "鲤鱼", Quality = "银星", UnitPrice = 37, Count = 1 });
            Assert(!store.Save(inv.Items, 0, out string? versionError) && !string.IsNullOrEmpty(versionError),
                "版本过高时保存应失败并给出原因");
            Assert(File.ReadAllText(path) == future, "版本过高时原存档内容不应被覆盖");
            Assert(Directory.GetFiles(dir, "*.corrupt-*.bak").Length == 0, "版本过高不应生成损坏备份");

            // 文件被独占打开导致暂时读不到：读成空库存但禁止覆盖；解除占用后本次会话仍不写回
            const string existing = "{\"version\":1,\"items\":[{\"itemId\":\"carp\",\"displayName\":\"鲤鱼\",\"quality\":\"普通\",\"unitPrice\":30,\"count\":4}]}";
            File.WriteAllText(path, existing);
            var lockedStore = new InventoryStore(path);
            using (var lockStream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                InventoryLoadResult locked = lockedStore.Load();
                Assert(locked.Status == InventoryLoadStatus.ReadFailed && locked.Items.Count == 0,
                    $"被占用文件应识别为 ReadFailed：{locked.Status}");
                Assert(!lockedStore.CanSave, "读取失败时应禁止自动保存以保留原文件");
            }
            Assert(!lockedStore.Save(inv.Items, 0, out string? lockedError) && !string.IsNullOrEmpty(lockedError),
                "读取失败后的保存应被拒绝");
            Assert(File.ReadAllText(path) == existing, "读取失败后原存档内容不应被覆盖");
        }
        finally
        {
            DeleteTestDir(dir);
        }
    }

    private static void InventoryLoadMissingOnlyWhenAbsent()
    {
        string dir = NewTestDir();
        try
        {
            // 只有文件确实不存在（含父目录不存在）才按新游戏处理
            InventoryLoadResult missing = InventorySave.Load(Path.Combine(dir, "missing.json"));
            Assert(missing.Status == InventoryLoadStatus.Missing && missing.Items.Count == 0,
                $"文件不存在应判为 Missing：{missing.Status}");

            InventoryLoadResult noParent = InventorySave.Load(Path.Combine(dir, "no-such-dir", "inventory.json"));
            Assert(noParent.Status == InventoryLoadStatus.Missing && noParent.Items.Count == 0,
                $"父目录不存在（没有存档）应判为 Missing：{noParent.Status}");

            // 路径被同名目录占用时 File.Exists 返回 false，但读取会抛 UnauthorizedAccessException；
            // 与“目录没有读取权限”同属路径不可读，必须判为 ReadFailed 而不是 Missing，避免后续保存覆盖原数据。
            string occupied = Path.Combine(dir, "occupied.json");
            Directory.CreateDirectory(occupied);
            string sentinel = Path.Combine(occupied, "keep.txt");
            File.WriteAllText(sentinel, "旧数据");
            var store = new InventoryStore(occupied);
            InventoryLoadResult occupiedResult = store.Load();
            Assert(occupiedResult.Status == InventoryLoadStatus.ReadFailed && !string.IsNullOrEmpty(occupiedResult.Error)
                && occupiedResult.Items.Count == 0,
                $"不可读路径应判为 ReadFailed 而不是 Missing：{occupiedResult.Status} {occupiedResult.Error}");
            Assert(!store.CanSave && !string.IsNullOrEmpty(store.SaveBlockReason),
                "读取失败必须禁止本次会话覆盖原存档");

            var inv = new InventoryService();
            inv.Add(new InventoryItem { ItemId = "carp", DisplayName = "鲤鱼", Quality = ItemQuality.Normal, UnitPrice = 30, Count = 1 });
            Assert(!store.Save(inv.Items, 0, out string? saveError) && !string.IsNullOrEmpty(saveError),
                "读取失败后保存应被拒绝并给出原因");
            Assert(File.ReadAllText(sentinel) == "旧数据" && Directory.Exists(occupied),
                "读取失败后原路径内容应保持原样");
        }
        finally
        {
            DeleteTestDir(dir);
        }
    }

    private static void InventorySellAndLock()
    {
        var inv = new InventoryService();
        inv.Add(new InventoryItem
        {
            ItemId = "carp", DisplayName = "鲤鱼", Quality = ItemQuality.Normal, UnitPrice = 30, Count = 3,
        });
        inv.Add(new InventoryItem
        {
            ItemId = "chub", DisplayName = "鲢鱼", Quality = ItemQuality.Silver, UnitPrice = 62, Count = 2,
        });

        Assert(inv.Sell(ItemCategories.Fish, "carp", ItemQuality.Normal, 1, out long gained) && gained == 30,
            "卖 1 条应按该格单价结算");
        Assert(inv.Gold == 30 && inv.TotalCount == 4
            && inv.Find(ItemCategories.Fish, "carp", ItemQuality.Normal)!.Count == 2,
            "出售后金币累加、该格数量减少");

        Assert(inv.SetLocked(ItemCategories.Fish, "carp", ItemQuality.Normal, true), "应能锁定整格");
        Assert(!inv.Sell(ItemCategories.Fish, "carp", ItemQuality.Normal, 1, out long lockedOneGain) && lockedOneGain == 0,
            "锁定格不可单独出售");
        Assert(!inv.Sell(ItemCategories.Fish, "carp", ItemQuality.Normal, 2, out long lockedStackGain) && lockedStackGain == 0,
            "锁定格不可整格出售");
        Assert(inv.Gold == 30 && inv.TotalCount == 4, "锁定格出售失败不应修改库存或金币");

        Assert(inv.SetLocked(ItemCategories.Fish, "carp", ItemQuality.Normal, false), "应能解锁整格");
        Assert(inv.Sell(ItemCategories.Fish, "carp", ItemQuality.Normal, 2, out long stackGain) && stackGain == 60,
            "解锁后卖整格应结算全部数量");
        Assert(inv.Find(ItemCategories.Fish, "carp", ItemQuality.Normal) == null, "卖光后该格应移除");
        Assert(inv.Gold == 90 && inv.TotalCount == 2, "整格出售后金币与库存统计正确");
        Assert(!inv.Sell(ItemCategories.Fish, "carp", ItemQuality.Normal, 1, out long missingGain) && missingGain == 0,
            "格子不存在时出售失败");
        Assert(!inv.Sell(ItemCategories.Fish, "chub", ItemQuality.Silver, 3, out long shortGain) && shortGain == 0
            && inv.Gold == 90, "数量不足时出售失败且不加金币");
        Assert(!inv.SetLocked(ItemCategories.Fish, "carp", ItemQuality.Normal, true), "不存在的格子不可锁定");

        inv.Add(new InventoryItem
        {
            ItemId = "minnow", DisplayName = "小鱼", Quality = ItemQuality.Normal, UnitPrice = 0, Count = 1,
        });
        Assert(inv.Sell(ItemCategories.Fish, "minnow", ItemQuality.Normal, 1, out long freeGain) && freeGain == 0,
            "零单价物品出售应成功且获得 0 金币");
        Assert(inv.Find(ItemCategories.Fish, "minnow", ItemQuality.Normal) == null && inv.Gold == 90,
            "零单价物品出售后应移除格子且金币不变");
    }

    private static void InventorySellAllUnlocked()
    {
        var inv = new InventoryService();
        inv.Add(new InventoryItem
        {
            ItemId = "carp", DisplayName = "鲤鱼", Quality = ItemQuality.Normal, UnitPrice = 30, Count = 2,
        });
        inv.Add(new InventoryItem
        {
            ItemId = "carp", DisplayName = "鲤鱼", Quality = ItemQuality.Iridium, UnitPrice = 60, Count = 1, Locked = true,
        });
        inv.Add(new InventoryItem
        {
            ItemId = "chub", DisplayName = "鲢鱼", Quality = ItemQuality.Silver, UnitPrice = 62, Count = 2,
        });

        Assert(inv.SellableCount == 4 && inv.SellableValue == 30 * 2 + 62 * 2, "可卖统计只含未锁定格");
        Assert(inv.TrySellAllUnlocked(out long gained) && gained == 184 && inv.Gold == 184,
            $"一键出售应按未锁定格总价结算：{gained}");
        Assert(inv.SlotCount == 1
            && inv.Find(ItemCategories.Fish, "carp", ItemQuality.Iridium) is { Locked: true, Count: 1 },
            "锁定格应原样保留");
        Assert(inv.SellableCount == 0 && inv.TrySellAllUnlocked(out long noneGain) && noneGain == 0 && inv.Gold == 184,
            "没有可卖鱼时一键出售不再加金币");
    }

    private static void InventoryLegacySaveCompatibility()
    {
        string dir = NewTestDir();
        string path = Path.Combine(dir, "inventory.json");
        try
        {
            File.WriteAllText(path,
                "{\"version\":1,\"items\":[{\"category\":\"fish\",\"itemId\":\"carp\",\"displayName\":\"鲤鱼\","
                + "\"quality\":\"金星\",\"unitPrice\":45,\"count\":2}]}");
            InventoryLoadResult loaded = InventorySave.Load(path);
            Assert(loaded.Status == InventoryLoadStatus.Ok && loaded.Version == 1 && loaded.Gold == 0,
                $"v1 旧存档应可读取且金币为 0：{loaded.Status} gold={loaded.Gold}");
            var inv = new InventoryService();
            inv.Load(loaded.Items, loaded.Gold);
            Assert(inv.Gold == 0 && inv.SlotCount == 1 && inv.TotalCount == 2 && !inv.Items[0].Locked,
                "旧存档物品默认未锁定、金币为 0");
        }
        finally
        {
            DeleteTestDir(dir);
        }
    }

    private static void InventoryQuerySortAndFilter()
    {
        var inv = new InventoryService();
        inv.Add(new InventoryItem
        {
            ItemId = "carp", DisplayName = "鲤鱼", Quality = ItemQuality.Normal, UnitPrice = 30, Count = 5,
        });
        inv.Add(new InventoryItem
        {
            ItemId = "carp", DisplayName = "鲤鱼", Quality = ItemQuality.Iridium, UnitPrice = 60, Count = 1, Locked = true,
        });
        inv.Add(new InventoryItem
        {
            ItemId = "chub", DisplayName = "鲢鱼", Quality = ItemQuality.Silver, UnitPrice = 62, Count = 2,
        });

        string[] byPrice = InventoryQuery.Apply(inv.Items, InventorySortMode.UnitPriceDesc, InventoryFilterMode.All)
            .Select(i => $"{i.ItemId}:{i.Quality}").ToArray();
        Assert(byPrice.SequenceEqual(new[] { "chub:银星", "carp:铱星", "carp:普通" }),
            $"单价降序：{string.Join(", ", byPrice)}");

        string[] byCount = InventoryQuery.Apply(inv.Items, InventorySortMode.CountDesc, InventoryFilterMode.All)
            .Select(i => $"{i.ItemId}:{i.Quality}").ToArray();
        Assert(byCount.SequenceEqual(new[] { "carp:普通", "chub:银星", "carp:铱星" }),
            $"数量降序：{string.Join(", ", byCount)}");

        string[] byTotal = InventoryQuery.Apply(inv.Items, InventorySortMode.TotalValueDesc, InventoryFilterMode.All)
            .Select(i => $"{i.ItemId}:{i.Quality}").ToArray();
        Assert(byTotal.SequenceEqual(new[] { "carp:普通", "chub:银星", "carp:铱星" }),
            $"总价降序：{string.Join(", ", byTotal)}");

        List<InventoryItem> silver = InventoryQuery.Apply(inv.Items, InventorySortMode.Default, InventoryFilterMode.Silver);
        Assert(silver.Count == 1 && silver[0].ItemId == "chub", "品质筛选只保留对应品质");
        List<InventoryItem> unlocked = InventoryQuery.Apply(inv.Items, InventorySortMode.Default, InventoryFilterMode.Unlocked);
        Assert(unlocked.Count == 2 && unlocked.All(i => !i.Locked), "未锁定筛选排除锁定格");
        string[] defaultOrder = InventoryQuery.Apply(inv.Items, InventorySortMode.Default, InventoryFilterMode.All)
            .Select(i => $"{i.ItemId}:{i.Quality}").ToArray();
        Assert(defaultOrder.SequenceEqual(inv.Items.Select(i => $"{i.ItemId}:{i.Quality}")),
            "默认排序与库存顺序一致");
        Assert(InventoryQuery.NextSort(InventorySortMode.TotalValueDesc) == InventorySortMode.Default
            && InventoryQuery.NextFilter(InventoryFilterMode.Unlocked) == InventoryFilterMode.All,
            "排序/筛选按钮应循环回第一项");
    }

    private static void InventorySaveStrictValidation()
    {
        string dir = NewTestDir();
        string path = Path.Combine(dir, "inventory.json");
        try
        {
            foreach ((string json, string label) in new[]
            {
                ("{}", "空对象"),
                ("{\"items\":[]}", "缺少 version"),
                ("{\"version\":2,\"gold\":0}", "缺少 items"),
                ("{\"version\":2,\"gold\":0,\"items\":null}", "items 为 null"),
                ("{\"version\":2,\"items\":[]}", "v2 缺少 gold"),
                ("{\"version\":0,\"gold\":0,\"items\":[]}", "version 非法"),
                ("{\"version\":2,\"gold\":\"abc\",\"items\":[]}", "gold 类型错误"),
                ("[]", "根节点不是对象"),
            })
            {
                File.WriteAllText(path, json);
                InventoryLoadResult result = InventorySave.Load(path);
                Assert(result.Status == InventoryLoadStatus.Corrupt && result.Items.Count == 0 && !string.IsNullOrEmpty(result.Error),
                    $"{label} 应判为 Corrupt：{result.Status} {result.Error}");
                Assert(result.NeedsBackup, $"{label} 应要求覆盖前备份");
            }

            // v1 可以没有 gold；v2 字段齐全的空库存应正常读取
            File.WriteAllText(path, "{\"version\":1,\"items\":[]}");
            InventoryLoadResult v1 = InventorySave.Load(path);
            Assert(v1.Status == InventoryLoadStatus.Ok && v1.Gold == 0 && v1.Items.Count == 0 && v1.Version == 1,
                $"v1 空库存应正常读取：{v1.Status}");
            File.WriteAllText(path, "{\"version\":2,\"gold\":0,\"items\":[]}");
            InventoryLoadResult v2 = InventorySave.Load(path);
            Assert(v2.Status == InventoryLoadStatus.Ok && v2.Gold == 0 && v2.Items.Count == 0,
                $"v2 空库存应正常读取：{v2.Status}");

            // 字段名大小写不敏感（与旧反序列化行为兼容）
            File.WriteAllText(path, "{\"Version\":2,\"Gold\":5,\"Items\":[]}");
            InventoryLoadResult caseInsensitive = InventorySave.Load(path);
            Assert(caseInsensitive.Status == InventoryLoadStatus.Ok && caseInsensitive.Gold == 5,
                $"字段名大小写应兼容：{caseInsensitive.Status}");
        }
        finally
        {
            DeleteTestDir(dir);
        }
    }

    private static void InventorySaveRecoveryBacksUp()
    {
        string dir = NewTestDir();
        string path = Path.Combine(dir, "inventory.json");
        try
        {
            string original =
                "{\"version\":2,\"gold\":-5,\"items\":[" +
                "{\"category\":\"fish\",\"itemId\":\"carp\",\"displayName\":\"鲤鱼\",\"quality\":\"普通\",\"unitPrice\":30,\"count\":2}," +
                "{\"category\":\"fish\",\"itemId\":\"carp\",\"displayName\":\"鲤鱼\",\"quality\":\"普通\",\"unitPrice\":30,\"count\":3}," +
                "{\"itemId\":\"\",\"quality\":\"普通\",\"unitPrice\":10,\"count\":1}," +
                "{\"itemId\":\"chub\",\"quality\":\"普通\",\"unitPrice\":50,\"count\":0}," +
                "{\"itemId\":\"over\",\"quality\":\"普通\",\"unitPrice\":50,\"count\":" + (InventoryLimits.MaxStackCount + 1) + "}," +
                "null]}";
            File.WriteAllText(path, original);
            var store = new InventoryStore(path);
            InventoryLoadResult result = store.Load();
            Assert(result.Status == InventoryLoadStatus.Recovered && result.NeedsBackup,
                $"异常条目存档应判为 Recovered：{result.Status}");
            Assert(result.DroppedItemCount == 4,
                $"应丢弃空 Id、数量 0、超上限数量与 null 共 4 条：{result.DroppedItemCount}");
            Assert(result.GoldAdjusted && result.Gold == 0 && result.Error != null, "负金币应夹取为 0 并标记异常");
            Assert(result.Items.Count == 1 && result.Items[0].Count == 5, "有效重复格应合并保留");
            Assert(store.CanSave && store.BackupPath != null && File.Exists(store.BackupPath),
                "异常存档应先备份原文件再允许保存");
            Assert(store.BackupPath!.Contains(".recovered-") && File.ReadAllText(store.BackupPath) == original,
                "恢复备份应为原文件副本且文件名带 recovered 标记");
            Assert(File.Exists(path) && File.ReadAllText(path) == original, "备份阶段不应改动原存档");

            // 超上限金币读档时夹取并备份
            string hugeGold = "{\"version\":2,\"gold\":2147483647,\"items\":[]}";
            File.WriteAllText(path, hugeGold);
            InventoryLoadResult goldResult = store.Load();
            Assert(goldResult.Status == InventoryLoadStatus.Recovered
                && goldResult.Gold == InventoryLimits.MaxGold && goldResult.GoldAdjusted,
                $"超上限金币应夹取到 MaxGold：{goldResult.Status} gold={goldResult.Gold}");
            Assert(store.BackupPath != null && File.ReadAllText(store.BackupPath) == hugeGold, "金币越界同样应备份原文件");

            // 结构损坏（{}）也要备份原文件后才允许从空鱼篓保存
            string emptyObject = "{}";
            File.WriteAllText(path, emptyObject);
            var corruptStore = new InventoryStore(path);
            InventoryLoadResult corrupt = corruptStore.Load();
            Assert(corrupt.Status == InventoryLoadStatus.Corrupt && corruptStore.CanSave
                && corruptStore.BackupPath != null && File.ReadAllText(corruptStore.BackupPath) == emptyObject,
                "空对象存档应判为 Corrupt 并备份原文件");

            // 重复条目合并后超过堆叠上限：丢弃越界条目并标记恢复
            string overflowMerge = "{\"version\":2,\"gold\":0,\"items\":[" +
                "{\"itemId\":\"carp\",\"quality\":\"普通\",\"unitPrice\":30,\"count\":600000}," +
                "{\"itemId\":\"carp\",\"quality\":\"普通\",\"unitPrice\":30,\"count\":500000}]}";
            File.WriteAllText(path, overflowMerge);
            InventoryLoadResult mergeResult = InventorySave.Load(path);
            Assert(mergeResult.Status == InventoryLoadStatus.Recovered && mergeResult.DroppedItemCount == 1
                && mergeResult.Items.Count == 1 && mergeResult.Items[0].Count == 600000,
                $"合并超上限应丢弃越界条目：{mergeResult.Status} dropped={mergeResult.DroppedItemCount}");
        }
        finally
        {
            DeleteTestDir(dir);
        }
    }

    private static void InventoryOverflowGuards()
    {
        // 金币接近上限时出售失败且保持原状态
        var inv = new InventoryService();
        inv.Load(new[]
        {
            new InventoryItem { ItemId = "carp", DisplayName = "鲤鱼", Quality = ItemQuality.Normal, UnitPrice = 30, Count = 2 },
        }, InventoryLimits.MaxGold - 10);
        Assert(!inv.Sell(ItemCategories.Fish, "carp", ItemQuality.Normal, 1, out long gained) && gained == 0
            && inv.Gold == InventoryLimits.MaxGold - 10
            && inv.Find(ItemCategories.Fish, "carp", ItemQuality.Normal) is { Count: 2 },
            "金币不足 30 时出售应失败且不扣鱼、不加金币");

        // 正好达到上限可成功，之后不能再卖
        var exact = new InventoryService();
        exact.Load(new[]
        {
            new InventoryItem { ItemId = "carp", DisplayName = "鲤鱼", Quality = ItemQuality.Normal, UnitPrice = 30, Count = 2 },
        }, InventoryLimits.MaxGold - 30);
        Assert(exact.Sell(ItemCategories.Fish, "carp", ItemQuality.Normal, 1, out long exactGain)
            && exactGain == 30 && exact.Gold == InventoryLimits.MaxGold,
            "出售后恰好达到金币上限应成功");
        Assert(!exact.Sell(ItemCategories.Fish, "carp", ItemQuality.Normal, 1, out long overGain) && overGain == 0
            && exact.Gold == InventoryLimits.MaxGold
            && exact.Find(ItemCategories.Fish, "carp", ItemQuality.Normal) is { Count: 1 },
            "达到上限后再出售应失败并保留剩余鱼");

        // 单价×数量用 long 计算，不会溢出成负数
        var huge = new InventoryService();
        huge.Load(new[]
        {
            new InventoryItem
            {
                ItemId = "whale", DisplayName = "巨鱼", Quality = ItemQuality.Normal,
                UnitPrice = InventoryLimits.MaxUnitPrice, Count = InventoryLimits.MaxStackCount,
            },
        });
        InventoryItem whale = huge.Items[0];
        Assert(whale.TotalValue == (long)InventoryLimits.MaxUnitPrice * InventoryLimits.MaxStackCount
            && whale.TotalValue > int.MaxValue,
            $"单格总价应使用 long 且保持正数：{whale.TotalValue}");
        Assert(!huge.Sell(ItemCategories.Fish, "whale", ItemQuality.Normal, InventoryLimits.MaxStackCount, out long hugeGain)
            && hugeGain == 0 && huge.Gold == 0
            && huge.Find(ItemCategories.Fish, "whale", ItemQuality.Normal) is { Count: InventoryLimits.MaxStackCount },
            "超出金币上限的大额出售应失败且不修改库存");

        // 堆叠超过上限：Add 抛异常且不修改原状态
        var stackInv = new InventoryService();
        stackInv.Add(new InventoryItem
        {
            ItemId = "carp", Quality = ItemQuality.Normal, UnitPrice = 30, Count = InventoryLimits.MaxStackCount,
        });
        bool mergeThrew = false;
        try
        {
            stackInv.Add(new InventoryItem
            {
                ItemId = "carp", Quality = ItemQuality.Normal, UnitPrice = 30, Count = 1,
            });
        }
        catch (InvalidOperationException)
        {
            mergeThrew = true;
        }
        Assert(mergeThrew && stackInv.SlotCount == 1 && stackInv.Items[0].Count == InventoryLimits.MaxStackCount,
            "合并后超过堆叠上限应抛异常并保留原数量");
        bool argThrew = false;
        try
        {
            stackInv.Add(new InventoryItem
            {
                ItemId = "chub", Quality = ItemQuality.Normal, UnitPrice = 30, Count = InventoryLimits.MaxStackCount + 1,
            });
        }
        catch (ArgumentException)
        {
            argThrew = true;
        }
        Assert(argThrew && stackInv.SlotCount == 1, "单条数量超过上限应被拒绝且不新增格子");

        // 一键出售超过金币上限：整次失败并保留全部未锁定格
        var sellAll = new InventoryService();
        sellAll.Load(new[]
        {
            new InventoryItem { ItemId = "carp", Quality = ItemQuality.Normal, UnitPrice = 30, Count = 1 },
            new InventoryItem { ItemId = "carp", Quality = ItemQuality.Iridium, UnitPrice = 60, Count = 1, Locked = true },
        }, InventoryLimits.MaxGold - 10);
        Assert(!sellAll.TrySellAllUnlocked(out long allGain) && allGain == 0
            && sellAll.Gold == InventoryLimits.MaxGold - 10 && sellAll.SlotCount == 2 && sellAll.SellableCount == 1,
            "一键出售超过金币上限应整次失败并保留库存与金币");

        // 存档写入同样拒绝越界金币/数量，且不覆盖原文件
        string dir = NewTestDir();
        string path = Path.Combine(dir, "inventory.json");
        try
        {
            Assert(InventorySave.Save(path, Array.Empty<InventoryItem>(), 0, out _), "正常空存档应能写入");
            string before = File.ReadAllText(path);
            Assert(!InventorySave.Save(path, Array.Empty<InventoryItem>(), InventoryLimits.MaxGold + 1, out string? goldError)
                && !string.IsNullOrEmpty(goldError), "超过上限的金币不应写入存档");
            Assert(!InventorySave.Save(path, Array.Empty<InventoryItem>(), -1, out string? negError)
                && !string.IsNullOrEmpty(negError), "负金币不应写入存档");
            Assert(!InventorySave.Save(path, new[]
            {
                new InventoryItem
                {
                    ItemId = "carp", Quality = ItemQuality.Normal, UnitPrice = 30, Count = InventoryLimits.MaxStackCount + 1,
                },
            }, 0, out string? countError) && !string.IsNullOrEmpty(countError), "数量越界的物品不应写入存档");
            Assert(File.ReadAllText(path) == before, "校验失败不应覆盖原存档");
        }
        finally
        {
            DeleteTestDir(dir);
        }
    }

    private static void InventorySaveSessionRetries()
    {
        string dir = NewTestDir();
        string path = Path.Combine(dir, "inventory.json");
        try
        {
            // 新档路径先完成读取（Missing 才允许保存），再把目标路径占成同名目录，让 Save 的 File.Move 失败，模拟写盘失败
            var store = new InventoryStore(path);
            InventoryLoadResult load = store.Load();
            Assert(load.Status == InventoryLoadStatus.Missing && store.CanSave, "没有存档时应返回 Missing 并允许尝试保存");
            Directory.CreateDirectory(path);

            var session = new InventorySaveSession(store);
            var items = new List<InventoryItem>
            {
                new() { ItemId = "carp", DisplayName = "鲤鱼", Quality = ItemQuality.Normal, UnitPrice = 30, Count = 2 },
            };
            Assert(!session.Save(items, 0, "入库") && session.HasPendingSave && !session.IsBlocked,
                "写盘失败应进入待保存状态而非静默忽略");
            Assert(!string.IsNullOrEmpty(session.LastError) && session.LastAction == "入库",
                "应记录最近失败原因与动作");
            Assert(Math.Abs(session.RetryTimer - InventorySaveSession.InitialRetryDelaySeconds) < 1e-6,
                $"首次失败后应安排 2 秒后重试：{session.RetryTimer}");

            Assert(session.Tick(1f, items, 0) == SaveRetryResult.Waiting && session.HasPendingSave,
                "未到重试时间应保持待保存状态");
            Assert(session.Tick(1.1f, items, 0) == SaveRetryResult.Failed && session.HasPendingSave,
                "到点补存仍失败应保持待保存状态");
            Assert(Math.Abs(session.RetryTimer - 4f) < 1e-6 && Math.Abs(session.NextRetryDelay - 8f) < 1e-6,
                $"重试间隔应退避到 4 秒、下次 8 秒：timer={session.RetryTimer} next={session.NextRetryDelay}");

            // 移除占位目录后，下次补存应成功并清除待保存状态
            Directory.Delete(path);
            Assert(session.Tick(4.1f, items, 0) == SaveRetryResult.Succeeded && !session.HasPendingSave,
                "障碍解除后补存应成功并清除待保存状态");
            Assert(session.RetryTimer == 0f && session.LastError == null
                && Math.Abs(session.NextRetryDelay - InventorySaveSession.InitialRetryDelaySeconds) < 1e-6,
                "补存成功后应重置重试节奏");
            InventoryLoadResult reloaded = InventorySave.Load(path);
            Assert(reloaded.Status == InventoryLoadStatus.Ok && reloaded.Items.Count == 1 && reloaded.Items[0].Count == 2,
                "补存写入的存档应可正常读回");

            // 被守卫禁止写入的会话：保存一直失败且不改动原文件
            string blockedPath = Path.Combine(dir, "future.json");
            const string future = "{\"version\":99,\"gold\":0,\"items\":[]}";
            File.WriteAllText(blockedPath, future);
            var blockedStore = new InventoryStore(blockedPath);
            blockedStore.Load();
            var blockedSession = new InventorySaveSession(blockedStore);
            Assert(blockedSession.IsBlocked && !string.IsNullOrEmpty(blockedSession.BlockReason),
                "版本过高会话应标记为禁止写入");
            Assert(!blockedSession.Save(items, 0, "入库") && blockedSession.HasPendingSave
                && blockedSession.LastError == blockedStore.SaveBlockReason,
                "禁止写入时保存应失败并记录守卫原因");
            Assert(blockedSession.Tick(100f, items, 0) == SaveRetryResult.Failed && blockedSession.HasPendingSave,
                "禁止写入时重试仍应失败并保持待保存状态");
            Assert(File.ReadAllText(blockedPath) == future, "禁止写入的会话不应改动原存档");
        }
        finally
        {
            DeleteTestDir(dir);
        }
    }

    private static void SingleInstanceBlocksSecondInstance()
    {
        string name = "FinTale.Tests." + Guid.NewGuid().ToString("N");
        var first = new SingleInstanceGuard(name);
        try
        {
            Assert(first.IsPrimary, "首个实例应获取互斥锁");

            bool secondPrimary = true;
            Exception? threadError = null;
            var thread = new Thread(() =>
            {
                try
                {
                    using var second = new SingleInstanceGuard(name);
                    secondPrimary = second.IsPrimary;
                }
                catch (Exception ex)
                {
                    threadError = ex;
                }
            });
            thread.Start();
            Assert(thread.Join(TimeSpan.FromSeconds(5)), "第二实例检测线程应正常结束");
            Assert(threadError == null, $"第二实例检测不应抛异常：{threadError}");
            Assert(!secondPrimary, "第二个实例不应获取到互斥锁");
        }
        finally
        {
            first.Dispose();
        }

        using var afterRelease = new SingleInstanceGuard(name);
        Assert(afterRelease.IsPrimary, "前一个实例退出后应能重新获取互斥锁");
    }

    // ---------- 基础设施 ----------

    private static string NewTestDir()
    {
        string dir = Path.Combine(Path.GetTempPath(), "FinTaleTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static void DeleteTestDir(string dir)
    {
        if (Directory.Exists(dir))
            Directory.Delete(dir, true);
    }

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
