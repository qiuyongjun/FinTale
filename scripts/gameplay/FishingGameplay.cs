using System;
using FinTale.Desktop;
using FinTale.Fishing;
using Godot;

namespace FinTale.Gameplay;

/// <summary>
/// 玩法驱动：加载鱼种配置、持有 FishingSession、把鼠标输入与桌面状态翻译成状态机调用。
/// 只负责输入/时间/配置的连接；画面由 MainWindow 读取 Session 状态渲染，这里不碰任何节点显示。
/// 输入语义：
/// - 游戏操作区（钓场 ∪ 操作区）内的主按钮“按下沿”：待机→抛竿、鱼讯→抬竿、暂挂/暂停→继续；
/// - 遛鱼中：按住 = 收线，松开 = 卸力；鼠标离开窗口轮廓（整个有效游戏区域）自动暂挂；
/// - 继续所需的那次点击只恢复，不产生收线（必须先松开再按才收线）。
/// </summary>
public partial class FishingGameplay : Node
{
    private const string FishDefinitionPath = "res://data/fish_crucian.tres";

    private Rect2[] _gameAreaRects = Array.Empty<Rect2>();
    private DesktopWindow? _desktop;
    private FishingSession? _session;
    private bool _prevPrimaryDown;
    private bool _suppressReelUntilRelease;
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
        GD.Print($"[Game] 鱼种={config.DisplayName} seed={seed} 等待={config.WaitMinSeconds:0.#}~{config.WaitMaxSeconds:0.#}s 鱼讯窗口={config.BiteWindowSeconds:0.#}s 进度增速={config.ProgressGainPerSecond:0.###}/s 危险区≥{config.DangerThreshold:0.##} 容忍={config.DangerGraceSeconds:0.#}s 低张力<{config.SlackThreshold:0.##}");
        return true;
    }

    /// <summary>每帧由 MainWindow 调用：先处理输入/暂停，再推进状态机（时间单位为秒）。</summary>
    public void Tick(double deltaSeconds)
    {
        if (_session == null || _desktop == null)
            return;

        bool down = _desktop.IsPrimaryButtonDown();
        bool pressedEdge = down && !_prevPrimaryDown;
        _prevPrimaryDown = down;
        if (!down)
            _suppressReelUntilRelease = false;

        bool cursorInGameArea = _desktop.TryGetCursorLogical(out Vector2 logical) && IsInGameArea(logical);

        if (_session.IsPaused)
        {
            // 暂挂/暂停中：在游戏操作区点击一次只负责恢复
            if (pressedEdge && cursorInGameArea)
                ResumeSession();
        }
        else
        {
            switch (_session.Phase)
            {
                case FishingPhase.Idle:
                    if (pressedEdge && cursorInGameArea && _session.Cast())
                        GD.Print("[Game] 抛竿，等待鱼讯");
                    break;
                case FishingPhase.Bite:
                    if (pressedEdge && cursorInGameArea && _session.Hook())
                        GD.Print("[Game] 抬竿成功，进入遛鱼");
                    break;
                case FishingPhase.Fighting:
                    if (!_desktop.IsShown || !_desktop.IsCursorInsideRegions())
                    {
                        _session.Pause(PauseReason.LeftArea);
                        _suppressReelUntilRelease = true;
                        GD.Print("[Game] 自动暂挂（鼠标离开游戏区域或窗口已隐藏）");
                        return;
                    }
                    break;
            }
        }

        bool reelHeld = _session.Phase == FishingPhase.Fighting && !_session.IsPaused && down && !_suppressReelUntilRelease;
        _session.Advance(deltaSeconds, reelHeld);
        LogPhaseChanges();
    }

    /// <summary>暂停按钮 / 托盘入口：在暂停与继续之间切换。返回切换后是否处于暂停。</summary>
    public bool TogglePause()
    {
        if (_session == null)
            return false;

        if (_session.IsPaused)
        {
            ResumeSession();
        }
        else
        {
            _session.Pause(PauseReason.Manual);
            _suppressReelUntilRelease = true;
            GD.Print($"[Game] 手动暂停（阶段={_session.PhaseBeforePause}）");
        }
        return _session.IsPaused;
    }

    private void ResumeSession()
    {
        _session!.Resume();
        // 恢复的那一下按压不产生收线：必须先松开，再按住才收线
        _suppressReelUntilRelease = true;
        GD.Print($"[Game] 继续（阶段={_session.Phase}）");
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
