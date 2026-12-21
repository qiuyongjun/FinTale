using System;
using FinTale.Desktop;
using FinTale.Fishing;
using FinTale.Gameplay;
using Godot;

namespace FinTale.UI;

/// <summary>
/// 主场景（T2）：浮窗画面与输入入口。所有玩法状态来自 FishingGameplay/FishingSession，这里只做呈现，
/// 不计算张力/进度、不判断成败。
/// 布局 320x400：把手(32,12,104,32) / 暂停键(232,12,56,32) / 钓场(32,56,256,228) / 操作区(32,300,256,84)。
/// 窗口轮廓 = 四块圆角矩形并集；轮廓外不显示也不接收输入。
/// 游戏操作区 = 钓场 ∪ 操作区（点击抛竿/抬杆、暂挂后的点击继续、按住收线都在这里判定）。
/// </summary>
public partial class MainWindow : Control
{
    private static readonly Rect2 HandleRect = new(32, 12, 104, 32);
    private static readonly Rect2 PauseRect = new(232, 12, 56, 32);
    private static readonly Rect2 PondRect = new(32, 56, 256, 228);
    private static readonly Rect2 OpRect = new(32, 300, 256, 84);

    private static readonly WindowRegion[] Regions =
    {
        new(HandleRect, 14),
        new(PauseRect, 14),
        new(PondRect, 14),
        new(OpRect, 16),
    };

    private static readonly Rect2[] GameAreaRects = { PondRect, OpRect };

    private static readonly Color TextIdle = new(0.95f, 0.98f, 1f);
    private static readonly Color TextWaiting = new(0.82f, 0.9f, 0.95f, 0.85f);
    private static readonly Color TextBite = new(1f, 0.86f, 0.45f);
    private static readonly Color TextFail = new(1f, 0.72f, 0.68f);
    private static readonly Color HintNormal = new(0.9f, 0.95f, 0.98f, 0.95f);
    private static readonly Color HintDanger = new(1f, 0.45f, 0.42f);
    private static readonly Color HintTelegraph = new(1f, 0.78f, 0.35f);
    private static readonly Color HintSlack = new(0.62f, 0.78f, 0.9f);

    private DesktopWindow? _desktop;
    private FishingGameplay? _gameplay;

    private Label? _pauseLabel;
    private Label? _statusLabel;
    private Label? _hintLabel;
    private FightHudView? _hud;
    private TextureRect? _bobber;
    private Label? _alarmMark;
    private Panel? _pauseOverlay;
    private Label? _pauseOverlayLabel;

    private Vector2 _bobberBase;
    private float _animTime;
    private Color _lastStatusColor;
    private Color _lastHintColor;

    public override void _Ready()
    {
        _desktop = new DesktopWindow { Name = "DesktopWindow" };
        AddChild(_desktop);

        var tray = new TrayController { Name = "TrayController" };
        AddChild(tray);
        tray.ToggleWindowRequested += ToggleWindowVisibility;
        tray.PauseToggleRequested += () => _gameplay?.TogglePause();
        tray.QuitRequested += () => GetTree().Quit();

        _gameplay = new FishingGameplay { Name = "FishingGameplay" };
        AddChild(_gameplay);

        BuildUi();
        _desktop.SetRegions(Regions);

        if (!_gameplay.Initialize(_desktop, GameAreaRects))
            SetStatus("配置加载失败\n检查 data/fish_crucian.tres", TextFail);
    }

    public override void _Process(double delta)
    {
        _gameplay?.Tick(delta);
        UpdateView((float)delta);
    }

