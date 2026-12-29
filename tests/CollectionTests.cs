using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FinTale.Collection;
using FinTale.Fishing;
using FinTale.Inventory;
using FinTale.Gameplay;

namespace FinTale.Tests;

/// <summary>第三步：河流图鉴纪录、解锁资格、旧档迁移、存档 v3 与鱼获长度。</summary>
internal static partial class Program
{
    private static FishCatalog MakeThreeSceneCatalog()
    {
        FishSpecies a = MakeFish("a");
        FishSpecies b = MakeFish("b");
        FishSpecies c = MakeFish("c");
        FishSpecies d = MakeFish("d");
        var river = new SceneCatalog
        {
            Id = "river", DisplayName = "河流",
            Slots = new[] { new SceneSlot("a", FishZone.Near, 1), new SceneSlot("b", FishZone.Near, 1) },
        };
        var ocean = new SceneCatalog
        {
            Id = "ocean", DisplayName = "海洋", PrerequisiteScene = "river",
            Slots = new[] { new SceneSlot("c", FishZone.Far, 1) },
        };
        var underground = new SceneCatalog
        {
            Id = "underground", DisplayName = "地下河", PrerequisiteScene = "ocean",
            Slots = new[] { new SceneSlot("d", FishZone.Middle, 1) },
        };
        return new FishCatalog(new[] { a, b, c, d }, new[] { river, ocean, underground });
    }

    private static void CatchLengthUsesSizeRangeAndIndependentRng()
    {
        static FishCatch CatchWithSeed(int seed)
        {
            var cfg = FastConfig();
            cfg.SizeMinCm = 30;
            cfg.SizeMaxCm = 40;
            cfg.QualityRule = QualityRules.Rod;
            var s = new FishingSession(cfg, seed);
            ReachBite(s);
            s.Hook();
            StepUntil(s, () => s.Phase != FishingPhase.Fighting, () => Track(s), 60);
            Assert(s.IsSuccess && s.Catch != null, "测试鱼应成功上鱼");
            return s.Catch!;
        }

        FishCatch first = CatchWithSeed(42);
        Assert(first.LengthCm >= 30 && first.LengthCm <= 40, $"有尺寸鱼获长度应在 30–40cm：{first.LengthCm}");
        FishCatch again = CatchWithSeed(42);
        Assert(again.LengthCm == first.LengthCm && again.Quality == first.Quality && again.Price == first.Price,
            "同种子应复现相同品质、价格与长度");

        bool varied = false;
        for (int seed = 1; seed <= 20 && !varied; seed++)
            varied = CatchWithSeed(seed).LengthCm != first.LengthCm;
        Assert(varied, "不同种子的长度应能变化（独立随机）");

        FishConfig direct = DifficultyPresets.BuildConfig(MakeDirectFish("green_algae", 15));
        direct.WaitMinSeconds = 0.5;
        direct.WaitMaxSeconds = 0.5;
        direct.BiteWindowSeconds = 1.0;
        var directSession = new FishingSession(direct, 3);
        ReachBite(directSession);
        Assert(directSession.Hook() && directSession.IsSuccess && directSession.Catch?.LengthCm == 0,
            "直收类无尺寸，长度应为 0");
    }

    /// <summary>换场不重建鱼池，验证本地抽鱼和保底在往返后仍独立。</summary>
    private static void SceneSwitchPreservesProgress()
    {
        FishCatalog catalog = MakeThreeSceneCatalog();
        var book = new CompendiumService(catalog);
        var configs = catalog.Species.ToDictionary(fish => fish.Id, fish => DifficultyPresets.BuildConfig(fish));
        var pool = new FishCatchPool(catalog, configs, "river", 72);
        Assert(!book.TrySetLastScene("ocean") && book.LastScene == "river", "未解锁不能换场");
        pool.RestoreDuplicateCount("river", FishZone.Near, 3);
        book.RecordCatch("river", "a", "普通", 20);
        book.RecordCatch("river", "b", "普通", 20);
        foreach (var (id, power, fish) in new[] { ("ocean", 0.9, "c"), ("underground", 0.5, "d") })
        {
            Assert(book.TrySetLastScene(id), $"应能进入{id}");
            pool.SwitchScene(id);
            var cast = CastSnapshot.Capture(pool.SceneId, power, FishingRules.ToTimelineMinute(12, 0), FishingWeather.Sunny);
            Assert(pool.Draw(cast).Fish?.Id == fish, $"应抽到{id}当地鱼种");
            book.RecordCatch(id, fish, "普通", 20);
        }
        var restored = new CompendiumService(catalog);
        restored.LoadFrom(book.ExportSave());
        Assert(restored.LastScene == "underground", "重启应恢复地下河");
        pool.SwitchScene("river");
        Assert(pool.DuplicateCount(pool.SceneId, FishZone.Near) == 3, "换场不能清空河流保底");
    }

