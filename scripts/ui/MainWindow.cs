using System;
using System.Linq;
using FinTale.Audio;
using FinTale.Collection;
using FinTale.Desktop;
using FinTale.Fishing;
using FinTale.Gameplay;
using FinTale.Inventory;
using Godot;

namespace FinTale.UI;

/// <summary>主界面布局、悬浮球/主界面切换和钓鱼反馈。所有判定来自 FishingSession。</summary>
public partial class MainWindow : Control
{
    // 视口与场景同尺寸（288×236），主界面展开时窗口四周没有透明边距。
    private static readonly Rect2 SceneRect = new(0, 0, 288, 236);

    private static readonly WindowRegion[] MainRegions =
    {
        new(SceneRect, 12),
    };

    // 收起时贴主界面右下角的悬浮球（场景局部坐标 (240,180)），点击展开后光标正好落在场景内可直接操作。
    private static readonly Rect2 BallRect = new(240, 180, FloatingBallView.SizePx, FloatingBallView.SizePx);
    private static readonly WindowRegion[] BallRegions = { new(BallRect, FloatingBallView.SizePx / 2) };
    // 主界面外接矩形（与整个窗口重合）：光标离开它才开始计入收起宽限。
    private static readonly Rect2 MainBounds = SceneRect;
    // 与主界面同尺寸的启动画面（黑底 + 居中徽标）；时长沿用原内置启动画面约 2.3 秒的可见时间。
    private const int SplashDurationMs = 2300;
    private const float LeaveGraceSeconds = 0.2f;
    private const int BallDragThresholdPx = 5;
    private static readonly Vector2 BallCenter = BallRect.Position + BallRect.Size / 2f;

    // 落点走廊在睡莲和近岸之间，最短距离还会受鱼种配置保护。
    private const float BobberLaneYLocal = 145f;
    private const float CastNearXLocal = 156f;
    private const float CastFarXLocal = 41f;
    private const float PowerHoldSeconds = 0.5f;
    private const float PowerFadeSeconds = 0.12f;
    private static readonly Vector2 BobberSize = new(9, 12);
    private static readonly Vector2 BobberWaterline = new(4, 9);

    private SingleInstanceGuard? _singleInstance;
    private DesktopWindow? _desktop;
    private FishingGameplay? _gameplay;
    private readonly FishingCues _cues = new();
    private SoundEffects _sound = null!;
    private BackgroundMusic _music = null!;
    private bool _musicEnabled = true;
    private bool _wasBrowsing;
    private const string SettingsPath = "user://settings.cfg";
    private Control _mainUi = null!;
    private FloatingBallView _ball = null!;
    private Control _splashLayer = null!;
    private ulong _splashUntilMsec;
    private bool _expanded;
    private bool _femaleCharacter;
    private bool _ballWasDragged;
    private bool _ballPressPending;
    private bool _restoreBallAnchor;
    private Vector2I _ballPressScreen;
    private Vector2I _ballScreenAnchor;
    private float _leaveTimer;
    private BallState? _lastBallState;

    private TextureRect? _bobber;
    private Texture2D[] _floatTextures = Array.Empty<Texture2D>();
    private string _catchTexturePath = "";
    private Texture2D? _catchTexture;
    private Line2D? _line;
    private readonly Vector2[] _linePoints = new Vector2[13];
    private CastPowerBar? _powerBar;
    private FightGaugeView? _gauge;
    private PondEffectsView? _effects;
    private FishingSettlementView _settlement = null!;
    private DiscoverySummary? _discovery;
    private readonly InventoryService _inventory = new();
    private InventoryView _inventoryView = null!;
    private TextureRect _bank = null!;
    private readonly RodShopView _shop = new() { Name = "RodShop", Size = SceneRect.Size,
        MouseFilter = MouseFilterEnum.Ignore, Visible = false };
    private readonly ScenePicker _picker = new() { Name = "ScenePicker", Size = SceneRect.Size,
        MouseFilter = MouseFilterEnum.Ignore, Visible = false };
    private FishingHud _hud = null!;
    private (string Id, string Scene, FishingCondition Condition, int Count)? _baitPreview;
    private bool Browsing => _inventoryView.IsOpen || _compendiumView.IsOpen || _shop.Visible || _picker.Visible;
    private bool PanelOpen => _quitDialogOpen || Browsing || _settlement.Visible;
    private CompendiumView _compendiumView = null!;
    private CompendiumService? _compendium;
    private InventoryLoadResult? _pendingCompendiumLoad;
    private InventoryStore? _inventoryStore;
    private InventorySaveSession? _saveSession;
    private bool _uiPrevPrimaryDown;
    private bool _prevEscapeDown;

    // 顶部保存/存档状态横幅（“尚未保存”等）与退出确认框
    private static readonly Rect2 BannerRect = new(24, 0, 240, 14);
    private static readonly Rect2 QuitDialogRect = new(44, 58, 200, 116);
    private static readonly Rect2 QuitCancelRect = new(56, 144, 56, 18);
    private static readonly Rect2 QuitRetryRect = new(116, 144, 56, 18);
    private static readonly Rect2 QuitForceRect = new(176, 144, 56, 18);
    private const float NoticeSeconds = 10f;

    private Panel? _banner;
    private Label? _bannerLabel;
    private string _noticeText = "";
    private float _noticeTimer;
    private string _blockedBannerText = "";
    private Control? _quitDialogLayer;
    private Label? _quitDialogMessage;
    private Label? _quitDialogHint;
    private DialogButton? _quitCancelButton;
    private DialogButton? _quitRetryButton;
    private DialogButton? _quitForceButton;
    private bool _quitDialogOpen;
    private bool _forceQuit;

