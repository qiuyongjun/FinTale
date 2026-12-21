using System;
using Godot;

namespace FinTale.Desktop;

/// <summary>
/// 系统托盘（T1 原型）：显示/隐藏浮窗与退出。
/// 使用 Godot 4.8 的 StatusIndicator + 原生弹出菜单；menu 在节点入树时解析，必须先设置再 AddChild。
/// </summary>
public partial class TrayController : Node
{
    private const int IdToggleWindow = 1;
    private const int IdQuit = 2;

    public event Action? ToggleWindowRequested;
    public event Action? QuitRequested;

    public override void _Ready()
    {
        if (DisplayServer.GetName() == "headless")
            return;

        var menu = new PopupMenu { Name = "TrayMenu" };
        menu.AddItem("显示 / 隐藏浮窗", IdToggleWindow);
        menu.AddSeparator();
        menu.AddItem("退出 FinTale", IdQuit);
        menu.IdPressed += OnMenuIdPressed;

        var indicator = new StatusIndicator
        {
            Name = "TrayIndicator",
            Tooltip = "FinTale 钓鱼物语（T1 原型）",
            Icon = GD.Load<Texture2D>("res://assets/placeholder/icon.svg"),
            Menu = new NodePath("TrayMenu"),
        };
        indicator.AddChild(menu);
        AddChild(indicator);
    }

    private void OnMenuIdPressed(long id)
    {
        switch (id)
        {
            case IdToggleWindow:
                ToggleWindowRequested?.Invoke();
                break;
            case IdQuit:
                QuitRequested?.Invoke();
                break;
        }
    }
}