    private static void CompendiumRecordsAndUnlock()
    {
        FishCatalog catalog = MakeThreeSceneCatalog();
        var service = new CompendiumService(catalog);
        Assert(service.IsUnlocked("river") && !service.IsUnlocked("ocean") && !service.IsUnlocked("underground"),
            "初始只应开放河流");
        Assert(service.LastScene == "river", "首次进入河流");
        SceneProgress empty = service.GetProgress("river");
        Assert(empty.Discovered == 0 && empty.Total == 2 && !empty.Completed, "河流初始进度应为 0/2");

        CompendiumUpdate u1 = service.RecordCatch("river", "a", "普通", 30);
        Assert(u1.NewDiscovery && !u1.NewRecord && u1.Count == 1 && u1.MaxLengthCm == 30
            && u1.BestQuality == "普通" && !u1.SceneCompleted && u1.NewlyUnlockedScenes.Count == 0,
            "首次发现应新建未读纪录且不触发解锁");
        CompendiumRecordData? record = service.GetRecord("river", "a");
        Assert(record is { Count: 1, MaxLengthCm: 30, BestQuality: "普通", Read: false }, "纪录应保存数量/长度/品质/未读");
        Assert(service.MarkRead("river", "a") && service.GetRecord("river", "a")!.Read
            && !service.MarkRead("river", "a"), "标记已读只应生效一次");

        CompendiumUpdate u2 = service.RecordCatch("river", "a", "银星", 45);
        Assert(!u2.NewDiscovery && u2.NewRecord && u2.Count == 2 && u2.MaxLengthCm == 45 && u2.BestQuality == "银星",
            "重复钓获应累加数量并刷新最大长度与最高品质");
        CompendiumUpdate u3 = service.RecordCatch("river", "a", "普通", 20);
        Assert(!u3.NewDiscovery && !u3.NewRecord && u3.Count == 3 && u3.MaxLengthCm == 45 && u3.BestQuality == "银星",
            "较短长度或较低品质不应刷新纪录");

        CompendiumUpdate u4 = service.RecordCatch("river", "b", "金星", 10);
        Assert(u4.NewDiscovery && u4.SceneCompleted && service.IsUnlocked("ocean") && !service.IsUnlocked("underground")
            && u4.NewlyUnlockedScenes.SequenceEqual(new[] { "ocean" }), "集齐河流应仅解锁海洋资格一次");

        CompendiumUpdate u5 = service.RecordCatch("ocean", "c", "普通", 12);
        Assert(u5.NewlyUnlockedScenes.SequenceEqual(new[] { "underground" }) && service.IsUnlocked("underground"),
            "集齐海洋应解锁地下河");

        CompendiumUpdate u6 = service.RecordCatch("river", "a", "银星", 45);
        Assert(u6.NewlyUnlockedScenes.Count == 0 && !u6.NewDiscovery && !u6.NewRecord
            && service.GetProgress("river").Discovered == 2, "已解锁场景不会重复累计或触发解锁");

        service.SetDuplicateCount("river", FishZone.Near, 4);
        Assert(service.GetDuplicateCount("river", FishZone.Near) == 4, "应保存分区重复计数");
        service.SetDuplicateCount("river", FishZone.Near, 99);
        Assert(service.GetDuplicateCount("river", FishZone.Near) == FishingRules.DuplicateLimit,
            "分区重复计数应夹取到 4");
        service.SetDuplicateCount("river", FishZone.Near, 0);
        Assert(service.GetDuplicateCount("river", FishZone.Near) == 0, "0 应清除重复计数");

        Assert(service.TrySetLastScene("ocean") && service.LastScene == "ocean", "已解锁场景可记为上次场景");
        Assert(!service.TrySetLastScene("missing"), "不存在的场景不能记为上次场景");

        Throws<InvalidOperationException>(() => service.RecordCatch("river", "c", "普通", 10), "鱼种不属于该场景图鉴应报错");
        Throws<KeyNotFoundException>(() => service.RecordCatch("missing", "a", "普通", 10), "未知场景应报错");
        Throws<ArgumentOutOfRangeException>(() => service.RecordCatch("river", "a", "普通", -1), "负长度应报错");
    }

