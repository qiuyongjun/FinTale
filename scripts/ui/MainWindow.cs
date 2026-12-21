using System;
using FinTale.Desktop;
using FinTale.Fishing;
using FinTale.Gameplay;
using Godot;

namespace FinTale.UI;

/// <summary>
/// 主场景（T2 画面版）：浮窗画面与输入入口。玩法状态全部来自 FishingGameplay/FishingSession，
/// 这里只做呈现，不计算进度、不判断成败。
/// 布局 320x400：把手(16,12,104,32) / 场景(16,52,288,236) / 操作区(16,300,288,88)。
/// 场景由「无人物背景 + 动效层（人物精灵动作/水面/粒子）+ 鱼线/浮标/力度条/遛鱼仪表」组成。
/// 抛竿：待机按住蓄力（力度条 + 半透明落点预览），松开抛竿，浮标沿抛物线飞向左侧池塘，力度越大越远。
/// </summary>
public partial class MainWindow : Control
{
    private static readonly Rect2 HandleRect = new(16, 12, 104, 32);
    private static readonly Rect2 SceneRect = new(16, 52, 288, 236);
    private static readonly Rect2 OpRect = new(16, 300, 288, 88);

    private static readonly WindowRegion[] Regions =
    {
        new(HandleRect, 14),
        new(SceneRect, 12),
        new(OpRect, 14),
    };

    private static readonly Rect2[] GameAreaRects = { SceneRect, OpRect };

    // 场景内（288x236 像素）抛竿几何：竿尖位置、浮标落点通道
    private static readonly Vector2 RodTipLocal = new(119, 73);
    private const float BobberLaneYLocal = 152f;
    private const float CastNearXLocal = 130f;
    private const float CastFarXLocal = 22f;
    private const float BobberW = 24f;
    private const float BobberArcHeight = 46f;

    private static readonly Color TextIdle = new(0.96f, 0.92f, 0.82f);
    private static readonly Color TextWaiting = new(0.85f, 0.8f, 0.7f, 0.9f);
    private static readonly Color TextBite = new(1f, 0.82f, 0.4f);
    private static readonly Color TextCharge = new(1f, 0.74f, 0.38f);
    private static readonly Color TextFail = new(1f, 0.62f, 0.55f);
    private static readonly Color HintNormal = new(0.9f, 0.86f, 0.74f, 0.95f);
    private static readonly Color HintOverlap = new(0.62f, 0.92f, 0.68f);
    private static readonly Color HintTelegraph = new(1f, 0.78f, 0.35f);
    private static readonly Color HintMiss = new(0.72f, 0.82f, 0.9f);

    private DesktopWindow? _desktop;
    private FishingGameplay? _gameplay;

    private Label? _statusLabel;
    private TextureRect? _bobber;
    private TextureRect? _ghostBobber;
    private Line2D? _line;
    private CastPowerBar? _powerBar;
    private FightGaugeView? _gauge;
    private PondEffectsView? _effects;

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
        if (_desktop == null || _gameplay == null || _statusLabel == null || _bobber == null || _ghostBobber == null
            || _line == null || _powerBar == null || _gauge == null || _effects == null)
            return;

        if (_gameplay.Session == null)
            return;

        FishingSession s = _gameplay.Session;
        _animTime += delta;

        // 浮标与连线默认隐藏，具体阶段按需显示
        _bobber.Visible = false;
        _ghostBobber.Visible = false;
        _line.Visible = false;
        _powerBar.Visible = false;

        // 落点（场景局部坐标）
        Vector2 anchorLocal = new(CastXLocal((float)s.CastDistanceT), BobberLaneYLocal);

        // 动效层先推进（人物偏移会在本帧生效）
        _effects.Sync(delta, s, anchorLocal);

        Vector2 anchor = SceneRect.Position + anchorLocal;
        Vector2 rodTip = SceneRect.Position + RodTipLocal + (Vector2)_effects.CurrentFisherOffset;
        Vector2 restPos = BobberRestPosition(anchor);

        bool fighting = s.Phase == FishingPhase.Fighting;
        _gauge.Visible = fighting;

        if (fighting)
        {
            _gauge.SetState(s.Progress, s.BarCenter, s.BarHalfHeight, s.FishPosition, s.FishHalfHeight, s.IsOverlap, s.IsTelegraphing);
            if (s.IsTelegraphing)
                SetStatus("鱼要冲刺了！跟紧", HintTelegraph);
            else if (s.IsOverlap)
                SetStatus("稳稳跟住 · 保持重叠", HintOverlap);
            else
                SetStatus("按住上浮 · 松开下沉", HintMiss);
            return;
        }

