using System;
using FinTale.Desktop;
using Godot;

namespace FinTale.UI;

/// <summary>
/// T1 桌面原型主场景：只有占位画面和桌面行为验证入口，不含玩法逻辑。
/// 拖动把手与操作区是彼此独立的控件：点把手只拖动，点操作区只计数。
/// 布局为 320x400 逻辑像素：把手 (32,12,104,32)、钓场 (32,56,256,228)、操作区 (32,300,256,84)；
/// 窗口轮廓 = 这三块圆角矩形的并集（圆角与画面一致），轮廓之外不显示也不接收输入，
/// 点击由系统直接落到下方窗口；轮廓外的内容会被裁掉，后续可见元素必须放在轮廓内。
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

    private DesktopWindow? _desktop;
    private Label? _castLabel;
    private TextureRect? _bobber;
    private Vector2 _bobberBase;
    private int _castCount;
    private double _bobTime;

    public override void _Ready()
    {
        _desktop = new DesktopWindow { Name = "DesktopWindow" };
        AddChild(_desktop);

        var tray = new TrayController { Name = "TrayController" };
        AddChild(tray);
        tray.ToggleWindowRequested += ToggleWindowVisibility;
        tray.QuitRequested += () => GetTree().Quit();

        BuildPlaceholderUi();
        _desktop.SetRegions(Regions);
    }

    public override void _Process(double delta)
    {
        if (_bobber == null)
            return;

        _bobTime += delta;
        _bobber.Position = _bobberBase + new Vector2(0, (float)Math.Sin(_bobTime * 2.4) * 3f);
    }

    private void BuildPlaceholderUi()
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
            Name = "PondPlaceholder",
            Position = PondRect.Position,
            Size = PondRect.Size,
            Texture = GD.Load<Texture2D>("res://assets/placeholder/pond_placeholder.svg"),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            MouseFilter = MouseFilterEnum.Stop,
        };
        AddChild(pond);

        var bobber = new TextureRect
        {
            Name = "BobberPlaceholder",
            Size = new Vector2(24, 32),
            Texture = GD.Load<Texture2D>("res://assets/placeholder/bobber.svg"),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _bobberBase = new Vector2(PondRect.Position.X + 150, PondRect.Position.Y + 86);
        bobber.Position = _bobberBase;
        AddChild(bobber);
        _bobber = bobber;

        var opArea = new Panel
        {
            Name = "OpAreaPlaceholder",
            Position = OpRect.Position,
            Size = OpRect.Size,
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        opArea.AddThemeStyleboxOverride("panel", MakeBox(new Color(0.11f, 0.33f, 0.44f, 0.95f), new Color(0.72f, 0.88f, 0.93f, 0.9f), 16));
        opArea.GuiInput += OnOpAreaGuiInput;
        AddChild(opArea);

        var box = new VBoxContainer
        {
            MouseFilter = MouseFilterEnum.Ignore,
            Alignment = BoxContainer.AlignmentMode.Center,
        };
        box.AddThemeConstantOverride("separation", 6);
        opArea.AddChild(box);
        box.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        box.AddChild(MakeLabel("占位操作区（点击 = 模拟抛竿）", 13, new Color(0.95f, 0.98f, 1f)));
        _castLabel = MakeLabel("已点击 0 次", 13, new Color(1f, 0.86f, 0.45f));
        box.AddChild(_castLabel);
    }

    private void OnHandleGuiInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true })
        {
            AcceptEvent();
            _desktop?.BeginDrag();
        }
    }

    private void OnOpAreaGuiInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true })
        {
            AcceptEvent();
            _castCount++;
            if (_castLabel != null)
                _castLabel.Text = $"已点击 {_castCount} 次";
        }
    }

    private void ToggleWindowVisibility()
    {
        if (_desktop == null)
            return;

        bool shown = _desktop.ToggleShown();
        GD.Print($"[Tray] 浮窗可见性 = {shown}");
    }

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