    /// <summary>场景集齐、全铱星收集（直收类不参与）、三场景总进度与首次达成标记。</summary>
    private static void CompendiumOverallProgress()
    {
        FishSpecies a = MakeFish("a");
        FishSpecies b = MakeFish("b");
        FishSpecies algae = MakeDirectFish("algae", 15);
        FishSpecies c = MakeFish("c");
        FishSpecies d = MakeFish("d");
        var river = new SceneCatalog
        {
            Id = "river", DisplayName = "河流",
            Slots = new[]
            {
                new SceneSlot("a", FishZone.Near, 1),
                new SceneSlot("b", FishZone.Near, 1),
                new SceneSlot("algae", FishZone.Near, 1),
            },
        };
        var ocean = new SceneCatalog
        {
            Id = "ocean", DisplayName = "海洋", PrerequisiteScene = "river",
            Slots = new[] { new SceneSlot("c", FishZone.Far, 1) },
        };
        var underground = new SceneCatalog
        {
            Id = "underground", DisplayName = "地下河", PrerequisiteScene = "ocean",
            Slots = new[] { new SceneSlot("d", FishZone.Middle, 1) },
        };
        var catalog = new FishCatalog(new[] { a, b, algae, c, d }, new[] { river, ocean, underground });
        var service = new CompendiumService(catalog);

        SceneProgress empty = service.GetProgress("river");
        Assert(empty.Discovered == 0 && empty.Total == 3 && !empty.Completed
            && empty.IridiumCount == 0 && empty.IridiumTotal == 2 && !empty.IridiumCompleted,
            "河流初始铱星目标应排除直收物（2 格）");
        CollectionProgress start = service.GetOverallProgress();
        Assert(start.Discovered == 0 && start.Total == 5 && start.IridiumCount == 0 && start.IridiumTotal == 4
            && !start.AllCompleted,
            "初始总进度应为 0/5、全铱星 0/4");

        CompendiumUpdate u1 = service.RecordCatch("river", "a", "铱星", 30);
        Assert(u1.NewDiscovery && !u1.SceneCompleted && !u1.NewIridiumCompletion && !u1.AllScenesCompleted
            && service.GetProgress("river").IridiumCount == 1, "首条铱星只推进铱星进度");

        CompendiumUpdate u2 = service.RecordCatch("river", "algae", "铱星", 0);
        Assert(u2.NewDiscovery && !u2.NewIridiumCompletion
            && service.GetProgress("river") is { IridiumCount: 1, IridiumTotal: 2, Discovered: 2, Completed: false },
            "直收物即使传入铱星也不计入全铱星目标");

        CompendiumUpdate u3 = service.RecordCatch("river", "b", "普通", 20);
        Assert(u3.NewDiscovery && u3.SceneCompleted && !u3.NewIridiumCompletion
            && u3.NewlyUnlockedScenes.SequenceEqual(new[] { "ocean" })
            && service.GetProgress("river") is { Completed: true, IridiumCount: 1, IridiumCompleted: false },
            "集齐河流即可解锁海洋，无需全铱星");

        CompendiumUpdate u4 = service.RecordCatch("river", "b", "铱星", 25);
        Assert(!u4.NewDiscovery && u4.NewRecord && u4.NewlyUnlockedScenes.Count == 0 && u4.NewIridiumCompletion,
            "最后一条可铱星鱼升到铱星应首次达成全铱星");
        Assert(service.GetProgress("river") is { IridiumCompleted: true, IridiumCount: 2 }, "河流全铱星进度应满格");

        CompendiumUpdate u5 = service.RecordCatch("river", "b", "铱星", 25);
        Assert(!u5.NewDiscovery && !u5.NewRecord && u5.NewlyUnlockedScenes.Count == 0 && !u5.NewIridiumCompletion,
            "不应重复解锁或触发全铱星");

        CollectionProgress mid = service.GetOverallProgress();
        Assert(mid.Discovered == 3 && mid.Total == 5 && mid.IridiumCount == 2 && mid.IridiumTotal == 4
            && !mid.AllCompleted,
            $"三场景总进度应累计（3/5、铱星 2/4）：{mid}");

        CompendiumUpdate u6 = service.RecordCatch("ocean", "c", "普通", 15);
        Assert(u6.NewDiscovery && u6.SceneCompleted && !u6.AllScenesCompleted
            && u6.NewlyUnlockedScenes.SequenceEqual(new[] { "underground" }),
            "集齐海洋解锁地下河");
        CompendiumUpdate u7 = service.RecordCatch("underground", "d", "普通", 15);
        Assert(u7.NewDiscovery && u7.SceneCompleted && u7.AllScenesCompleted && u7.NewlyUnlockedScenes.Count == 0,
            "集齐地下河应提示三场景图鉴完成且无新场景解锁");
        CollectionProgress done = service.GetOverallProgress();
        Assert(done.AllCompleted && done.Discovered == 5 && done.Total == 5 && done.IridiumCount == 2 && done.IridiumTotal == 4,
            $"三场景集齐后总进度应为 5/5、铱星 2/4：{done}");

        CompendiumUpdate u8 = service.RecordCatch("underground", "d", "铱星", 15);
        Assert(u8.NewIridiumCompletion && !u8.AllScenesCompleted, "集齐全部场景后继续提升铱星仍可达成全铱星");
        Assert(service.GetOverallProgress() is { IridiumCount: 3, IridiumTotal: 4 },
            "总进度应反映新增铱星");

        var restored = new CompendiumService(catalog);
        Assert(restored.LoadFrom(service.ExportSave()) == 0, "图鉴存档往返不应忽略条目");
        Assert(restored.GetProgress("river") is { Completed: true, IridiumCompleted: true, IridiumCount: 2 }
            && restored.GetProgress("underground") is { IridiumCompleted: true }
            && restored.GetOverallProgress() is { AllCompleted: true, IridiumCount: 3, IridiumTotal: 4 },
            "图鉴与全铱星进度应能从存档恢复");
        Assert(!restored.RecordCatch("river", "b", "铱星", 25).NewIridiumCompletion,
            "读档后不应再次触发已完成的全铱星提示");
        var last = restored.RecordCatch("ocean", "c", "铱星", 15);
        Assert(last.NewIridiumCompletion && !last.AllScenesCompleted && last.NewlyUnlockedScenes.Count == 0
            && restored.GetOverallProgress() is { AllCompleted: true, IridiumCount: 4, IridiumTotal: 4 },
            "最后一条铱星只完成铱星目标，不重复触发图鉴集齐或解锁");
    }

