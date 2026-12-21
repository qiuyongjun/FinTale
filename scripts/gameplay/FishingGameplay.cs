using System;
using FinTale.Desktop;
using FinTale.Fishing;
using Godot;

namespace FinTale.Gameplay;

/// <summary>
/// 玩法驱动：加载鱼种配置、持有 FishingSession、把鼠标输入翻译成状态机调用。
/// 只负责输入/时间/配置的连接；画面由 MainWindow 读取 Session 状态渲染，这里不碰任何节点显示。
/// 输入语义：
/// - 游戏操作区（场景 ∪ 操作区）内的主按钮：待机按下=开始蓄力，蓄力中松开=抛竿（力度越大越远）；
///   鱼讯期间按下=抬杆；
/// - 遛鱼中：按住 = 接鱼条上浮，松开 = 下沉（不看鼠标位置、不因失焦/离开而暂停——离开后鱼跑了就重新抛竿）。
/// </summary>
public partial class FishingGameplay : Node
{
    private const string FishDefinitionPath = "res://data/fish_crucian.tres";

    private Rect2[] _gameAreaRects = Array.Empty<Rect2>();
    private DesktopWindow? _desktop;
    private FishingSession? _session;
    private bool _prevPrimaryDown;
    private FishingPhase _lastLoggedPhase = FishingPhase.Idle;
    private FailureReason _lastLoggedFailure = FailureReason.None;

    public FishingSession Session => _session!;

    /// <summary>加载配置并创建会话。返回 false 表示配置加载失败（无会话）。</summary>
    public bool Initialize(DesktopWindow desktop, Rect2[] gameAreaRects)
    {
        _desktop = desktop;
        _gameAreaRects = gameAreaRects;

        FishConfig config;
        try
        {
            FishDefinition? definition = GD.Load<FishDefinition>(FishDefinitionPath);
            if (definition == null)
            {
                GD.PushError($"[Game] 无法加载 {FishDefinitionPath}");
                return false;
            }
            config = definition.ToConfig();
        }
        catch (Exception ex)
        {
            GD.PushError($"[Game] 配置加载失败：{ex.Message}");
            return false;
        }

        // 开发用覆盖：方便快速试玩与复现，不改默认规则
        if (TryEnvDouble("FINTALE_WAIT_MIN", out double waitMin))
            config.WaitMinSeconds = waitMin;
        if (TryEnvDouble("FINTALE_WAIT_MAX", out double waitMax))
            config.WaitMaxSeconds = waitMax;
        int seed = int.TryParse(System.Environment.GetEnvironmentVariable("FINTALE_SEED"), out int envSeed) ? envSeed : Random.Shared.Next();

        _session = new FishingSession(config, seed);
        GD.Print($"[Game] 鱼种={config.DisplayName} seed={seed} 等待={config.WaitMinSeconds:0.#}~{config.WaitMaxSeconds:0.#}s 鱼讯窗口={config.BiteWindowSeconds:0.#}s 蓄力={config.CastChargeSeconds:0.##}s 飞行={config.CastFlightSeconds:0.##}s 最小落点={config.MinCastPowerT:0.##} 进度+{config.ProgressGainPerSecond:0.###}/-{config.ProgressDecayPerSecond:0.###}每秒 接鱼条={config.BarHalfHeight * 2:0.##}量程 上浮/下沉={config.BarRiseSpeed:0.##}/{config.BarFallSpeed:0.##} 冲刺预警={config.DashTelegraphSeconds:0.##}s");
        return true;
    }

    /// <summary>每帧由 MainWindow 调用：读取主按钮状态并推进状态机（时间单位为秒）。</summary>
    public void Tick(double deltaSeconds)
    {
        if (_session == null || _desktop == null)
            return;

        bool down = _desktop.IsPrimaryButtonDown();
        bool pressedEdge = down && !_prevPrimaryDown;
        bool releasedEdge = !down && _prevPrimaryDown;
        _prevPrimaryDown = down;

        bool cursorInGameArea = _desktop.TryGetCursorLogical(out Vector2 logical) && IsInGameArea(logical);

        switch (_session.Phase)
        {
            case FishingPhase.Idle:
                if (pressedEdge && cursorInGameArea && _session.BeginCharge())
                    GD.Print("[Game] 开始蓄力抛竿");
                break;
            case FishingPhase.Charging:
                if (releasedEdge && _session.ReleaseCast())
                    GD.Print($"[Game] 抛竿：力度={_session.LastCastPower:0.00} 落点距离={_session.CastDistanceT:0.00}（0=近岸 1=最远）");
                break;
            case FishingPhase.Bite:
                if (pressedEdge && cursorInGameArea && _session.Hook())
                    GD.Print("[Game] 抬竿成功，进入遛鱼");
                break;
        }

        // 遛鱼：按住 = 接鱼条上浮，松开 = 下沉；抬竿那一下按住可直接延续
        bool reelHeld = _session.Phase == FishingPhase.Fighting && down;
        _session.Advance(deltaSeconds, reelHeld);
        LogPhaseChanges();
    }

    private bool IsInGameArea(Vector2 logicalPoint)
    {
        foreach (Rect2 rect in _gameAreaRects)
        {
            if (rect.HasPoint(logicalPoint))
                return true;
        }
        return false;
    }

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
                    ? $"[Game] 结算：成功（{_session.FishDisplayName}）"
                    : $"[Game] 结算：失败（{failure}）");
                break;
            case FishingPhase.Idle:
                GD.Print("[Game] 回到待机");
                break;
        }
    }

    private static bool TryEnvDouble(string name, out double value)
    {
        return double.TryParse(System.Environment.GetEnvironmentVariable(name), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out value);
    }
}
