using System;
using System.Collections.Generic;
using System.Linq;
using FinTale.Desktop;
using FinTale.Fishing;
using Godot;

namespace FinTale.Gameplay;

/// <summary>把场景内的按下和全局松开交给钓鱼会话，避免拖出窗口后卡在蓄力状态；收起为悬浮球时不接收输入。</summary>
public partial class FishingGameplay : Node
{
    private const string DefaultSceneId = "river";

    private const string ClockPath = "user://fishing-clock.cfg";
    public FishingClock Clock { get; private set; } = null!;
    private double _checkpointSeconds;
    private Rect2 _sceneRect;
    private DesktopWindow? _desktop;
    private FishingSession? _session;
    private FishCatchPool? _pool;
    private CastSnapshot? _activeSnapshot;
    private bool _prevPrimaryDown;
    private FishingPhase _lastLoggedPhase = FishingPhase.Idle;
    private FailureReason _lastLoggedFailure = FailureReason.None;

    public string Bait { get; set; } = "";
    public event Action<string>? BaitConsumed;

    public FishingSession Session => _session!;

    /// <summary>下一竿使用的场景。</summary>
    public string CurrentSceneId => _pool?.SceneId ?? DefaultSceneId;

    /// <summary>仅收竿后允许换场，确保本竿结算与松手时所在场景一致。</summary>
    public bool TrySwitchScene(string sceneId, FinTale.Collection.CompendiumService book)
    {
        if (_pool == null || _session?.Phase != FishingPhase.Idle || !book.TrySetLastScene(sceneId))
            return false;
        _pool.SwitchScene(sceneId);
        _activeSnapshot = null;
        return true;
    }

    /// <summary>全部鱼种与场景的运行时清单（图鉴、抽取与品质共用）；加载失败时为 null。</summary>
    public FishCatalog? Catalog { get; private set; }

    /// <summary>最近一次成功钓获对应的松手快照（场景、力度分区与条件），供图鉴记录与保底归属使用。</summary>
    public CastSnapshot? LastCatchSnapshot { get; private set; }

    /// <summary>每次成功钓获时触发一次（进入成功结算的瞬间），供库存入库、图鉴更新与存档。</summary>
    public event Action<FishCatch>? CatchCaught;

    /// <summary>只在实际松手抽鱼失败时提示一次。</summary>
    public event Action<string>? CastRejected;

    /// <summary>保底状态提示：本竿触发保底，或保底机会就绪但缺少可钓新鱼时给出下一可钓条件。</summary>
    public event Action<string>? GuaranteeNotice;

    /// <summary>只同步主按钮基线、不推进玩法：鱼篓打开期间冻结钓鱼，并避免关闭时的按住/松开被误判成新点击。</summary>
    public void SyncPointerBaseline()
    {
        if (_desktop != null)
            _prevPrimaryDown = _desktop.IsPrimaryButtonDown();
    }

    /// <summary>加载配置并创建会话。返回 false 表示配置加载失败（无会话）。</summary>
    public bool Initialize(DesktopWindow desktop, Rect2 sceneRect, string rod = FishingRods.Default)
    {
        _desktop = desktop;
        _sceneRect = sceneRect;

        try
        {
            int seed = int.TryParse(System.Environment.GetEnvironmentVariable("FINTALE_SEED"), out int envSeed)
                ? envSeed : Random.Shared.Next();

            if (!FishCatalogLoader.TryLoad(out FishCatalog? catalog, out Dictionary<string, FishConfig>? configs,
                    out string catalogMessage) || catalog == null || configs == null)
            {
                GD.PushError($"[Catalog] {catalogMessage}");
                return false;
            }
            Catalog = catalog;
            GD.Print($"[Catalog] {catalogMessage}");

            foreach (FishConfig fish in configs.Values)
                ApplyEnvironmentOverrides(fish);

            var file = new ConfigFile();
            ClockState saved = default;
            if (file.Load(ClockPath) == Error.Ok)
                saved = new ClockState(file.GetValue("day", "seconds", 0).AsDouble(),
                    file.GetValue("day", "weather", "").AsString(), file.GetValue("day", "streak", 0).AsInt32(),
                    file.GetValue("day", "forecast", "").AsString());
            Clock = new FishingClock(seed ^ 0x36AC791, saved);
            SaveClock();

            _pool = new FishCatchPool(catalog, configs, DefaultSceneId, ~seed);
            FishConfig fallback = configs.TryGetValue("carp", out FishConfig? carp)
                ? carp
                : configs.Values.First();
            _session = new FishingSession(fallback, seed, DrawForCast, rod: rod);
            _session.CatchSettled += OnCatchSettled;
            SceneCatalog river = catalog.GetScene(DefaultSceneId);
            GD.Print($"[Game] 场景={river.DisplayName} 图鉴格={river.Slots.Count} seed={seed}");
            return true;
        }
        catch (Exception ex)
        {
            GD.PushError($"[Game] 配置加载失败：{ex.Message}");
            return false;
        }
    }