    private static void CompendiumSaveLoadAndMigration()
    {
        FishCatalog catalog = MakeThreeSceneCatalog();
        var service = new CompendiumService(catalog);
        service.RecordCatch("river", "a", "普通", 20);
        service.RecordCatch("river", "a", "银星", 45);
        service.RecordCatch("river", "b", "金星", 15);
        service.MarkRead("river", "a");
        service.SetDuplicateCount("river", FishZone.Near, 3);
        service.TrySetLastScene("river");

        CompendiumSaveData saved = service.ExportSave();
        var restored = new CompendiumService(catalog);
        int skipped = restored.LoadFrom(saved);
        Assert(skipped == 0, $"正常图鉴存档不应忽略条目：{skipped}");
        Assert(restored.GetRecord("river", "a") is { Count: 2, MaxLengthCm: 45, BestQuality: "银星", Read: true },
            "读档应还原纪录数量、最大长度、最高品质与已读");
        Assert(restored.GetRecord("river", "b") is { Count: 1, BestQuality: "金星" }, "读档应还原其他图鉴格");
        Assert(restored.GetDuplicateCount("river", FishZone.Near) == 3, "读档应还原分区重复计数");
        Assert(restored.IsUnlocked("river") && restored.IsUnlocked("ocean") && !restored.IsUnlocked("underground")
            && restored.LastScene == "river", "读档应还原解锁场景与上次场景");

        var raw = new CompendiumSaveData
        {
            Records = new List<CompendiumRecordData>
            {
                new() { SceneId = "river", FishId = "a", Count = 2, MaxLengthCm = 30, BestQuality = "普通", Read = false },
                new() { SceneId = "river", FishId = "b", Count = 1, MaxLengthCm = 10, BestQuality = "金星", Read = true },
                new() { SceneId = "river", FishId = "unknown", Count = 1, BestQuality = "普通" },
                new() { SceneId = "river", FishId = "a", Count = 0, BestQuality = "普通" },
                null!,
            },
            Duplicates = new List<CompendiumDuplicateData>
            {
                new() { SceneId = "river", Zone = "near", Count = 4 },
                new() { SceneId = "river", Zone = "bogus", Count = 2 },
            },
            UnlockedScenes = new List<string> { "river", "ocean" },
            LastScene = "ocean",
        };
        var second = new CompendiumService(catalog);
        int skipped2 = second.LoadFrom(raw);
        Assert(skipped2 == 4, $"应忽略未知鱼种、数量 0、空纪录、非法分区共 4 项：{skipped2}");
        Assert(second.GetProgress("river").Discovered == 2 && second.IsUnlocked("ocean") && second.LastScene == "ocean",
            "有效条目与解锁/上次场景应保留");
        Assert(second.GetDuplicateCount("river", FishZone.Near) == 4, "有效保底计数应保留");

        int countBefore = second.GetRecord("river", "a")!.Count;
        second.LoadFrom(second.ExportSave());
        Assert(second.GetRecord("river", "a")!.Count == countBefore && second.GetProgress("river").Discovered == 2,
            "重复读档不应累计纪录或重复计数");

        var missingUnlock = new CompendiumSaveData
        {
            Records = new List<CompendiumRecordData>
            {
                new() { SceneId = "river", FishId = "a", Count = 1, MaxLengthCm = 10, BestQuality = "普通", Read = true },
                new() { SceneId = "river", FishId = "b", Count = 1, MaxLengthCm = 10, BestQuality = "普通", Read = true },
            },
            Duplicates = new List<CompendiumDuplicateData>(),
            UnlockedScenes = new List<string> { "river" },
            LastScene = "river",
        };
        var third = new CompendiumService(catalog);
        third.LoadFrom(missingUnlock);
        Assert(third.IsUnlocked("ocean") && !third.IsUnlocked("underground"), "读档应补齐遗漏的解锁资格");

        var invItems = new List<InventoryItem>
        {
            new() { ItemId = "a", Quality = ItemQuality.Normal, Count = 2, UnitPrice = 30 },
            new() { ItemId = "a", Quality = ItemQuality.Silver, Count = 1, UnitPrice = 37 },
            new() { ItemId = "b", Quality = ItemQuality.Gold, Count = 2, UnitPrice = 45 },
            new() { ItemId = "c", Quality = ItemQuality.Normal, Count = 5, UnitPrice = 50 },
            new() { ItemId = "unknown", Quality = ItemQuality.Normal, Count = 1, UnitPrice = 1 },
        };
        var migrated = new CompendiumService(catalog);
        int migratedCount = migrated.MigrateFromLegacyInventory(invItems);
        Assert(migratedCount == 2, $"旧档迁移应只补录河流的 2 种鱼：{migratedCount}");
        Assert(migrated.GetRecord("river", "a") is { Count: 3, MaxLengthCm: 0, BestQuality: "银星", Read: true },
            "迁移应按鱼种合并数量、取最高品质、长度待测量并已读");
        Assert(migrated.GetRecord("river", "b") is { Count: 2, BestQuality: "金星" }, "迁移应补录另一河流鱼种");
        Assert(!migrated.IsDiscovered("ocean", "c") && !migrated.IsDiscovered("river", "c"),
            "其他场景的鱼不应补录到河流图鉴");
        Assert(migrated.IsUnlocked("ocean") && migrated.LastScene == "river", "迁移补录后应检查解锁资格并首次进入河流");

        var reloaded = new CompendiumService(catalog);
        reloaded.LoadFrom(migrated.ExportSave());
        Assert(reloaded.GetRecord("river", "a")!.Count == 3 && reloaded.GetProgress("river").Discovered == 2,
            "迁移结果写入 v3 再读回不应重复累计");

        var emptyMigrated = new CompendiumService(catalog);
        Assert(emptyMigrated.MigrateFromLegacyInventory(Array.Empty<InventoryItem>()) == 0
            && emptyMigrated.LastScene == "river" && !emptyMigrated.IsUnlocked("ocean"),
            "无鱼篓历史时迁移应得到空河流图鉴并首次进入河流");
    }