    /// <summary>绑定桌面窗口、托盘和游戏区域；启动时收起为悬浮球。已有实例运行时直接退出，避免多个进程互相覆盖存档。</summary>
    public override void _Ready()
    {
        _singleInstance = new SingleInstanceGuard();
        if (!_singleInstance.IsPrimary)
        {
            GD.PushWarning("[App] 已有 FinTale 实例在运行，本次启动退出以避免同时写入库存存档");
            GetTree().Quit();
            return;
        }

        _sound = new SoundEffects { Name = "SoundEffects" };
        AddChild(_sound);
        LoadPreferences();
        _music = new BackgroundMusic { Name = "BackgroundMusic" };
        AddChild(_music);
        string root = OS.HasFeature("editor") ? ProjectSettings.GlobalizePath("res://") : OS.GetExecutablePath().GetBaseDir();
        _music.LoadTracks(System.IO.Path.Combine(root, "music"));
        _desktop = new DesktopWindow { Name = "DesktopWindow" };
        AddChild(_desktop);
        // 启动前已经按住的鼠标不算新按下，避免切到悬浮球所在位置时被当成点击/拖动
        _uiPrevPrimaryDown = _desktop.IsPrimaryButtonDown();

        var tray = new TrayController
        {
            Name = "TrayController", MusicAvailable = _music.Available, MusicEnabled = _musicEnabled
        };
        AddChild(tray);
        tray.QuitRequested += OnQuitRequested;
        tray.SetFemaleSelected(_femaleCharacter);
        tray.GenderChanged += isFemale => SetFemaleCharacter(isFemale);
        tray.SetSoundMode(_sound.Mode);
        tray.SoundModeChanged += mode =>
        {
            _sound.SetMode(mode);
            if (mode != SoundMode.All)
                _music.PauseAll();
            SavePreferences();
        };
        tray.MusicChanged += enabled =>
        {
            _musicEnabled = enabled;
            if (!enabled)
                _music.PauseAll();
            SavePreferences();
        };

        LoadInventory();

        _gameplay = new FishingGameplay { Name = "FishingGameplay" };
        _gameplay.CatchCaught += OnFishCaught;
        _gameplay.CastRejected += message => SetNotice(message, 3f);
        _gameplay.GuaranteeNotice += message => SetNotice(message, 6f);
        AddChild(_gameplay);

        BuildUi();
        _ball = new FloatingBallView
        {
            Name = "FloatingBall", Position = BallRect.Position, Size = BallRect.Size,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        AddChild(_ball);
        SetFemaleCharacter(_femaleCharacter, save: false);
        ApplyMode(expanded: false);
        _desktop.PlaceAtDefaultRightMiddle(BallRect);

        if (!_gameplay.Initialize(_desktop, SceneRect, _inventory.Rod))
            GD.PushError("鱼种配置加载失败");
        else
        {
            InitializeCompendium();
            SyncGear();
            _gameplay.BaitConsumed += OnBaitConsumed;
        }

        // 初始化完成后才开始启动页计时，避免加载耗时吃掉展示时长。
        BeginSplash();
    }

    public override void _ExitTree()
    {
        if (_gameplay?.Clock != null)
            _gameplay.SaveClock();
        _singleInstance?.Dispose();
        _singleInstance = null;
    }

    /// <summary>兼容只有角色选择的旧设置。</summary>
    private void LoadPreferences()
    {
        var config = new ConfigFile();
        if (config.Load(SettingsPath) != Error.Ok)
            return;
        _femaleCharacter = config.GetValue("character", "female", false).AsBool();
        _musicEnabled = config.GetValue("audio", "music", true).AsBool();
        var mode = (SoundMode)config.GetValue("audio", "mode", (int)SoundMode.All).AsInt32();
        _sound.SetMode(Enum.IsDefined(mode) ? mode : SoundMode.All);
    }

    /// <summary>角色和音效共用一份配置，切换时一起保存。</summary>
    private void SavePreferences()
    {
        var config = new ConfigFile();
        config.SetValue("character", "female", _femaleCharacter);
        config.SetValue("audio", "mode", (int)_sound.Mode);
        config.SetValue("audio", "music", _musicEnabled);
        Error error = config.Save(SettingsPath);
        if (error != Error.Ok)
            GD.PushWarning($"偏好设置保存失败：{error}");
    }

    /// <summary>同步并保存角色选择到场景、悬浮球和托盘菜单。</summary>
    private void SetFemaleCharacter(bool isFemale, bool save = true)
    {
        _femaleCharacter = isFemale;
        if (_ball != null)
            _ball.SetFemaleCharacter(isFemale);
        _effects?.SetFemaleCharacter(isFemale);
        if (save)
            SavePreferences();
    }

    /// <summary>先处理窗口收放，再把输入交给当前页面或钓场。</summary>
    public override void _Process(double delta)
    {
        float dt = (float)delta;
        if (_desktop == null)
            return;

        bool hasCursor = _desktop.TryGetCursorLogical(out Vector2 cursor);
        bool down = _desktop.IsPrimaryButtonDown();
        bool pressed = down && !_uiPrevPrimaryDown;
        bool released = !down && _uiPrevPrimaryDown;
        _uiPrevPrimaryDown = down;

        bool escapeDown = _desktop.IsEscapeDown();
        bool escapePressed = escapeDown && !_prevEscapeDown;
        _prevEscapeDown = escapeDown;
        // 窗口不抢焦点，任何程序里按 ESC 都会改变轮询状态；只在光标位于主窗口内时响应，避免误关面板或退出框。
        escapePressed &= hasCursor && MainBounds.HasPoint(cursor);
        int wheelDelta = _desktop.ConsumeWheelDelta();

        // 启动画面期间只更新输入基线：窗口轮廓与主界面同大，避免点击落在球位时提前展开或拖动。
        if (_splashUntilMsec > 0)
        {
            UpdateSplash();
            return;
        }

        if (_gameplay?.Clock != null)
        {
            // 收起时保留页面，游戏日仍按悬浮球规则走时。
            if (FishingClock.RunsInView(_expanded, PanelOpen))
                _gameplay.AdvanceClock(delta);
            _compendiumView.SetCondition(_gameplay.Clock.Condition);
            _hud.SetClock(_gameplay.Clock);
        }
        UpdateSaveTimers(dt);
        if (_forceQuit)
            return;
        if (_quitDialogOpen)
        {
            _leaveTimer = 0;
            UpdateQuitDialog(hasCursor, cursor, pressed, escapePressed);
            UpdateView(dt);
            return;
        }

        bool wasExpanded = _expanded;
        UpdatePresence(dt, pressed);
        // 隐藏页面不能接收桌面输入，展开当帧的坐标也仍属于悬浮球。
        if (PanelOpen && (!_expanded || !wasExpanded))
        {
            _gameplay?.SyncPointerBaseline();
            UpdateView(dt);
            return;
        }

        // 宽限期内点到其他窗口，不应被当成点击面板外的遮罩。
        pressed = pressed && hasCursor && MainBounds.HasPoint(cursor);
        if (_inventoryView.IsOpen)
        {
            UpdateInventoryOpen(hasCursor, cursor, pressed, released, escapePressed, wheelDelta);
            UpdateView(dt);
            return;
        }
        if (_compendiumView.IsOpen)
        {
            UpdateCompendiumOpen(hasCursor, cursor, pressed, released, escapePressed, wheelDelta);
            UpdateView(dt);
            return;
        }

        if (_shop.Visible)
        {
            var order = _shop.HandleInput(hasCursor ? cursor - SceneRect.Position : new Vector2(-1, -1),
                pressed && hasCursor, escapePressed);
            if (order != null)
                OnOrder(order);
            _gameplay?.SyncPointerBaseline();
            UpdateView(dt);
            return;
        }

        if (_picker.Visible)
        {
            string? selected = _picker.HandleInput(hasCursor ? cursor - SceneRect.Position : new Vector2(-1, -1),
                pressed && hasCursor, escapePressed);
            if (selected != null && selected != _gameplay?.CurrentSceneId && ChangeScene(selected))
                SaveInventory("切换钓场");
            _gameplay?.SyncPointerBaseline();
            UpdateView(dt);
            return;
        }

        bool canBrowse = _expanded && !_settlement.Visible && CanBrowse(_gameplay?.Session);
        Vector2 sceneLocal = cursor - SceneRect.Position;
        var target = canBrowse && hasCursor ? _hud.HitTest(sceneLocal) : FishingHud.Item.None;
        bool basketHover = canBrowse && hasCursor && InventoryView.IsOnBasket(sceneLocal);
        _inventoryView.SetBasketHover(basketHover);

        if ((basketHover || target != FishingHud.Item.None) && pressed)
        {
            if (target == FishingHud.Item.Book)
                OpenCompendium();
            else if (target == FishingHud.Item.Scene)
                OpenScenePicker();
            else if (target == FishingHud.Item.Shop)
                OpenShop();
            else if (basketHover)
                OpenInventory();
            _gameplay?.SyncPointerBaseline();
        }
        else
        {
            _gameplay?.Tick(delta, _expanded, _settlement.CanDismiss);
        }

        UpdateView(dt);
        _hud.SetNavigation(CanBrowse(_gameplay?.Session), target, sceneLocal);
    }

    /// <summary>鱼篓和图鉴共用空闲时段，避免抢走起钩、遛鱼和结算点击。</summary>
    private static bool CanBrowse(FishingSession? session) => session != null
        && session.Phase is FishingPhase.Idle or FishingPhase.Casting or FishingPhase.Waiting;

    /// <summary>鱼篓打开期间的处理：ESC/关闭按钮/面板外点击关闭，其余输入交给面板（滚动、悬停详情），并冻结钓鱼状态机。</summary>
    private void UpdateInventoryOpen(bool hasCursor, Vector2 cursor, bool pressed, bool released, bool escapePressed, int wheelDelta)
    {
        Vector2 local = cursor - SceneRect.Position;
        if (escapePressed)
        {
            if (_inventoryView.HandleEscape())
            {
                _gameplay?.SyncPointerBaseline();
                return;
            }
            CloseInventory("ESC");
            _gameplay?.SyncPointerBaseline();
            return;
        }

        if (pressed && hasCursor)
        {
            InventoryPressResult result = _inventoryView.HandlePress(local);
            if (result != InventoryPressResult.KeepOpen)
            {
                CloseInventory(result == InventoryPressResult.CloseButton ? "点击关闭按钮" : "点击面板外部");
                _gameplay?.SyncPointerBaseline();
                return;
            }
        }

        if (released)
            _inventoryView.HandleRelease();

        if (hasCursor)
        {
            _inventoryView.HandleCursor(local);
            if (wheelDelta != 0 && InventoryView.IsPointInPanel(local))
                _inventoryView.ScrollByWheelDelta(wheelDelta);
        }
        else
        {
            _inventoryView.ClearHover();
        }

        _gameplay?.SyncPointerBaseline();
    }

    /// <summary>店铺直接覆盖钓场，关闭后回到原来的钓鱼阶段。</summary>
    private void OpenShop()
    {
        if (_gameplay?.Catalog is not { } catalog)
            return;
        var scene = catalog.GetScene(_gameplay.CurrentSceneId);
        var baits = catalog.Species.Where(Tackle.Supports)
            .Where(fish => _inventory.Gear.Count(fish.Id) > 0 || scene.Slots.Any(slot => slot.FishId == fish.Id))
            .Select(fish => fish.Id).Prepend(Tackle.Universal).Select(_gameplay.DescribeBait).ToList();
        _shop.Open(_inventory, _inventoryStore?.CanSave == true, _floatTextures, baits, catalog, _gameplay.Clock.Condition);
    }

    private void OpenInventory()
    {
        _inventoryView.Open(_inventory.Items, _inventory.Gold);
        GD.Print($"[Inventory] 打开鱼篓：{_inventory.SlotCount} 格，共 {_inventory.TotalCount} 条，价值 {_inventory.TotalValue} 金币，持有 {_inventory.Gold} 金币");
    }

    private void CloseInventory(string reason)
    {
        _inventoryView.Close();
        GD.Print($"[Inventory] 关闭鱼篓（{reason}）");
    }

    /// <summary>图鉴打开期间的处理：与鱼篓相同的暂停、ESC/关闭/外部点击与滚动逻辑。</summary>
    private void UpdateCompendiumOpen(bool hasCursor, Vector2 cursor, bool pressed, bool released, bool escapePressed, int wheelDelta)
    {
        Vector2 local = cursor - SceneRect.Position;
        if (escapePressed)
        {
            CloseCompendium("ESC");
            _gameplay?.SyncPointerBaseline();
            return;
        }

        if (pressed && hasCursor)
        {
            InventoryPressResult result = _compendiumView.HandlePress(local);
            if (result != InventoryPressResult.KeepOpen)
            {
                CloseCompendium(result == InventoryPressResult.CloseButton ? "点击关闭按钮" : "点击面板外部");
                _gameplay?.SyncPointerBaseline();
                return;
            }
        }

        if (released)
            _compendiumView.HandleRelease();

        if (hasCursor)
        {
            _compendiumView.HandleCursor(local);
            if (wheelDelta != 0 && InventoryView.IsPointInPanel(local))
                _compendiumView.ScrollByWheelDelta(wheelDelta);
        }
        else
        {
            _compendiumView.ClearHover();
        }

        _gameplay?.SyncPointerBaseline();
    }

    private void CloseCompendium(string reason)
    {
        _compendiumView.Close();
        GD.Print($"[Compendium] 关闭图鉴（{reason}）");
    }

    /// <summary>等待咬钩时提示收竿，避免玩家误点丢失本竿。</summary>
    private void OpenScenePicker()
    {
        if (_gameplay?.Catalog == null || _compendium == null)
            return;
        if (_gameplay.Session.Phase != FishingPhase.Idle)
        {
            SetNotice("请先收竿再切换钓场", 2f);
            return;
        }
        _picker.Open(_gameplay.Catalog, _compendium, _gameplay.CurrentSceneId);
    }

    /// <summary>从主界面打开当前钓场的图鉴。</summary>
    private void OpenCompendium()
    {
        if (_gameplay?.Catalog == null || _compendium == null)
        {
            SetNotice("图鉴尚未加载");
            return;
        }
        _compendiumView.Open(_gameplay.Catalog, _compendium, _gameplay.CurrentSceneId);
        SceneProgress progress = _compendium.GetProgress(_gameplay.CurrentSceneId);
        GD.Print($"[Compendium] 打开图鉴：{SceneDisplayName(_gameplay.CurrentSceneId)} {progress.Discovered}/{progress.Total}");
    }

    /// <summary>点击已发现的图鉴格后标记已读并保存。</summary>
    private void OnCompendiumEntryReadRequested(string sceneId, string fishId)
    {
        if (_compendium == null || !_compendium.MarkRead(sceneId, fishId))
            return;
        SaveInventory("图鉴已读");
        _compendiumView.Refresh();
        if (_gameplay?.Catalog?.TryGetSpecies(fishId, out FishSpecies species) == true)
            GD.Print($"[Compendium] 已读：{SceneDisplayName(sceneId)}/{species.DisplayName}");
    }

    private void LoadInventory()
    {
        string path = ProjectSettings.GlobalizePath("user://inventory.json");
        _inventoryStore = new InventoryStore(path);
        InventoryLoadResult result = _inventoryStore.Load();
        _pendingCompendiumLoad = result;
        _inventory.Load(result.Items, result.Gold, result.Rod, result.Gear);
        _saveSession = new InventorySaveSession(_inventoryStore);

        switch (result.Status)
        {
            case InventoryLoadStatus.Corrupt:
                if (_inventoryStore.BackupPath != null)
                {
                    GD.PushWarning($"[Inventory] 存档损坏，原文件已备份为 {_inventoryStore.BackupPath}，本次从空鱼篓开始：{result.Error}");
                    SetNotice("存档损坏：已备份原文件，从空鱼篓开始");
                }
                else
                {
                    GD.PushWarning($"[Inventory] 存档损坏且备份失败，已保留原文件并停止自动保存：{_inventoryStore.SaveBlockReason}（{path}）");
                    _blockedBannerText = "存档损坏且备份失败：无法保存";
                }
                break;
            case InventoryLoadStatus.Recovered:
                if (_inventoryStore.BackupPath != null)
                {
                    GD.PushWarning($"[Inventory] 存档含异常内容（{result.Error}），原文件已备份为 {_inventoryStore.BackupPath}，已载入可用部分");
                    SetNotice("存档有异常内容：已备份原文件");
                }
                else
                {
                    GD.PushWarning($"[Inventory] 存档含异常内容且备份失败，已保留原文件并停止自动保存：{_inventoryStore.SaveBlockReason}（{path}）");
                    _blockedBannerText = "存档异常且备份失败：无法保存";
                }
                break;
            case InventoryLoadStatus.ReadFailed:
                GD.PushWarning($"[Inventory] 存档读取失败，已保留原文件并停止自动保存：{_inventoryStore.SaveBlockReason}（{path}）");
                _blockedBannerText = "存档读取失败：本次无法保存";
                break;
            case InventoryLoadStatus.VersionTooNew:
                GD.PushWarning($"[Inventory] 存档版本过高，已保留原文件并停止自动保存：{_inventoryStore.SaveBlockReason}（{path}）");
                _blockedBannerText = "存档版本过高：本次无法保存";
                break;
        }

        GD.Print($"[Inventory] 鱼篓：{_inventory.SlotCount} 格，共 {_inventory.TotalCount} 条，价值 {_inventory.TotalValue} 金币，持有 {_inventory.Gold} 金币 path={path} 自动保存={(_inventoryStore.CanSave ? "开启" : "已停止")}");
    }

    /// <summary>用运行时鱼种清单建立图鉴：读 v3 图鉴数据或迁移旧档（只为河流补录鱼篓渔获），再恢复抽鱼器的点亮与保底状态。</summary>
    private void InitializeCompendium()
    {
        if (_gameplay?.Catalog == null)
            return;
        var compendium = new CompendiumService(_gameplay.Catalog);
        InventoryLoadResult? loadResult = _pendingCompendiumLoad;
        if (loadResult is { Status: InventoryLoadStatus.Ok or InventoryLoadStatus.Recovered, Version: < 3 })
        {
            int migrated = compendium.MigrateFromLegacyInventory(loadResult.Items);
            if (migrated > 0)
                GD.Print($"[Compendium] 旧存档迁移：从鱼篓补录河流图鉴 {migrated} 格，首次进入河流");
        }
        else if (loadResult != null)
        {
            int skipped = compendium.LoadFrom(loadResult.Compendium);
            if (skipped > 0)
            {
                GD.PushWarning($"[Compendium] 图鉴数据有 {skipped} 项无效条目已忽略");
                ProtectDiscardedCompendium();
            }
        }
        _pendingCompendiumLoad = null;
        _compendium = compendium;

        CompendiumSaveData state = compendium.ExportSave();
        foreach (CompendiumRecordData record in state.Records)
        {
            try
            {
                _gameplay.MarkDiscovered(record.SceneId, record.FishId);
            }
            catch (Exception ex)
            {
                GD.PushWarning($"[Compendium] 恢复图鉴点亮失败（{record.SceneId}/{record.FishId}）：{ex.Message}");
            }
        }
        foreach (CompendiumDuplicateData duplicate in state.Duplicates)
        {
            if (TryParseZone(duplicate.Zone, out FishZone zone))
                _gameplay.RestoreDuplicateCount(duplicate.SceneId, zone, duplicate.Count);
        }
        if (compendium.LastScene != _gameplay.CurrentSceneId && !ChangeScene(compendium.LastScene))
            compendium.TrySetLastScene(_gameplay.CurrentSceneId);
        SceneProgress river = compendium.GetProgress("river");
        GD.Print($"[Compendium] 图鉴：河流 {river.Discovered}/{river.Total}，已解锁场景={string.Join("、", compendium.UnlockedScenes)}，上次场景={compendium.LastScene}");
    }

    /// <summary>
    /// 图鉴段在按运行时鱼种清单校验时丢弃了条目（读档结构校验无法识别未知鱼种/场景）：
    /// 覆盖原存档前先备份原文件（读档阶段已备份则复用），备份失败时禁止本次会话继续保存。
    /// </summary>
    private void ProtectDiscardedCompendium()
    {
        if (_inventoryStore == null)
            return;
        bool wasBlocked = !_inventoryStore.CanSave;
        if (_inventoryStore.ProtectCompendiumBeforeOverwrite(out bool createdBackup, out string? backupError))
        {
            if (createdBackup)
            {
                GD.PushWarning($"[Compendium] 首次保存前已备份原存档为 {_inventoryStore.BackupPath}（保留被忽略的图鉴记录）");
                SetNotice("图鉴有异常内容：已备份原文件");
            }
            return;
        }
        if (wasBlocked)
            return;
        GD.PushWarning($"[Compendium] 图鉴异常且备份失败，已保留原文件并停止自动保存：{backupError}（{_inventoryStore.Path}）");
        _blockedBannerText = "图鉴异常且备份失败：无法保存";
        RefreshBanner();
    }

    private static bool TryParseZone(string? zone, out FishZone result)
    {
        switch (zone)
        {
            case "near":
                result = FishZone.Near;
                return true;
            case "middle":
                result = FishZone.Middle;
                return true;
            case "far":
                result = FishZone.Far;
                return true;
            default:
                result = FishZone.Near;
                return false;
        }
    }

    /// <summary>先确认底图可用，再一起切换鱼池、岸边和环境动效。</summary>
    private bool ChangeScene(string id)
    {
        if (_gameplay?.Catalog == null || _compendium == null || !_compendium.IsUnlocked(id))
            return false;
        Texture2D? texture = GD.Load<Texture2D>(_gameplay.Catalog.GetScene(id).BackgroundPath);
        if (texture == null || texture.GetSize() != SceneRect.Size)
        {
            SetNotice("钓场背景加载失败", 3f);
            return false;
        }
        if (!_gameplay.TrySwitchScene(id, _compendium))
            return false;
        _bank.Texture = texture;
        _effects?.SetScene(id, texture);
        GD.Print($"[Game] 进入钓场：{SceneDisplayName(id)}");
        return true;
    }

    private string SceneDisplayName(string sceneId) =>
        _gameplay?.Catalog?.TryGetScene(sceneId, out SceneCatalog? scene) == true ? scene.DisplayName : sceneId;

    /// <summary>
    /// 钓鱼成功后统一处理：鱼篓入库、本地图鉴纪录/解锁、分区保底同步，再按存档守卫策略保存一次。
    /// 鱼篓堆叠已满时仍记录图鉴。
    /// </summary>
    private void OnFishCaught(FishCatch fish)
    {
        _baitPreview = null;
        // 收鱼动画结束后才展示本次进度，每次钓获都要清空上次结果。
        _discovery = null;
        bool inventoryChanged = false;
        bool compendiumChanged = false;
        try
        {
            InventoryItem stack = _inventory.Add(InventoryItem.FromCatch(fish));
            inventoryChanged = true;
            GD.Print($"[Inventory] 入库：{fish.Name}（{fish.Quality}）×1 → 该格 ×{stack.Count}；共 {_inventory.TotalCount} 条，价值 {_inventory.TotalValue} 金币");
        }
        catch (InvalidOperationException)
        {
            GD.PushWarning($"[Inventory] 入库失败：{fish.Name}（{fish.Quality}）所在格数量已达上限 {InventoryLimits.MaxStackCount}");
            SetNotice("该格数量已达上限，无法入库");
        }
        catch (Exception ex)
        {
            GD.PushError($"[Inventory] 入库失败：{ex.Message}");
        }

        if (_compendium != null && _gameplay != null)
        {
            CastSnapshot? snapshot = _gameplay.LastCatchSnapshot;
            string sceneId = snapshot?.SceneId ?? _gameplay.CurrentSceneId;
            try
            {
                CompendiumUpdate update = _compendium.RecordCatch(sceneId, fish.Id, fish.Quality, fish.LengthCm);
                compendiumChanged = true;
                if (snapshot is { } cast)
                    _compendium.SetDuplicateCount(cast.SceneId, cast.Zone,
                        _gameplay.DuplicateCount(cast.SceneId, cast.Zone));
                string sceneName = SceneDisplayName(sceneId);
                SceneProgress progress = _compendium.GetProgress(sceneId);
                CollectionProgress overall = _compendium.GetOverallProgress();
                bool showProgressCard = update.NewDiscovery || update.NewlyUnlockedScenes.Count > 0
                    || update.NewIridiumCompletion || update.AllScenesCompleted;
                if (showProgressCard)
                {
                    string unlocked = string.Join("、", update.NewlyUnlockedScenes.Select(SceneDisplayName));
                    _discovery = new DiscoverySummary(update.NewDiscovery, sceneName, progress, unlocked,
                        update.NewIridiumCompletion, update.AllScenesCompleted, overall.Discovered, overall.Total);
                    if (unlocked.Length > 0)
                        GD.Print($"[Compendium] 解锁钓场：{unlocked}（{sceneName} {progress.Discovered}/{progress.Total}）");
                    if (update.NewDiscovery && progress.Completed)
                        GD.Print($"[Compendium] 场景图鉴集齐：{sceneName}（{progress.Discovered}/{progress.Total}）");
                    if (update.NewIridiumCompletion)
                        GD.Print($"[Compendium] 全铱星达成：{sceneName}（铱星 {progress.IridiumCount}/{progress.IridiumTotal}）");
                    if (update.AllScenesCompleted)
                        GD.Print($"[Compendium] 三场景图鉴完成：{overall.Discovered}/{overall.Total}");
                }
                if (update.NewDiscovery)
                {
                    GD.Print($"[Compendium] 首次发现：{sceneName}/{fish.Name}（{update.BestQuality}，长度 {fish.LengthCm}cm）");
                }
                else if (update.NewRecord)
                {
                    string lengthText = fish.LengthCm > 0 ? $" 最大长度 {update.MaxLengthCm}cm" : "";
                    SetNotice($"新纪录：{fish.Name} {update.BestQuality}{lengthText}");
                    GD.Print($"[Compendium] 纪录刷新：{sceneName}/{fish.Name} 累计 {update.Count} 条，最长 {update.MaxLengthCm}cm，最高 {update.BestQuality}");
                }
                else
                {
                    GD.Print($"[Compendium] 重复钓获：{sceneName}/{fish.Name} 累计 {update.Count} 条，最长 {update.MaxLengthCm}cm，最高 {update.BestQuality}");
                }
            }
            catch (Exception ex)
            {
                GD.PushWarning($"[Compendium] 图鉴更新失败：{ex.Message}");
            }
        }

        if (inventoryChanged || compendiumChanged)
            SaveInventory(inventoryChanged ? "入库" : "图鉴");
    }

    /// <summary>只在出没条件、道具或渔获变化时重新检查，避免每帧构造鱼池。</summary>
    private void UpdateBaitPreview(FishingGameplay game)
    {
        string id = game.Bait;
        int count = _inventory.Gear.Count(id);
        var key = (id, game.CurrentSceneId, game.Clock.Condition, count);
        if (_baitPreview == key)
            return;
        _baitPreview = key;
        _hud.SetBait(id == "" ? null : game.DescribeBait(id), count);
    }

    /// <summary>已抛出的竿保留原装备，禁止保存时暂停耗饵。</summary>
    private void SyncGear()
    {
        if (_gameplay == null)
            return;
        _gameplay.Session.EquipRod(_inventory.Rod);
        _gameplay.Session.FloatLevel = _inventory.Gear.FloatLevel;
        _gameplay.Bait = _inventoryStore?.CanSave == true ? _inventory.Gear.Active : "";
    }

    /// <summary>松手抽鱼后立即保存，收竿或跑鱼不返还鱼饵。</summary>
    private void OnBaitConsumed(string id)
    {
        if (!_inventory.TryConsumeBait(id))
            return;
        SyncGear();
        SaveInventory("使用鱼饵");
        if (_inventory.Gear.Active == "")
            SetNotice("鱼饵已用完，下一竿将空钩");
    }

    /// <summary>金币与装备同次保存，沿用鱼篓的失败重试机制。</summary>
    private void OnOrder(RodShopView.Order order)
    {
        if (_inventoryStore?.CanSave != true || _gameplay?.Catalog is not { } catalog)
            return;
        bool success = order.Kind switch
        {
            RodShopView.ActionKind.Rod => _inventory.TryUpgradeRod(order.Id),
            RodShopView.ActionKind.Float => _inventory.TryUpgradeFloat(order.Level),
            RodShopView.ActionKind.Bait => _inventory.TryBuyBait(order.Id, catalog),
            RodShopView.ActionKind.Equip => _inventory.TryEquipBait(order.Id),
            _ => false
        };
        if (!success)
            return;
        _sound.Play(order.Kind == RodShopView.ActionKind.Equip ? SoundCue.Latch : SoundCue.Coins);
        SyncGear();
        SaveInventory("渔具商店");
        // 鱼饵状态由主界面直接显示，购买时自动装备也无需横幅。
        string? name = order.Kind switch
        {
            RodShopView.ActionKind.Rod => FishingRods.Find(order.Id)!.Name,
            RodShopView.ActionKind.Float => Tackle.Floats[order.Level].Name,
            _ => null
        };
        if (name != null)
            SetNotice($"已装备{name}，下一竿生效");
    }

    /// <summary>单独出售选中格子的 1 条鱼，立即存档并刷新面板；金币达到上限时保持原状态并提示。</summary>
    private void OnSellOneRequested(InventoryItem item)
    {
        if (!_inventory.Sell(item.Category, item.ItemId, item.Quality, 1, out long gained))
        {
            SetNotice("无法出售：金币已达上限");
            return;
        }
        _sound.Play(SoundCue.Coins);
        SaveInventory("出售");
        _inventoryView.Refresh(_inventory.Items, _inventory.Gold);
        GD.Print($"[Inventory] 出售：{item.DisplayName}（{item.Quality}）×1 → +{gained} 金币，持有 {_inventory.Gold} 金币");
    }

    /// <summary>出售选中格子的全部数量，立即存档并刷新面板；金币达到上限时保持原状态并提示。</summary>
    private void OnSellStackRequested(InventoryItem item)
    {
        int count = item.Count;
        if (!_inventory.Sell(item.Category, item.ItemId, item.Quality, count, out long gained))
        {
            SetNotice("无法出售：金币已达上限");
            return;
        }
        _sound.Play(SoundCue.Coins);
        SaveInventory("出售");
        _inventoryView.Refresh(_inventory.Items, _inventory.Gold);
        GD.Print($"[Inventory] 出售：{item.DisplayName}（{item.Quality}）×{count} → +{gained} 金币，持有 {_inventory.Gold} 金币");
    }

    /// <summary>切换选中格子的收藏锁定，立即存档并刷新面板。</summary>
    private void OnToggleLockRequested(InventoryItem item)
    {
        bool locked = !item.Locked;
        if (!_inventory.SetLocked(item.Category, item.ItemId, item.Quality, locked))
            return;
        _sound.Play(SoundCue.Latch);
        SaveInventory(locked ? "锁定" : "解锁");
        _inventoryView.Refresh(_inventory.Items, _inventory.Gold);
        GD.Print($"[Inventory] {(locked ? "锁定" : "解锁")}：{item.DisplayName}（{item.Quality}）");
    }

    /// <summary>确认后一键出售全部未锁定鱼，立即存档并刷新面板；金币达到上限时保持原状态并提示。</summary>
    private void OnSellAllRequested()
    {
        long count = _inventory.SellableCount;
        if (count <= 0)
            return;
        if (!_inventory.TrySellAllUnlocked(out long gained))
        {
            SetNotice("无法出售：金币已达上限");
            return;
        }
        _sound.Play(SoundCue.Coins);
        SaveInventory("一键出售");
        _inventoryView.Refresh(_inventory.Items, _inventory.Gold);
        GD.Print($"[Inventory] 一键出售：{count} 条 → +{gained} 金币，持有 {_inventory.Gold} 金币");
    }

    /// <summary>
    /// 出售/锁定/入库后的统一存档入口：成功则清除待保存状态；失败时记录待保存状态并安排重试，
    /// 界面顶部显示“尚未保存”，内存状态照常生效。
    /// </summary>
    private void SaveInventory(string action)
    {
        if (_saveSession == null)
        {
            GD.PushWarning($"[Inventory] 存档保存失败：存档未初始化（{action}）");
            RefreshBanner();
            return;
        }
        if (_saveSession.Save(_inventory.Items, _inventory.Gold, action, _compendium?.ExportSave(), _inventory.Rod, _inventory.Gear))
        {
            RefreshBanner();
            return;
        }
        GD.PushWarning($"[Inventory] 存档保存失败（{action}）：{_saveSession.LastError}");
        RefreshBanner();
    }

    /// <summary>立即重试待保存内容；返回是否已无待保存数据（成功或本来就没有）。</summary>
    private bool RetryPendingSave()
    {
        if (_saveSession == null || !_saveSession.HasPendingSave)
            return true;
        SaveRetryResult result = _saveSession.Retry(_inventory.Items, _inventory.Gold, _compendium?.ExportSave(), _inventory.Rod, _inventory.Gear);
        if (result == SaveRetryResult.Succeeded)
        {
            GD.Print($"[Inventory] 存档补存成功：{_inventory.SlotCount} 格，共 {_inventory.TotalCount} 条，持有 {_inventory.Gold} 金币");
            RefreshBanner();
            return true;
        }
        if (result == SaveRetryResult.Failed)
        {
            GD.PushWarning($"[Inventory] 存档补存失败：{_saveSession.LastError}");
            RefreshBanner();
        }
        return false;
    }

    /// <summary>每帧推进提示计时与补存重试计时（退避 2s→4s→8s→10s）。</summary>
    private void UpdateSaveTimers(float dt)
    {
        if (_noticeTimer > 0f && _expanded)
        {
            _noticeTimer = Mathf.Max(0f, _noticeTimer - dt);
            if (_noticeTimer <= 0f)
                _noticeText = "";
        }

        if (_saveSession is { HasPendingSave: true })
        {
            // 只有真正到达重试时间才构造图鉴快照，避免待保存期间每帧深拷贝全部纪录。
            bool retryDue = _saveSession.RetryTimer <= Mathf.Max(0f, dt);
            SaveRetryResult retry = _saveSession.Tick(dt, _inventory.Items, _inventory.Gold,
                retryDue ? _compendium?.ExportSave() : null, _inventory.Rod, _inventory.Gear);
            if (retry == SaveRetryResult.Succeeded)
            {
                GD.Print($"[Inventory] 存档补存成功：{_inventory.SlotCount} 格，共 {_inventory.TotalCount} 条，持有 {_inventory.Gold} 金币");
                if (_quitDialogOpen)
                {
                    QuitNow();
                    return;
                }
            }
        }
        RefreshBanner();
    }

    /// <summary>设置一条临时提示（默认展示 10 秒，收起悬浮球期间暂停计时）。</summary>
    private void SetNotice(string text, float seconds = NoticeSeconds)
    {
        _noticeText = text;
        _noticeTimer = seconds;
        RefreshBanner();
    }

    /// <summary>刷新顶部横幅：待保存/存档不可写状态优先，其次是临时提示。</summary>
    private void RefreshBanner()
    {
        if (_banner == null || _bannerLabel == null)
            return;
        string text = "";
        if (_saveSession is { HasPendingSave: true })
            text = _saveSession.IsBlocked ? "尚未保存：存档无法写入" : "尚未保存，正在重试…";
        else if (_saveSession is { IsBlocked: true })
            text = string.IsNullOrEmpty(_blockedBannerText) ? "存档未载入：本次无法保存" : _blockedBannerText;
        else if (_noticeTimer > 0f && !string.IsNullOrEmpty(_noticeText))
            text = _noticeText;

        bool visible = text.Length > 0;
        if (_bannerLabel.Text != text)
            _bannerLabel.Text = text;
        if (_banner.Visible != visible)
            _banner.Visible = visible;
    }

    /// <summary>托盘退出：有未保存进度时先立即补存一次；仍失败则展开界面弹出确认框，避免玩家误以为已保存。</summary>
    private void OnQuitRequested()
    {
        if (_quitDialogOpen)
            return;
        if (_saveSession is { HasPendingSave: true })
        {
            if (RetryPendingSave())
            {
                QuitNow();
                return;
            }
            OpenQuitDialog();
            return;
        }
        QuitNow();
    }

    private void QuitNow()
    {
        _forceQuit = true;
        _quitDialogOpen = false;
        if (_quitDialogLayer != null)
            _quitDialogLayer.Visible = false;
        GetTree().Quit();
    }

    private void OpenQuitDialog()
    {
        if (!_expanded)
            SetExpanded(true);
        _quitDialogOpen = true;
        if (_quitDialogLayer != null)
            _quitDialogLayer.Visible = true;
        if (_quitDialogMessage != null)
            _quitDialogMessage.Text = "退出将丢失本次未保存的进度";
        if (_quitDialogHint != null)
            _quitDialogHint.Text = "可重试保存，或取消退出后继续游戏";
        ClearQuitDialogHovers();
    }

    private void CloseQuitDialog()
    {
        _quitDialogOpen = false;
        if (_quitDialogLayer != null)
            _quitDialogLayer.Visible = false;
        ClearQuitDialogHovers();
        // 关闭弹窗时仍按住的鼠标不能延续为场景点击（开始蓄力/抬竿）。
        _gameplay?.SyncPointerBaseline();
    }

    private void UpdateQuitDialog(bool hasCursor, Vector2 cursor, bool pressed, bool escapePressed)
    {
        // 弹窗期间钓鱼状态机冻结：每帧同步主按钮基线，取消/ESC 关闭后的按住或松开不会被误判成新的场景点击。
        _gameplay?.SyncPointerBaseline();
        if (escapePressed)
        {
            CloseQuitDialog();
            return;
        }
        if (hasCursor)
            UpdateQuitDialogHover(cursor);
        else
            ClearQuitDialogHovers();
        if (!pressed || !hasCursor)
            return;

        if (QuitCancelRect.HasPoint(cursor))
        {
            CloseQuitDialog();
        }
        else if (QuitRetryRect.HasPoint(cursor))
        {
            if (RetryPendingSave())
                QuitNow();
            else if (_quitDialogHint != null)
                _quitDialogHint.Text = "保存仍失败，请稍后重试";
        }
        else if (QuitForceRect.HasPoint(cursor))
        {
            QuitNow();
        }
    }

    private void UpdateQuitDialogHover(Vector2 cursor)
    {
        SetDialogButtonHover(_quitCancelButton, QuitCancelRect.HasPoint(cursor));
        SetDialogButtonHover(_quitRetryButton, QuitRetryRect.HasPoint(cursor));
        SetDialogButtonHover(_quitForceButton, QuitForceRect.HasPoint(cursor));
    }

    private void ClearQuitDialogHovers()
    {
        SetDialogButtonHover(_quitCancelButton, false);
        SetDialogButtonHover(_quitRetryButton, false);
        SetDialogButtonHover(_quitForceButton, false);
    }

    /// <summary>收起时点击悬浮球展开主界面（只认在球上开始的按下）；展开后光标离开主界面并超过宽限时间才收起。</summary>
    private void UpdatePresence(float delta, bool pressed)
    {
        if (_desktop == null)
            return;

        bool hasCursor = _desktop.TryGetCursorLogical(out Vector2 cursor);
        if (!_expanded)
        {
            _leaveTimer = 0;
            if (_ballWasDragged)
            {
                if (_desktop.IsDragging)
                    return;

                // 拖动结束后仍保持悬浮球，避免松开鼠标的瞬间误展开主界面。
                _ballWasDragged = false;
                return;
            }

            if (_ballPressPending)
            {
                if (_desktop.IsPrimaryButtonDown())
                {
                    if (_desktop.TryGetCursorScreen(out Vector2I currentScreen)
                        && currentScreen.DistanceTo(_ballPressScreen) >= BallDragThresholdPx)
                    {
                        _ballPressPending = false;
                        _ballWasDragged = true;
                        _desktop.BeginDrag();
                    }
                    return;
                }

                _ballPressPending = false;
                if (hasCursor && BallRect.HasPoint(cursor))
                {
                    _ballScreenAnchor = _ballPressScreen;
                    _restoreBallAnchor = true;
                    _desktop.CenterWindowOnLogicalPoint(BallCenter);
                    SetExpanded(true);
                }
                return;
            }

            // 只认“在球上出现新的按下”：在其他窗口按住鼠标经过悬浮球时，pressed 为 false，不会触发拖动或展开
            if (pressed && hasCursor && BallRect.HasPoint(cursor)
                && _desktop.TryGetCursorScreen(out _ballPressScreen))
                _ballPressPending = true;
            return;
        }

        // 拖动把手时窗口跟随光标，暂时越界不收起；无原生光标（headless）时保持现状
        if (!hasCursor || _desktop.IsDragging)
        {
            if (_desktop.IsDragging)
                _restoreBallAnchor = false;
            _leaveTimer = 0;
            return;
        }

        if (MainBounds.HasPoint(cursor))
        {
            _leaveTimer = 0;
            return;
        }

        _leaveTimer += delta;
        if (_leaveTimer >= LeaveGraceSeconds)
            SetExpanded(false);
    }

    /// <summary>只切换窗口形态，保留页面和浏览位置。</summary>
    private void SetExpanded(bool expanded)
    {
        if (_expanded == expanded)
            return;

        ApplyMode(expanded);

        if (!expanded)
        {
            _inventoryView.HandleRelease();
            _inventoryView.ClearHover();
            _compendiumView.HandleRelease();
            _compendiumView.ClearHover();
        }
        else if (_shop.Visible && _gameplay != null)
        {
            _shop.RefreshConditions(_gameplay.Clock.Condition, _gameplay.DescribeBait);
        }

        // 先切回悬浮球轮廓再回锚点：夹取按当前轮廓计算，若仍按主界面轮廓夹取，贴边的球会回不到按下位置
        if (!expanded && _restoreBallAnchor && _desktop != null)
        {
            _desktop.MoveLogicalPointToScreen(BallCenter, _ballScreenAnchor);
            _restoreBallAnchor = false;
        }

        GD.Print(expanded ? "[Ball] 展开主界面" : "[Ball] 鼠标离开，收起为悬浮球");
    }

    /// <summary>两种形态共用同一窗口：只切换轮廓（球圆 / 场景）与可见节点；轮廓切换后按新轮廓重新夹取，贴边时窗口会挪动以保证可见部分不出屏。</summary>
    private void ApplyMode(bool expanded)
    {
        _expanded = expanded;
        _leaveTimer = 0;
        _mainUi.Visible = expanded;
        _ball.Visible = !expanded;
        _desktop?.SetRegions(expanded ? MainRegions : BallRegions);
    }

    /// <summary>启动时显示与主界面等大的黑底启动页（轮廓同主界面），到时间后收起为悬浮球。</summary>
    private void BeginSplash()
    {
        _splashUntilMsec = Time.GetTicksMsec() + SplashDurationMs;
        _mainUi.Visible = false;
        _ball.Visible = false;
        _splashLayer.Visible = true;
        _desktop?.SetRegions(MainRegions);
    }

    private void UpdateSplash()
    {
        if (Time.GetTicksMsec() < _splashUntilMsec)
            return;

        _splashUntilMsec = 0;
        _splashLayer.Visible = false;
        ApplyMode(expanded: false);
        _gameplay?.SyncPointerBaseline();
        GD.Print("[Splash] 启动画面结束，显示悬浮球");
    }

    /// <summary>鱼线和浮标使用同一帧的竿尖及浮标坐标。</summary>
    private void UpdateView(float delta)
    {
        if (_desktop == null || _gameplay == null || _bobber == null
            || _line == null || _powerBar == null || _gauge == null || _effects == null)
            return;

        if (_gameplay.Session == null)
            return;

        FishingSession s = _gameplay.Session;
        _ball.Sync(delta, s);
        if (_ball.State != _lastBallState)
        {
            _lastBallState = _ball.State;
            GD.Print($"[Ball] 状态={FloatingBallView.Describe(_ball.State)}");
        }

        float distance = (float)s.CastDistanceT;
        Vector2 anchor = new(CastXLocal(distance), BobberLaneYLocal);
        Texture2D? catchTexture = null;
        if (s.Catch is { } catchData)
        {
            if (_catchTexturePath != catchData.SpritePath)
            {
                _catchTexturePath = catchData.SpritePath;
                _catchTexture = GD.Load<Texture2D>(catchData.SpritePath);
            }
            catchTexture = _catchTexture;
        }
        FishingClock clock = _gameplay.Clock;
        bool rain = clock.State.Weather == FishingWeather.Rain;
        if (_expanded)
        {
            _effects.UpdateWeather((float)(clock.ExactMinute / 60), rain, delta);
        }
        _effects.Sync(delta, s, anchor, catchTexture);
        _settlement.SetResult(s, _effects.IsCatchSettlementReady, _discovery);
        if (_cues.Update(s, _effects.IsCatchSettlementReady, _discovery.HasValue) is { } cue)
            _sound.Play(cue, _expanded, (float)s.LastCastPower);

        _sound.SyncAmbience(delta, _gameplay.CurrentSceneId, rain, _expanded, PanelOpen);
        if (_musicEnabled && _sound.Mode == SoundMode.All)
            _music.Sync(delta, _gameplay.CurrentSceneId, _expanded, PanelOpen,
                s.Phase == FishingPhase.Bite || s.IsTelegraphing);
        bool browsing = Browsing;
        if (browsing != _wasBrowsing)
        {
            _wasBrowsing = browsing;
            _sound.Play(browsing ? SoundCue.Open : SoundCue.Close, _expanded);
        }
        UpdatePowerBar(_powerBar, s);
        _hud.Visible = _expanded && !PanelOpen;
        if (_hud.Visible)
            UpdateBaitPreview(_gameplay);

        _gauge.Visible = s.Phase == FishingPhase.Fighting;
        if (_gauge.Visible)
            _gauge.SetState(s.Progress, s.BarCenter, s.BarHalfHeight, s.FishPosition, s.IsOverlap, s.IsTelegraphing);

        _bobber.Visible = _line.Visible = _effects.BobberPosition.HasValue;
        if (_effects.BobberPosition is Vector2 position)
        {
            // 收竿动画也沿用松手时的外观，避免中途升级导致浮漂突然变样。
            _bobber.Texture = _floatTextures[s.CastFloatLevel];
            _bobber.Position = (SceneRect.Position + position - BobberWaterline).Round();
            SetLine(SceneRect.Position + _effects.RodTip, _bobber.Position + Vector2.Right * BobberWaterline.X);
        }
    }

    /// <summary>松开后短暂保留锁定值。跨过落水时刻继续淡出，收杆或起钩立即结束。</summary>
    private static void UpdatePowerBar(CastPowerBar bar, FishingSession s)
    {
        float elapsed = s.Phase switch
        {
            FishingPhase.Charging => 0f,
            FishingPhase.Casting => (float)s.PhaseTimeSeconds,
            FishingPhase.Waiting => (float)(s.CastFlightSeconds + s.PhaseTimeSeconds),
            _ => float.PositiveInfinity,
        };

        bar.Visible = elapsed < PowerHoldSeconds + PowerFadeSeconds;
        if (!bar.Visible)
            return;

        float opacity = 1f - Mathf.SmoothStep(PowerHoldSeconds, PowerHoldSeconds + PowerFadeSeconds, elapsed);
        bar.Modulate = new Color(1, 1, 1, opacity);
        bar.SetPower(s.Phase == FishingPhase.Charging ? s.ChargePower : s.LastCastPower);
    }

    /// <summary>距离越大，落点越靠左。</summary>
    private static float CastXLocal(float distanceT)
    {
        return Mathf.Lerp(CastNearXLocal, CastFarXLocal, Mathf.Clamp(distanceT, 0f, 1f));
    }

    /// <summary>用微垂的鱼线连接活动竿尖和浮标。</summary>
    private void SetLine(Vector2 from, Vector2 to)
    {
        if (_line == null)
            return;

        float sag = Mathf.Min(7f, Mathf.Abs(from.X - to.X) * 0.1f);
        for (int i = 0; i < _linePoints.Length; i++)
        {
            float t = (float)i / (_linePoints.Length - 1);
            _linePoints[i] = from.Lerp(to, t) + Vector2.Down * (4f * sag * t * (1f - t));
        }
        _line.Points = _linePoints;
    }

    /// <summary>保留把手与场景两块区域的输入边界，所有装饰均忽略鼠标事件；主界面节点统一挂在 MainUi 下便于整体收起。</summary>
    private void BuildUi()
    {
        TextureFilter = TextureFilterEnum.Nearest;
        _mainUi = new Control { Name = "MainUi", MouseFilter = MouseFilterEnum.Ignore };
        AddChild(_mainUi);
        _mainUi.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        _bank = AddArt("Scene", "bank", SceneRect, MouseFilterEnum.Stop);
        _effects = new PondEffectsView
        {
            Name = "PondEffects", Position = SceneRect.Position, Size = SceneRect.Size,
            MouseFilter = MouseFilterEnum.Ignore, ClipContents = true,
        };
        _mainUi.AddChild(_effects);
        _effects.AttachLighting(_bank);
        _line = new Line2D
        {
            Name = "FishingLine", Width = 1f, DefaultColor = new Color("fffbe5ec"),
            Antialiased = true, Visible = false,
        };
        _mainUi.AddChild(_line);
        _floatTextures = Tackle.Floats.Select(tier =>
            GD.Load<Texture2D>($"res://assets/art/spring/{tier.Asset}.png")).ToArray();
        _bobber = new TextureRect
        {
            Name = "Bobber", Texture = _floatTextures[0], Size = BobberSize,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _mainUi.AddChild(_bobber);
        _bobber.Visible = false;
        AddArt("SceneFrame", "frame", SceneRect);

        _gauge = new FightGaugeView
        {
            Name = "FightGauge", Position = SceneRect.Position + new Vector2(219, 44),
            Size = new Vector2(40, 120),
            MouseFilter = MouseFilterEnum.Ignore, Visible = false,
        };
        _mainUi.AddChild(_gauge);
        _powerBar = new CastPowerBar
        {
            Name = "CastPowerBar", Position = SceneRect.Position + new Vector2(175, 82),
            Size = new Vector2(60, 11),
            MouseFilter = MouseFilterEnum.Ignore, Visible = false,
        };
        _mainUi.AddChild(_powerBar);

        _hud = new FishingHud { Name = "FishingHud", Size = SceneRect.Size, MouseFilter = MouseFilterEnum.Ignore };
        _mainUi.AddChild(_hud);

        _settlement = new FishingSettlementView
        {
            Name = "FishingSettlement",
            Position = SceneRect.Position,
            Size = SceneRect.Size,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _mainUi.AddChild(_settlement);

        _inventoryView = new InventoryView
        {
            Name = "InventoryView",
            Position = SceneRect.Position,
            Size = SceneRect.Size,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _inventoryView.SellOneRequested += OnSellOneRequested;
        _inventoryView.SellStackRequested += OnSellStackRequested;
        _inventoryView.ToggleLockRequested += OnToggleLockRequested;
        _inventoryView.SellAllRequested += OnSellAllRequested;
        _mainUi.AddChild(_inventoryView);

        _compendiumView = new CompendiumView
        {
            Name = "CompendiumView",
            Position = SceneRect.Position,
            Size = SceneRect.Size,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _compendiumView.EntryReadRequested += OnCompendiumEntryReadRequested;
        _mainUi.AddChild(_compendiumView);
        _mainUi.AddChild(_picker);
        _mainUi.AddChild(_shop);

        BuildSaveBanner();
        BuildQuitDialog();
        BuildSplash();
    }

    /// <summary>启动画面：黑色背景铺满主界面大小，启动徽标图居中；展示期间窗口轮廓与主界面一致。</summary>
    private void BuildSplash()
    {
        _splashLayer = new Control
        {
            Name = "SplashLayer",
            Position = SceneRect.Position,
            Size = SceneRect.Size,
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false,
        };
        AddChild(_splashLayer);

        var background = new ColorRect
        {
            Name = "Background",
            Position = Vector2.Zero,
            Size = SceneRect.Size,
            Color = Colors.Black,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _splashLayer.AddChild(background);

        var logo = new TextureRect
        {
            Name = "BootSplash",
            Texture = GD.Load<Texture2D>("res://assets/art/spring/boot-splash.png"),
            Position = Vector2.Zero,
            Size = SceneRect.Size,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _splashLayer.AddChild(logo);
    }

    /// <summary>顶部保存/存档状态横幅：显示“尚未保存”、存档无法写入或读档异常备份提示，不拦截鼠标。</summary>
    private void BuildSaveBanner()
    {
        var style = new StyleBoxFlat
        {
            BgColor = new Color("171b2af2"),
            BorderColor = new Color("c47a52"),
            BorderWidthLeft = 1,
            BorderWidthRight = 1,
            BorderWidthTop = 1,
            BorderWidthBottom = 1,
        };
        _banner = new Panel
        {
            Name = "SaveBanner",
            Position = BannerRect.Position,
            Size = BannerRect.Size,
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false,
        };
        _banner.AddThemeStyleboxOverride("panel", style);
        _mainUi.AddChild(_banner);

        var label = new Label
        {
            Position = Vector2.Zero,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _banner.AddChild(label);
        label.AddThemeFontSizeOverride("font_size", 9);
        label.AddThemeColorOverride("font_color", new Color("ffd08a"));
        label.AddThemeColorOverride("font_shadow_color", new Color("0b1020d9"));
        label.AddThemeConstantOverride("shadow_offset_x", 1);
        label.AddThemeConstantOverride("shadow_offset_y", 1);
        label.Size = BannerRect.Size;
        _bannerLabel = label;
        RefreshBanner();
    }

    /// <summary>退出前仍有未保存进度时的确认框：重试保存 / 取消退出 / 仍然退出。</summary>
    private void BuildQuitDialog()
    {
        _quitDialogLayer = new Control
        {
            Name = "QuitDialogLayer",
            Position = Vector2.Zero,
            Size = SceneRect.Size,
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false,
        };
        _mainUi.AddChild(_quitDialogLayer);

        var dim = new ColorRect
        {
            Position = Vector2.Zero,
            Size = SceneRect.Size,
            Color = new Color("091723d8"),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _quitDialogLayer.AddChild(dim);

        var dialog = new Panel
        {
            Name = "QuitDialog",
            Position = QuitDialogRect.Position,
            Size = QuitDialogRect.Size,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        var style = new StyleBoxFlat
        {
            BgColor = new Color("171b2af8"),
            BorderColor = new Color("8c5b4d"),
            BorderWidthLeft = 2,
            BorderWidthRight = 2,
            BorderWidthTop = 2,
            BorderWidthBottom = 2,
            ShadowColor = new Color("0b101bcc"),
            ShadowSize = 2,
            ShadowOffset = new Vector2(2, 3),
        };
        dialog.AddThemeStyleboxOverride("panel", style);
        _quitDialogLayer.AddChild(dialog);

        AddLabel(dialog, "存档尚未保存", 12, new Color("fff0bd"), new Rect2(0, 8, QuitDialogRect.Size.X, 18));
        _quitDialogMessage = AddLabel(dialog, "退出将丢失本次未保存的进度", 10, new Color("b8c7bd"),
            new Rect2(0, 30, QuitDialogRect.Size.X, 14));
        _quitDialogHint = AddLabel(dialog, "可重试保存，或取消退出后继续游戏", 9, new Color("f6b957"),
            new Rect2(0, 48, QuitDialogRect.Size.X, 14));
        _quitDialogHint.AutowrapMode = TextServer.AutowrapMode.WordSmart;

        _quitCancelButton = CreateDialogButton(_quitDialogLayer, QuitCancelRect, "取消");
        _quitRetryButton = CreateDialogButton(_quitDialogLayer, QuitRetryRect, "重试保存");
        _quitForceButton = CreateDialogButton(_quitDialogLayer, QuitForceRect, "仍然退出", danger: true);
    }

    private static DialogButton CreateDialogButton(Control parent, Rect2 rect, string text, bool danger = false)
    {
        var style = new StyleBoxFlat
        {
            BorderWidthLeft = 1,
            BorderWidthRight = 1,
            BorderWidthTop = 1,
            BorderWidthBottom = 1,
        };
        var panel = new Panel
        {
            Name = "Button",
            Position = rect.Position,
            Size = rect.Size,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        panel.AddThemeStyleboxOverride("panel", style);
        parent.AddChild(panel);

        var label = new Label
        {
            Position = Vector2.Zero,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
            Text = text,
        };
        panel.AddChild(label);
        label.AddThemeFontSizeOverride("font_size", 9);
        label.AddThemeColorOverride("font_shadow_color", new Color("0b1020d9"));
        label.AddThemeConstantOverride("shadow_offset_x", 1);
        label.AddThemeConstantOverride("shadow_offset_y", 1);
        label.Size = rect.Size;

        var button = new DialogButton { Panel = panel, Style = style, Label = label, Danger = danger };
        ApplyDialogButtonStyle(button);
        return button;
    }

    private static void ApplyDialogButtonStyle(DialogButton button)
    {
        if (button.Hover)
        {
            button.Style.BgColor = new Color("3a2c44");
            button.Style.BorderColor = button.Danger ? new Color("ff9b7a") : new Color("f6b957");
            button.Label.AddThemeColorOverride("font_color", new Color("fff0bd"));
            return;
        }
        button.Style.BgColor = new Color("171b2af0");
        button.Style.BorderColor = button.Danger ? new Color("b35a4a") : new Color("8c5b4d");
        button.Label.AddThemeColorOverride("font_color", button.Danger ? new Color("ff9b7a") : new Color("fff0bd"));
    }

    private static void SetDialogButtonHover(DialogButton? button, bool hover)
    {
        if (button == null || button.Hover == hover)
            return;
        button.Hover = hover;
        ApplyDialogButtonStyle(button);
    }

    /// <summary>使用原始像素尺寸叠放场景和木牌。</summary>
    private TextureRect AddArt(string name, string asset, Rect2 rect, MouseFilterEnum mouse = MouseFilterEnum.Ignore)
    {
        var layer = new TextureRect
        {
            Name = name, Texture = GD.Load<Texture2D>($"res://assets/art/spring/{asset}.png"),
            Position = rect.Position, Size = rect.Size, MouseFilter = mouse,
        };
        _mainUi.AddChild(layer);
        return layer;
    }

    /// <summary>创建界面文字，统一使用场景的像素色。</summary>
    private static Label AddLabel(Control parent, string text, int fontSize, Color color, Rect2 rect)
    {
        var label = new Label
        {
            Position = rect.Position,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
            Text = text,
        };
        parent.AddChild(label);
        label.AddThemeFontSizeOverride("font_size", fontSize);
        label.AddThemeColorOverride("font_color", color);
        // 字号覆盖并加入场景树后再设置 Size，避免 Label 按默认 16 号字的最小高度把尺寸撑大
        label.Size = rect.Size;
        return label;
    }

    /// <summary>退出确认框里的像素按钮（Panel + Label，按悬停换色）。</summary>
    private sealed class DialogButton
    {
        public Panel Panel = null!;
        public StyleBoxFlat Style = null!;
        public Label Label = null!;
        public bool Hover;
        public bool Danger;
    }
}
