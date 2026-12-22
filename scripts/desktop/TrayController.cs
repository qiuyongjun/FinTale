using System;
using Godot;

namespace FinTale.Desktop;

/// <summary>
/// 系统托盘：角色切换与退出。
/// 使用 Godot 4.8 的 StatusIndicator + 原生弹出菜单；menu 在节点入树时解析，必须先设置再 AddChild。
/// </summary>
public partial class TrayController : Node
{
    private const int IdQuit = 1;
    private const int IdToggleGender = 2;
    private PopupMenu? _menu;
    private bool _isFemale;

    public event Action? QuitRequested;
    public event Action<bool>? GenderChanged;

    public override void _Ready()
    {
        if (DisplayServer.GetName() == "headless")
            return;

        var menu = new PopupMenu { Name = "TrayMenu" };
        menu.AddItem(ToggleLabel(), IdToggleGender);
        menu.AddSeparator();
        menu.AddItem("退出 FinTale", IdQuit);
        menu.IdPressed += OnMenuIdPressed;
        _menu = menu;

        var indicator = new StatusIndicator
        {
            Name = "TrayIndicator",
            Tooltip = "FinTale 钓鱼物语（T1 原型）",
            Icon = GD.Load<Texture2D>("res://assets/art/spring/app-icon.png"),
            Menu = new NodePath("TrayMenu"),
        };
        indicator.AddChild(menu);
        AddChild(indicator);
    }

    private void OnMenuIdPressed(long id)
    {
        if (id == IdToggleGender)
        {
            _isFemale = !_isFemale;
            UpdateToggleLabel();
            GenderChanged?.Invoke(_isFemale);
        }
        else if (id == IdQuit)
            QuitRequested?.Invoke();
    }

    /// <summary>设置托盘中当前选中的角色。</summary>
    public void SetFemaleSelected(bool isFemale)
    {
        _isFemale = isFemale;
        UpdateToggleLabel();
    }

    /// <summary>切换项标签直接显示当前角色，点击后变为另一角色。</summary>
    private string ToggleLabel() => $"切换角色（当前：{(_isFemale ? "女" : "男")}）";

    /// <summary>刷新托盘菜单中的角色切换项文案。</summary>
    private void UpdateToggleLabel()
    {
        if (_menu == null)
            return;
        _menu.SetItemText(_menu.GetItemIndex(IdToggleGender), ToggleLabel());
    }
}