    /// <summary>上次场景必须是已解锁场景；记录补齐解锁后按补齐结果判定。</summary>
    private static void CompendiumLastSceneRequiresUnlock()
    {
        FishCatalog catalog = MakeThreeSceneCatalog();
        var locked = new CompendiumSaveData
        {
            Records = new List<CompendiumRecordData>(),
            Duplicates = new List<CompendiumDuplicateData>(),
            UnlockedScenes = new List<string> { "river" },
            LastScene = "underground",
        };
        var first = new CompendiumService(catalog);
        int skipped = first.LoadFrom(locked);
        Assert(skipped == 0 && first.LastScene == "river" && !first.IsUnlocked("underground"),
            $"未解锁场景不能成为上次场景：skipped={skipped} LastScene={first.LastScene}");

        // 河流纪录集齐后读档补齐海洋解锁，上次场景为海洋时应恢复
        locked.Records.Add(new CompendiumRecordData { SceneId = "river", FishId = "a", Count = 1, BestQuality = "普通" });
        locked.Records.Add(new CompendiumRecordData { SceneId = "river", FishId = "b", Count = 1, BestQuality = "普通" });
        locked.LastScene = "ocean";
        var second = new CompendiumService(catalog);
        second.LoadFrom(locked);
        Assert(second.IsUnlocked("ocean") && second.LastScene == "ocean",
            $"补齐解锁后的已解锁上次场景应恢复：LastScene={second.LastScene}");
    }