        switch (s.Phase)
        {
            case FishingPhase.Idle:
                SetStatus("按住蓄力，松开抛竿", TextIdle);
                break;
            case FishingPhase.Charging:
            {
                float power = (float)s.ChargePower;
                _powerBar.Visible = true;
                _powerBar.SetPower(power);
                Vector2 ghostAnchor = new(CastXLocal((float)s.DistanceTFor(power)), BobberLaneYLocal);
                _ghostBobber.Visible = true;
                _ghostBobber.Position = BobberRestPosition(SceneRect.Position + ghostAnchor);
                SetStatus("松开抛竿！力气越大抛得越远", TextCharge);
                break;
            }
            case FishingPhase.Casting:
            {
                float k = Mathf.Clamp((float)(s.PhaseTimeSeconds / s.CastFlightSeconds), 0f, 1f);
                Vector2 p = rodTip.Lerp(anchor, k);
                p.Y -= Mathf.Sin(k * Mathf.Pi) * BobberArcHeight;
                _bobber.Visible = true;
                _bobber.Position = p + new Vector2(-BobberW / 2f, -16f);
                SetLine(rodTip, p);
                SetStatus("抛竿——", TextWaiting);
                break;
            }
            case FishingPhase.Waiting:
            {
                Vector2 p = anchor + new Vector2(0, Mathf.Sin(_animTime * 2.4f) * 1.5f);
                _bobber.Visible = true;
                _bobber.Position = restPos + new Vector2(0, Mathf.Sin(_animTime * 2.4f) * 1.5f);
                SetLine(rodTip, p + new Vector2(0, -14f));
                SetStatus("等待鱼儿上钩…", TextWaiting);
                break;
            }
            case FishingPhase.Bite:
            {
                Vector2 p = anchor + new Vector2(Mathf.Sin(_animTime * 26f) * 2.5f, 4f + Mathf.Sin(_animTime * 18f) * 1.5f);
                _bobber.Visible = true;
                _bobber.Position = restPos + new Vector2(Mathf.Sin(_animTime * 26f) * 2.5f, 4f + Mathf.Sin(_animTime * 18f) * 1.5f);
                SetLine(rodTip, p + new Vector2(0, -14f));
                SetStatus("上钩了！点击抬杆", TextBite);
                break;
            }
            case FishingPhase.Result:
                SetStatus(s.IsSuccess ? $"成功！\n钓到了：{s.FishDisplayName}" : FailureText(s.Failure), s.IsSuccess ? TextBite : TextFail);
                break;
        }
    }

    private static float CastXLocal(float distanceT)
    {
        return Mathf.Lerp(CastNearXLocal, CastFarXLocal, Mathf.Clamp(distanceT, 0f, 1f));
    }

    private static Vector2 BobberRestPosition(Vector2 anchor)
    {
        return anchor + new Vector2(-BobberW / 2f, -22f);
    }

    private void SetLine(Vector2 from, Vector2 to)
    {
        if (_line == null)
            return;

        Vector2 mid = (from + to) * 0.5f + new Vector2(0, 10f); // 鱼线下垂
        _line.Visible = true;
        _line.Points = new[] { from, mid, to };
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
        handle.AddThemeStyleboxOverride("panel", MakeBox(new Color(0.93f, 0.87f, 0.72f, 0.95f), new Color(0.46f, 0.32f, 0.15f, 0.95f), 14));
        handle.GuiInput += OnHandleGuiInput;
        AddChild(handle);
        Label handleLabel = MakeLabel("按住拖动", 13, new Color(0.24f, 0.16f, 0.07f));
        handle.AddChild(handleLabel);
        handleLabel.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        // 无人物背景（人物+鱼竿由动效层以精灵方式叠加，实现动作）
        var scene = new TextureRect
        {
            Name = "Scene",
            Position = SceneRect.Position,
            Size = SceneRect.Size,
            Texture = GD.Load<Texture2D>("res://assets/art/pond_scene_bg.png"),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            MouseFilter = MouseFilterEnum.Stop,
        };
        AddChild(scene);

        _effects = new PondEffectsView
        {
            Name = "PondEffects",
            Position = SceneRect.Position,
            Size = SceneRect.Size,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        AddChild(_effects);

        _line = new Line2D
        {
            Name = "FishingLine",
            Width = 1.5f,
            DefaultColor = new Color(0.93f, 0.92f, 0.86f, 0.85f),
            Antialiased = true,
            Visible = false,
        };
        AddChild(_line);

        Texture2D bobberTexture = GD.Load<Texture2D>("res://assets/art/bobber_pixel.svg");
        _bobber = new TextureRect
        {
            Name = "Bobber",
            Size = new Vector2(BobberW, 32),
            Texture = bobberTexture,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false,
        };
        AddChild(_bobber);

        _ghostBobber = new TextureRect
        {
            Name = "GhostBobber",
            Size = new Vector2(BobberW, 32),
            Texture = bobberTexture,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            MouseFilter = MouseFilterEnum.Ignore,
            Modulate = new Color(1f, 1f, 1f, 0.45f),
            Visible = false,
        };
        AddChild(_ghostBobber);

        var frame = new Panel
        {
            Name = "SceneFrame",
            Position = SceneRect.Position,
            Size = SceneRect.Size,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        var frameBox = new StyleBoxFlat { BgColor = new Color(0, 0, 0, 0), BorderColor = new Color(0.44f, 0.3f, 0.13f, 0.95f), AntiAliasing = true };
        frameBox.SetBorderWidthAll(3);
        frameBox.SetCornerRadiusAll(12);
        frame.AddThemeStyleboxOverride("panel", frameBox);
        AddChild(frame);

        _powerBar = new CastPowerBar
        {
            Name = "CastPowerBar",
            Position = SceneRect.Position + new Vector2(84, 204),
            Size = new Vector2(120, 16),
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false,
        };
        AddChild(_powerBar);

        _gauge = new FightGaugeView
        {
            Name = "FightGauge",
            Position = SceneRect.Position + new Vector2(60, 16),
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
        opArea.AddThemeStyleboxOverride("panel", MakeBox(new Color(0.13f, 0.1f, 0.07f, 0.94f), new Color(0.55f, 0.4f, 0.2f, 0.95f), 14));
        AddChild(opArea);

        _statusLabel = MakeLabel("按住蓄力，松开抛竿", 14, TextIdle);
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

        _statusLabel.Visible = true;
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
        var box = new StyleBoxFlat { BgColor = bg, BorderColor = border, AntiAliasing = true };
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