    /// <summary>商店与主界面按下一竿的钓场和时刻查看鱼饵。</summary>
    public BaitGuide DescribeBait(string id) =>
        _pool!.Picker.DescribeBait(id, CurrentSceneId, Clock.Condition);

    /// <summary>仅累计钓场和悬浮球的时间，每分钟和换日时保存。</summary>
    public void AdvanceClock(double delta)
    {
        _checkpointSeconds += delta;
        if (Clock.Advance(delta) || _checkpointSeconds >= 60)
            SaveClock();
    }

    /// <summary>独立保存，避免定时重写整个鱼篓和图鉴。</summary>
    public void SaveClock()
    {
        _checkpointSeconds = 0;
        ClockState state = Clock.State;
        var file = new ConfigFile();
        file.SetValue("day", "seconds", state.Seconds);
        file.SetValue("day", "weather", state.Weather);
        file.SetValue("day", "streak", state.Streak);
        file.SetValue("day", "forecast", state.Forecast);
        Error error = file.Save(ClockPath);
        if (error != Error.Ok)
            GD.PushWarning($"游戏时间保存失败：{error}");
    }

    /// <summary>松手锁定环境，等待或遛鱼跨日都不重新抽取。</summary>
    private FishDrawResult DrawForCast(CastDrawRequest request)
    {
        if (_pool == null)
            return FishDrawResult.Fail("鱼池未初始化", isConfigError: true);

        var snapshot = new CastSnapshot(_pool.SceneId, request.RawPower, request.Zone, Clock.Condition, Session.CastRod, Bait);
        FishDrawResult result = _pool.Draw(snapshot);
        if (result.Success && result.Fish != null)
        {
            _activeSnapshot = snapshot;
            if (result.BaitUsed != "")
                BaitConsumed?.Invoke(result.BaitUsed);
            GD.Print($"[Game] 抽鱼：{result.Fish.DisplayName} 时刻={Clock.TimelineMinute / 60 % 24:00}:{Clock.TimelineMinute % 60:00} 天气={Clock.State.Weather} 力度={request.RawPower:0.00} 分区={CastZones.Label(snapshot.Zone)}");
            if (result.UsedGuarantee)
            {
                GD.Print("[Game] 保底触发：本竿只抽当前可钓的未收集鱼种");
                GuaranteeNotice?.Invoke("保底触发：本竿必出未收集鱼种");
            }
            else if (result.GuaranteeHint != null)
            {
                string notice = $"保底待命 · {result.GuaranteeHint}";
                GD.Print($"[Game] {notice}");
                GuaranteeNotice?.Invoke(notice);
            }
        }
        else
        {
            _activeSnapshot = null;
            if (result.IsConfigError)
                GD.PushWarning($"[Game] 抽鱼配置错误：{result.Error}");
        }
        return result;
    }

    /// <summary>成功结算：先更新当地图鉴与分区保底，再通知库存/图鉴层统一入库与保存。</summary>
    private void OnCatchSettled(FishCatch caught)
    {
        if (_pool != null && _activeSnapshot is { } snapshot)
        {
            try
            {
                _pool.RecordCatch(snapshot, caught.Id);
            }
            catch (Exception ex)
            {
                GD.PushWarning($"[Game] 记录图鉴保底失败：{ex.Message}");
            }
            LastCatchSnapshot = snapshot;
        }
        CatchCaught?.Invoke(caught);
    }

    /// <summary>读档恢复：点亮指定场景的已发现鱼种（图鉴格）。</summary>
    public void MarkDiscovered(string sceneId, string fishId) => _pool?.MarkLit(sceneId, fishId);

    /// <summary>读档恢复：恢复指定场景+力度段的连续重复保底计数。</summary>
    public void RestoreDuplicateCount(string sceneId, FishZone zone, int count) =>
        _pool?.RestoreDuplicateCount(sceneId, zone, count);

    public int DuplicateCount(string sceneId, FishZone zone) =>
        _pool?.DuplicateCount(sceneId, zone) ?? 0;