    private static void InventorySaveV3CompendiumValidation()
    {
        string dir = NewTestDir();
        string path = Path.Combine(dir, "inventory.json");
        try
        {
            var compendium = new CompendiumSaveData
            {
                Records = new List<CompendiumRecordData>
                {
                    new() { SceneId = "river", FishId = "carp", Count = 2, MaxLengthCm = 44, BestQuality = "银星", Read = true },
                },
                Duplicates = new List<CompendiumDuplicateData>
                {
                    new() { SceneId = "river", Zone = "near", Count = 3 },
                },
                UnlockedScenes = new List<string> { "river", "ocean" },
                LastScene = "river",
            };
            var items = new[]
            {
                new InventoryItem { ItemId = "carp", DisplayName = "鲤鱼", Quality = "银星", UnitPrice = 37, Count = 1 },
            };
            Assert(InventorySave.Save(path, items, 50, out string? error, compendium) && error == null,
                $"保存 v6 存档应成功：{error}");
            string json = File.ReadAllText(path);
            Assert(json.Contains("\"version\": 6") && json.Contains("\"compendium\"") && json.Contains("\"records\""),
                "存档 JSON 应包含版本 4 与图鉴段");

            InventoryLoadResult loaded = InventorySave.Load(path);
            Assert(loaded.Status == InventoryLoadStatus.Ok && loaded.Version == InventorySave.CurrentVersion && loaded.Items.Count == 1
                && loaded.Compendium.Records.Count == 1
                && loaded.Compendium.Records[0] is { SceneId: "river", FishId: "carp", Count: 2, MaxLengthCm: 44, BestQuality: "银星", Read: true }
                && loaded.Compendium.Duplicates.Count == 1
                && loaded.Compendium.Duplicates[0] is { SceneId: "river", Zone: "near", Count: 3 }
                && loaded.Compendium.UnlockedScenes.SequenceEqual(new[] { "river", "ocean" })
                && loaded.Compendium.LastScene == "river",
                $"v6 存档读回应还原图鉴纪录/保底/解锁/上次场景：{loaded.Status} {loaded.Error}");

            foreach ((string invalidJson, string label) in new[]
            {
                ("{\"version\":3,\"gold\":0,\"items\":[]}", "v3 缺少 compendium"),
                ("{\"version\":3,\"gold\":0,\"items\":[],\"compendium\":null}", "compendium 为 null"),
                ("{\"version\":3,\"gold\":0,\"items\":[],\"compendium\":{}}", "缺少 records 等字段"),
                ("{\"version\":3,\"gold\":0,\"items\":[],\"compendium\":{\"records\":{},\"duplicates\":[],\"unlockedScenes\":[],\"lastScene\":\"river\"}}", "records 不是数组"),
                ("{\"version\":3,\"gold\":0,\"items\":[],\"compendium\":{\"records\":[],\"duplicates\":{},\"unlockedScenes\":[],\"lastScene\":\"river\"}}", "duplicates 不是数组"),
                ("{\"version\":3,\"gold\":0,\"items\":[],\"compendium\":{\"records\":[],\"duplicates\":[],\"unlockedScenes\":{},\"lastScene\":\"river\"}}", "unlockedScenes 不是数组"),
                ("{\"version\":3,\"gold\":0,\"items\":[],\"compendium\":{\"records\":[],\"duplicates\":[],\"unlockedScenes\":[],\"lastScene\":5}}", "lastScene 不是字符串"),
            })
            {
                File.WriteAllText(path, invalidJson);
                InventoryLoadResult result = InventorySave.Load(path);
                Assert(result.Status == InventoryLoadStatus.Corrupt && result.Items.Count == 0 && !string.IsNullOrEmpty(result.Error),
                    $"{label} 应判为 Corrupt：{result.Status} {result.Error}");
                Assert(result.NeedsBackup, $"{label} 应要求覆盖前备份");
            }

            string mixed =
                "{\"version\":3,\"gold\":0,\"items\":[],\"compendium\":{" +
                "\"records\":[" +
                "{\"sceneId\":\"river\",\"fishId\":\"carp\",\"count\":1,\"maxLengthCm\":30,\"bestQuality\":\"普通\",\"read\":false}," +
                "{\"sceneId\":\"\",\"fishId\":\"x\",\"count\":1,\"maxLengthCm\":0,\"bestQuality\":\"普通\"}," +
                "{\"sceneId\":\"river\",\"fishId\":\"chub\",\"count\":0,\"maxLengthCm\":0,\"bestQuality\":\"普通\"}," +
                "{\"sceneId\":\"river\",\"fishId\":\"bream\",\"count\":1,\"maxLengthCm\":0,\"bestQuality\":\"未知\"}," +
                "null]," +
                "\"duplicates\":[" +
                "{\"sceneId\":\"river\",\"zone\":\"near\",\"count\":5}," +
                "{\"sceneId\":\"river\",\"zone\":\"near\",\"count\":1}," +
                "{\"sceneId\":\"river\",\"zone\":\"bad\",\"count\":1}]," +
                "\"unlockedScenes\":[\"river\",\"\"],\"lastScene\":\"river\"}}";
            File.WriteAllText(path, mixed);
            InventoryLoadResult recovered = InventorySave.Load(path);
            Assert(recovered.Status == InventoryLoadStatus.Recovered && recovered.NeedsBackup
                && recovered.DroppedCompendiumEntryCount == 7 && recovered.DroppedItemCount == 0
                && recovered.Error != null && recovered.Error.Contains("异常图鉴条目"),
                $"异常图鉴条目应逐条忽略并标记恢复：status={recovered.Status} dropped={recovered.DroppedCompendiumEntryCount} error={recovered.Error}");
            Assert(recovered.Compendium.Records.Count == 1 && recovered.Compendium.Records[0].FishId == "carp"
                && recovered.Compendium.Duplicates.Count == 1 && recovered.Compendium.Duplicates[0].Count == 1
                && recovered.Compendium.UnlockedScenes.SequenceEqual(new[] { "river" }),
                "有效图鉴条目应保留，异常条目应丢弃");

            // 保存时校验图鉴数据：非法内容不写入、不覆盖原文件
            File.WriteAllText(path, json);
            string before = File.ReadAllText(path);
            var invalid = new CompendiumSaveData
            {
                Records = new List<CompendiumRecordData>
                {
                    new() { SceneId = "river", FishId = "carp", Count = 0, BestQuality = "普通" },
                },
            };
            Assert(!InventorySave.Save(path, items, 0, out string? invalidError, invalid)
                && !string.IsNullOrEmpty(invalidError), "无效图鉴数据不应写入存档");
            Assert(File.ReadAllText(path) == before, "图鉴校验失败不应覆盖原存档");
        }
        finally
        {
            DeleteTestDir(dir);
        }
    }