    private void UpdateView(float delta)
    {
        if (_desktop == null || _gameplay == null || _bobber == null || _statusLabel == null || _hintLabel == null
            || _hud == null || _alarmMark == null || _pauseOverlay == null || _pauseOverlayLabel == null || _pauseLabel == null)
            return;

        if (_gameplay.Session == null)
            return;

        FishingSession s = _gameplay.Session;
        bool paused = s.IsPaused;
        bool fighting = s.Phase == FishingPhase.Fighting && !paused;
        bool showStatus = !paused && !fighting;

        _pauseOverlay.Visible = paused;
        _hud.Visible = fighting;
        _hintLabel.Visible = fighting;
        _statusLabel.Visible = showStatus;

        string pauseText = paused ? "继续" : "暂停";
        if (_pauseLabel.Text != pauseText)
            _pauseLabel.Text = pauseText;

        if (paused)
        {
            string overlay = s.PauseReason == PauseReason.LeftArea ? "已暂挂\n点击继续" : "已暂停\n点击继续";
            if (_pauseOverlayLabel.Text != overlay)
                _pauseOverlayLabel.Text = overlay;
        }

        if (fighting)
        {
            _hud.SetState(s.Tension, s.Progress, s.SlackThreshold, s.DangerThreshold);
            if (s.IsInDanger)
                SetHint("张力过高，快松开！", HintDanger);
            else if (s.IsTelegraphing)
                SetHint("鱼要冲刺了！松开卸力", HintTelegraph);
            else if (s.IsInSlack)
                SetHint("张力太低，按住收线", HintSlack);
            else
                SetHint("按住收线 · 松开卸力", HintNormal);
        }
        else if (showStatus)
        {
            switch (s.Phase)
            {
                case FishingPhase.Idle:
                    SetStatus("点击抛竿", TextIdle);
                    break;
                case FishingPhase.Waiting:
                    SetStatus("等待鱼儿上钩…", TextWaiting);
                    break;
                case FishingPhase.Bite:
                    SetStatus("上钩了！点击抬杆", TextBite);
                    break;
                case FishingPhase.Result:
                    SetStatus(s.IsSuccess ? $"成功！\n钓到了：{s.FishDisplayName}" : FailureText(s.Failure), s.IsSuccess ? TextBite : TextFail);
                    break;
            }
        }

        if (!paused)
            _animTime += delta;

        UpdateBobber(s, paused);
    }

    private void UpdateBobber(FishingSession s, bool paused)
    {
        bool showBobber;
        Vector2 position = _bobberBase;
        switch (s.Phase)
        {
            case FishingPhase.Waiting:
                showBobber = true;
                position = _bobberBase + new Vector2(0, Mathf.Sin(_animTime * 2.4f) * 3f);
                break;
            case FishingPhase.Bite:
                showBobber = true;
                position = _bobberBase + new Vector2(Mathf.Sin(_animTime * 26f) * 2.5f, 10f + Mathf.Sin(_animTime * 18f) * 1.5f);
                break;
            case FishingPhase.Fighting:
                showBobber = true;
                position = _bobberBase + new Vector2(Mathf.Sin(_animTime * 1.1f) * 34f, Mathf.Sin(_animTime * 2.4f) * 3f);
                if (!paused && s.IsTelegraphing)
                    position += new Vector2(Mathf.Sin(_animTime * 30f) * 3f, 8f);
                break;
            default:
                showBobber = false;
                break;
        }

        _bobber!.Visible = showBobber;
        _bobber.Position = position;

        bool showAlarm = !paused && s.Phase == FishingPhase.Fighting && s.IsTelegraphing;
        _alarmMark!.Visible = showAlarm;
        if (showAlarm)
            _alarmMark.Position = position + new Vector2(-10, -32);
    }