    /// <summary>每帧由 MainWindow 调用：展开时读取主按钮状态并推进状态机；收起为悬浮球时屏蔽输入并取消蓄力。</summary>
    public void Tick(double deltaSeconds, bool interactive, bool canDismissResult)
    {
        if (_session == null || _desktop == null)
            return;

        bool down = _desktop.IsPrimaryButtonDown();
        if (!interactive)
        {
            // 同步按键基线避免展开时把早已按下的键当成按下沿；蓄力中离开则收杆，遛鱼中无人按住自然下沉
            _prevPrimaryDown = down;
            if (_session.Phase == FishingPhase.Charging && _session.CancelFishing())
                GD.Print("[Game] 离开主界面，取消蓄力并收杆");
            _session.Advance(deltaSeconds, false);
            LogPhaseChanges();
            return;
        }

        bool pressedEdge = down && !_prevPrimaryDown;
        bool releasedEdge = !down && _prevPrimaryDown;
        _prevPrimaryDown = down;

        // 先更新按键状态，避免结算入场前的长按在卡片显示后被当成新点击。
        bool pressedHandled = false;
        if (pressedEdge && (_session.Phase != FishingPhase.Result || canDismissResult)
            && _desktop.TryGetCursorLogical(out Vector2 cursor) && _sceneRect.HasPoint(cursor))
        {
            FishingPhase before = _session.Phase;
            if (_session.PressScene())
            {
                pressedHandled = true;
                GD.Print(before switch
                {
                    FishingPhase.Idle => "[Game] 开始蓄力抛竿",
                    FishingPhase.Bite => _session.Phase == FishingPhase.Result
                        ? "[Game] 抬竿成功，直收结算" : "[Game] 抬竿成功，进入遛鱼",
                    FishingPhase.Result => "[Game] 关闭结算，回到待机",
                    _ => "[Game] 玩家收杆",
                });
            }
        }
        if (!pressedHandled && releasedEdge && _session.Phase == FishingPhase.Charging)
        {
            if (_session.ReleaseCast())
            {
                GD.Print($"[Game] 抛竿：力度={_session.LastCastPower:0.00} 落点距离={_session.CastDistanceT:0.00}（0=近岸 1=最远）");
            }
            else if (_session.LastDrawError != null)
            {
                GD.Print($"[Game] 抛竿取消：{_session.LastDrawError}");
                CastRejected?.Invoke(_session.LastDrawConfigError ? "鱼池配置异常，本次抛竿已取消" : _session.LastDrawError);
            }
        }

        _session.Advance(deltaSeconds, _session.Phase == FishingPhase.Fighting && down);
        LogPhaseChanges();
    }

    /// <summary>调试加速只在最后覆盖等待时长，不改动遛鱼、行为与品质参数；单独指定的等待时间优先。</summary>
    private static void ApplyEnvironmentOverrides(FishConfig config)
    {
        string? mode = System.Environment.GetEnvironmentVariable("FINTALE_EASY");
        if (mode == "1" || (mode == null && OS.IsDebugBuild()))
        {
            config.WaitMinSeconds = 1;
            config.WaitMaxSeconds = 2;
        }
        if (TryEnvDouble("FINTALE_WAIT_MIN", out double waitMin))
            config.WaitMinSeconds = waitMin;
        if (TryEnvDouble("FINTALE_WAIT_MAX", out double waitMax))
            config.WaitMaxSeconds = waitMax;
    }

    /// <summary>只记录阶段切换，避免每帧重复输出。</summary>
    private void LogPhaseChanges()
    {
        FishingPhase phase = _session!.Phase;
        FailureReason failure = _session.Failure;
        if (phase == _lastLoggedPhase && failure == _lastLoggedFailure)
            return;

        _lastLoggedPhase = phase;
        _lastLoggedFailure = failure;
        switch (phase)
        {
            case FishingPhase.Bite:
                GD.Print("[Game] 鱼讯：点击抬杆");
                break;
            case FishingPhase.Result:
                GD.Print(_session.IsSuccess
                    ? $"[Game] 结算：成功（{_session.Catch}）"
                    : $"[Game] 结算：失败（{failure}）");
                break;
            case FishingPhase.Idle:
                GD.Print("[Game] 回到待机");
                break;
        }
    }

    /// <summary>读取可选的试玩时长；拒绝负数与非有限值，避免等待计时被污染。</summary>
    private static bool TryEnvDouble(string name, out double value)
    {
        return double.TryParse(System.Environment.GetEnvironmentVariable(name), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out value)
            && double.IsFinite(value) && value >= 0;
    }
}