    private static void CompendiumDiscardBacksUpBeforeOverwrite()
    {
        string dir = NewTestDir();
        string path = Path.Combine(dir, "inventory.json");
        try
        {
            FishCatalog catalog = MakeThreeSceneCatalog();
            string original =
                "{\"version\":3,\"gold\":321,\"items\":[" +
                "{\"category\":\"fish\",\"itemId\":\"carp\",\"displayName\":\"鲤鱼\",\"quality\":\"普通\",\"unitPrice\":30,\"count\":10}]," +
                "\"compendium\":{\"records\":[" +
                "{\"sceneId\":\"river\",\"fishId\":\"a\",\"count\":2,\"maxLengthCm\":30,\"bestQuality\":\"普通\",\"read\":true}," +
                "{\"sceneId\":\"river\",\"fishId\":\"ghost_fish\",\"count\":1,\"maxLengthCm\":10,\"bestQuality\":\"普通\",\"read\":false}," +
                "{\"sceneId\":\"ghost_scene\",\"fishId\":\"a\",\"count\":1,\"maxLengthCm\":10,\"bestQuality\":\"普通\",\"read\":false}]," +
                "\"duplicates\":[],\"unlockedScenes\":[\"river\",\"ghost_scene\"],\"lastScene\":\"ghost_scene\"}}";
            File.WriteAllText(path, original);
            var store = new InventoryStore(path);
            InventoryLoadResult loaded = store.Load();
            Assert(loaded.Status == InventoryLoadStatus.Ok && store.CanSave && store.BackupPath == null
                && loaded.Gold == 321 && loaded.Items.Count == 1 && loaded.Items[0].Count == 10,
                $"结构合法但含未知图鉴条目的存档在结构校验阶段应为 Ok：{loaded.Status}");

            var compendium = new CompendiumService(catalog);
            int skipped = compendium.LoadFrom(loaded.Compendium);
            Assert(skipped == 4, $"未知鱼种/场景的纪录、解锁场景与上次场景应被忽略共 4 项：{skipped}");

            Assert(store.ProtectCompendiumBeforeOverwrite(out bool createdBackup, out string? backupError)
                && createdBackup && backupError == null,
                $"丢弃图鉴条目前应先创建备份：{backupError}");
            Assert(store.CanSave && store.BackupPath != null && File.Exists(store.BackupPath)
                && store.BackupPath.Contains(".compendium-") && File.ReadAllText(store.BackupPath) == original,
                "备份应保留含未知图鉴记录的完整原存档");
            Assert(store.ProtectCompendiumBeforeOverwrite(out bool secondCreated, out _) && !secondCreated,
                "本次会话已有备份时不应重复备份");
            Assert(Directory.GetFiles(dir, "*.compendium-*.bak").Length == 1, "同一会话只应生成一份图鉴备份");

            Assert(store.Save(loaded.Items, loaded.Gold, out string? saveError, compendium.ExportSave())
                && saveError == null, $"备份后应允许写入新存档：{saveError}");
            Assert(File.ReadAllText(store.BackupPath!) == original, "新存档不应改动图鉴备份");
            InventoryLoadResult reloaded = InventorySave.Load(path);
            Assert(reloaded.Status == InventoryLoadStatus.Ok && reloaded.Rod == FishingRods.Bamboo && reloaded.Compendium.Records.Count == 1
                && reloaded.Compendium.Records[0].FishId == "a",
                $"新存档应只保留有效图鉴记录：{reloaded.Status} records={reloaded.Compendium.Records.Count}");

            // 备份失败：禁止继续保存，原存档保持原样
            string blockedDir = Path.Combine(dir, "blocked");
            Directory.CreateDirectory(blockedDir);
            string blockedPath = Path.Combine(blockedDir, "inventory.json");
            File.WriteAllText(blockedPath, original);
            var blockedStore = new InventoryStore(blockedPath);
            Assert(blockedStore.Load().Status == InventoryLoadStatus.Ok, "原存档应可读取");
            bool backupFailed;
            string? backupFailError;
            using (var lockStream = new FileStream(blockedPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                backupFailed = !blockedStore.ProtectCompendiumBeforeOverwrite(out _, out backupFailError);
            }
            Assert(backupFailed && !string.IsNullOrEmpty(backupFailError), "备份原文件失败时应返回失败原因");
            Assert(!blockedStore.CanSave && !string.IsNullOrEmpty(blockedStore.SaveBlockReason),
                "图鉴备份失败后应禁止本次会话继续保存");
            Assert(!blockedStore.Save(loaded.Items, loaded.Gold, out string? blockedError, compendium.ExportSave())
                && !string.IsNullOrEmpty(blockedError), "禁止保存后写入应被拒绝");
            Assert(File.ReadAllText(blockedPath) == original, "备份失败时原存档不应被改动");
        }
        finally
        {
            DeleteTestDir(dir);
        }
    }

    private static void SaveSessionRetryPreservesCompendium()
    {
        string dir = NewTestDir();
        string path = Path.Combine(dir, "inventory.json");
        try
        {
            var store = new InventoryStore(path);
            InventoryLoadResult load = store.Load(); // 新档路径：Missing 且允许保存
            Assert(load.Status == InventoryLoadStatus.Missing && store.CanSave, "新档路径应允许尝试保存");
            Directory.CreateDirectory(path); // 读档后再占成同名目录，让保存写盘失败，模拟暂时无法写入
            var session = new InventorySaveSession(store);
            var compendium = new CompendiumSaveData
            {
                Records = new List<CompendiumRecordData>
                {
                    new() { SceneId = "river", FishId = "carp", Count = 1, MaxLengthCm = 30, BestQuality = "普通", Read = true },
                },
                Duplicates = new List<CompendiumDuplicateData>(),
                UnlockedScenes = new List<string> { "river" },
                LastScene = "river",
            };
            var items = new[]
            {
                new InventoryItem { ItemId = "carp", DisplayName = "鲤鱼", Quality = "普通", UnitPrice = 30, Count = 1 },
            };
            Assert(!session.Save(items, 0, "入库", compendium, FishingRods.Iron) && session.HasPendingSave,
                "写盘失败应进入待保存状态");
            Directory.Delete(path);
            Assert(session.Retry(items, 0, compendium, FishingRods.Iron) == SaveRetryResult.Succeeded && !session.HasPendingSave,
                "障碍解除后补存应成功");
            InventoryLoadResult reloaded = InventorySave.Load(path);
            Assert(reloaded.Status == InventoryLoadStatus.Ok && reloaded.Version == InventorySave.CurrentVersion
                && reloaded.Rod == FishingRods.Iron && reloaded.Compendium.Records.Count == 1 && reloaded.Compendium.Records[0].FishId == "carp",
                "补存应保留鱼竿和图鉴数据");
        }
        finally
        {
            DeleteTestDir(dir);
        }
    }
}