    private void BuildUi()
    {
        var handle = new Panel
        {
            Name = "DragHandle",
            Position = HandleRect.Position,
            Size = HandleRect.Size,
            MouseDefaultCursorShape = CursorShape.Move,
        };
        handle.AddThemeStyleboxOverride("panel", MakeBox(new Color(0.93f, 0.96f, 0.98f, 0.92f), new Color(0.24f, 0.45f, 0.6f, 0.9f), 14));
        handle.GuiInput += OnHandleGuiInput;
        AddChild(handle);
        Label handleLabel = MakeLabel("按住拖动", 13, new Color(0.13f, 0.25f, 0.34f));
        handle.AddChild(handleLabel);
        handleLabel.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        var pauseButton = new Panel
        {
            Name = "PauseButton",
            Position = PauseRect.Position,
            Size = PauseRect.Size,
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        pauseButton.AddThemeStyleboxOverride("panel", MakeBox(new Color(0.93f, 0.96f, 0.98f, 0.92f), new Color(0.24f, 0.45f, 0.6f, 0.9f), 14));
        pauseButton.GuiInput += OnPauseButtonGuiInput;
        AddChild(pauseButton);
        _pauseLabel = MakeLabel("暂停", 13, new Color(0.13f, 0.25f, 0.34f));
        pauseButton.AddChild(_pauseLabel);
        _pauseLabel.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        var pond = new TextureRect
        {
            Name = "Pond",
            Position = PondRect.Position,
            Size = PondRect.Size,
            Texture = GD.Load<Texture2D>("res://assets/placeholder/pond_placeholder.svg"),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            MouseFilter = MouseFilterEnum.Stop,
        };
        AddChild(pond);

        _bobberBase = new Vector2(PondRect.Position.X + 150, PondRect.Position.Y + 86);
        _bobber = new TextureRect
        {
            Name = "Bobber",
            Size = new Vector2(24, 32),
            Texture = GD.Load<Texture2D>("res://assets/placeholder/bobber.svg"),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false,
        };
        AddChild(_bobber);

        _alarmMark = new Label
        {
            Name = "AlarmMark",
            Text = "!",
            Size = new Vector2(24, 32),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false,
        };
        _alarmMark.AddThemeFontSizeOverride("font_size", 26);
        _alarmMark.AddThemeColorOverride("font_color", new Color(1f, 0.84f, 0.38f));
        _alarmMark.AddThemeColorOverride("font_outline_color", new Color(0.32f, 0.12f, 0.12f, 0.95f));
        _alarmMark.AddThemeConstantOverride("outline_size", 5);
        AddChild(_alarmMark);

        _pauseOverlay = new Panel
        {
            Name = "PauseOverlay",
            Position = PondRect.Position + new Vector2(48, 82),
            Size = new Vector2(160, 64),
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false,
        };
        _pauseOverlay.AddThemeStyleboxOverride("panel", MakeBox(new Color(0.05f, 0.13f, 0.19f, 0.88f), new Color(0.85f, 0.93f, 0.97f, 0.75f), 12));
        AddChild(_pauseOverlay);
        _pauseOverlayLabel = MakeLabel("已暂停\n点击继续", 14, new Color(0.95f, 0.98f, 1f));
        _pauseOverlay.AddChild(_pauseOverlayLabel);
        _pauseOverlayLabel.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        var opArea = new Panel
        {
            Name = "OpArea",
            Position = OpRect.Position,
            Size = OpRect.Size,
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        opArea.AddThemeStyleboxOverride("panel", MakeBox(new Color(0.11f, 0.33f, 0.44f, 0.95f), new Color(0.72f, 0.88f, 0.93f, 0.9f), 16));
        AddChild(opArea);

        _statusLabel = MakeLabel("点击抛竿", 14, TextIdle);
        opArea.AddChild(_statusLabel);
        _statusLabel.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _statusLabel.VerticalAlignment = VerticalAlignment.Center;

        _hud = new FightHudView
        {
            Name = "FightHud",
            Position = Vector2.Zero,
            Size = OpRect.Size,
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false,
        };
        opArea.AddChild(_hud);

        _hintLabel = new Label
        {
            Name = "FightHint",
            Position = new Vector2(0, 54),
            Size = new Vector2(OpRect.Size.X, 24),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false,
        };
        _hintLabel.AddThemeFontSizeOverride("font_size", 12);
        _hintLabel.AddThemeColorOverride("font_color", HintNormal);
        opArea.AddChild(_hintLabel);
    }

    private void OnHandleGuiInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true })
        {
            AcceptEvent();
            _desktop?.BeginDrag();
        }
    }

    private void OnPauseButtonGuiInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true })
        {
            AcceptEvent();
            _gameplay?.TogglePause();
        }
    }

    private void SetStatus(string text, Color color)
    {
        if (_statusLabel == null)
            return;

        if (_statusLabel.Text != text)
            _statusLabel.Text = text;
        if (_lastStatusColor != color)
        {
            _lastStatusColor = color;
            _statusLabel.AddThemeColorOverride("font_color", color);
        }
    }

    private void SetHint(string text, Color color)
    {
        if (_hintLabel == null)
            return;

        if (_hintLabel.Text != text)
            _hintLabel.Text = text;
        if (_lastHintColor != color)
        {
            _lastHintColor = color;
            _hintLabel.AddThemeColorOverride("font_color", color);
        }
    }

    private void ToggleWindowVisibility()
    {
        if (_desktop == null)
            return;

        bool shown = _desktop.ToggleShown();
        GD.Print($"[Tray] 浮窗可见性 = {shown}");
    }

    private static string FailureText(FailureReason reason) => reason switch
    {
        FailureReason.MissedBite => "跑了…\n没来得及抬杆",
        FailureReason.LineBroke => "线断了…\n张力太高了",
        FailureReason.HookOff => "脱钩了…\n张力太低，鱼跑了",
        _ => "失败",
    };

    private static StyleBoxFlat MakeBox(Color bg, Color border, int radius)
    {
        var box = new StyleBoxFlat { BgColor = bg, BorderColor = border };
        box.SetCornerRadiusAll(radius);
        box.SetBorderWidthAll(2);
        return box;
    }

    private static Label MakeLabel(string text, int fontSize, Color color)
    {
        var label = new Label
        {
            Text = text,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        label.AddThemeFontSizeOverride("font_size", fontSize);
        label.AddThemeColorOverride("font_color", color);
        return label;
    }
}
