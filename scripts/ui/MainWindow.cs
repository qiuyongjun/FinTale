using System;
using FinTale.Desktop;
using FinTale.Fishing;
using FinTale.Gameplay;
using Godot;

namespace FinTale.UI;

/// <summary>
/// 主场景（T2）：浮窗画面与输入入口。所有玩法状态来自 FishingGameplay/FishingSession，这里只做呈现，
/// 不计算进度、不判断成败。
/// 布局 320x400：把手(32,12,104,32) / 钓场(32,56,256,228) / 操作区(32,300,256,84)。
/// 窗口轮廓 = 三块圆角矩形并集；轮廓外不显示也不接收输入。
/// 游戏操作区 = 钓场 ∪ 操作区（点击抛竿/抬杆在这里判定）。
/// 遛鱼时钓场中央覆盖星露谷式升降条仪表（FightGaugeView），等待/鱼讯时显示浮标动画。
/// </summary>
public partial class MainWindow : Control
{
    private static readonly Rect2 HandleRect = new(32, 12, 104, 32);
    private static readonly Rect2 PondRect = new(32, 56, 256, 228);
    private static readonly Rect2 OpRect = new(32, 300, 256, 84);

    private static readonly WindowRegion[] Regions =
    {
        new(HandleRect, 14),
        new(PondRect, 14),
        new(OpRect, 16),
    };

    private static readonly Rect2[] GameAreaRects = { PondRect, OpRect };

    private static readonly Color TextIdle = new(0.95f, 0.98f, 1f);
    private static readonly Color TextWaiting = new(0.82f, 0.9f, 0.95f, 0.85f);
    private static readonly Color TextBite = new(1f, 0.86f, 0.45f);
    private static readonly Color TextFail = new(1f, 0.72f, 0.68f);
    private static readonly Color HintNormal = new(0.86f, 0.93f, 0.97f, 0.95f);
    private static readonly Color HintOverlap = new(0.62f, 0.92f, 0.68f);
    private static readonly Color HintTelegraph = new(1f, 0.78f, 0.35f);
    private static readonly Color HintMiss = new(0.62f, 0.78f, 0.9f);

    private DesktopWindow? _desktop;
    private FishingGameplay? _gameplay;

    private Label? _statusLabel;
    private TextureRect? _bobber;
    private FightGaugeView? _gauge;

    private Vector2 _bobberBase;
    private float _animTime;
    private Color _lastStatusColor;

    public override void _Ready()
    {
        _desktop = new DesktopWindow { Name = "DesktopWindow" };
        AddChild(_desktop);

        var tray = new TrayController { Name = "TrayController" };
        AddChild(tray);
        tray.ToggleWindowRequested += ToggleWindowVisibility;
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
        if (_desktop == null || _gameplay == null || _bobber == null || _statusLabel == null || _gauge == null)
            return;

        if (_gameplay.Session == null)
            return;

        FishingSession s = _gameplay.Session;
        bool fighting = s.Phase == FishingPhase.Fighting;

        _gauge.Visible = fighting;
        _statusLabel.Visible = !fighting;

        if (fighting)
        {
            _gauge.SetState(s.Progress, s.BarCenter, s.BarHalfHeight, s.FishPosition, s.FishHalfHeight, s.IsOverlap, s.IsTelegraphing);
            if (s.IsTelegraphing)
                SetStatus("鱼要冲刺了！跟紧", HintTelegraph);
            else if (s.IsOverlap)
                SetStatus("稳稳跟住 · 保持重叠", HintOverlap);
            else
                SetStatus("按住上浮 · 松开下沉", HintMiss);
        }
        else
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

        _animTime += delta;
        // 浮标只在等待/鱼讯阶段显示（遛鱼时钓场被升降条仪表覆盖）
        _bobber.Visible = s.Phase == FishingPhase.Waiting || s.Phase == FishingPhase.Bite;
        if (_bobber.Visible)
        {
            _bobber.Position = s.Phase == FishingPhase.Waiting
                ? _bobberBase + new Vector2(0, Mathf.Sin(_animTime * 2.4f) * 3f)
                : _bobberBase + new Vector2(Mathf.Sin(_animTime * 26f) * 2.5f, 10f + Mathf.Sin(_animTime * 18f) * 1.5f);
        }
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

        _gauge = new FightGaugeView
        {
            Name = "FightGauge",
            Position = PondRect.Position + new Vector2(44, 12),
            Size = new Vector2(168, 204),
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false,
        };
        AddChild(_gauge);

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
    }

    private void OnHandleGuiInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true })
        {
            AcceptEvent();
            _desktop?.BeginDrag();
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
        FailureReason.HookOff => "脱钩了…\n鱼跑了",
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
