using System;
using FinTale.Audio;
using Godot;

namespace FinTale.Desktop;

/// <summary>
/// 系统托盘：角色切换、音效与退出。
/// 使用 Godot 4.8 的 StatusIndicator + 原生弹出菜单；menu 在节点入树时解析，必须先设置再 AddChild。
/// </summary>
public partial class TrayController : Node
{
    private const int IdQuit = 1;
    private const int IdToggleGender = 2;
    private const int IdMusic = 3;
    private const int IdAudio = 10;
    private PopupMenu? _menu;
    private bool _isFemale;
    public bool MusicAvailable { get; init; }
    public bool MusicEnabled { get; set; } = true;

    public event Action? QuitRequested;
    public event Action<bool>? GenderChanged;
    public event Action<SoundMode>? SoundModeChanged;
    public event Action<bool>? MusicChanged;

    /// <summary>托盘菜单在窗口收起时也可以使用。</summary>
    public override void _Ready()
    {
        if (DisplayServer.GetName() == "headless")
            return;

        var menu = new PopupMenu { Name = "TrayMenu" };
        menu.AddItem(ToggleLabel(), IdToggleGender);
        menu.AddSeparator();
        menu.AddRadioCheckItem("全部音效", IdAudio + (int)SoundMode.All);
        menu.AddRadioCheckItem("仅咬钩提醒", IdAudio + (int)SoundMode.BiteOnly);
        menu.AddRadioCheckItem("静音", IdAudio + (int)SoundMode.Muted);
        if (MusicAvailable)
        {
            menu.AddCheckItem("背景音乐", IdMusic);
            menu.SetItemChecked(menu.GetItemIndex(IdMusic), MusicEnabled);
        }
        menu.AddSeparator();
        menu.AddItem("退出 FinTale", IdQuit);
        menu.IdPressed += OnMenuIdPressed;
        _menu = menu;

        var indicator = new StatusIndicator
        {
            Name = "TrayIndicator",
            Tooltip = "FinTale 钓鱼物语",
            Icon = GD.Load<Texture2D>("res://assets/art/spring/app-icon.png"),
            Menu = new NodePath("TrayMenu"),
        };
        indicator.AddChild(menu);
        AddChild(indicator);
    }

    /// <summary>原生菜单需要手动更新单选标记。</summary>
    public void SetSoundMode(SoundMode mode)
    {
        if (_menu == null)
            return;
        foreach (SoundMode option in Enum.GetValues<SoundMode>())
            _menu.SetItemChecked(_menu.GetItemIndex(IdAudio + (int)option), option == mode);
        if (MusicAvailable)
            _menu.SetItemDisabled(_menu.GetItemIndex(IdMusic), mode != SoundMode.All);
    }

    /// <summary>把原生菜单选择转交给主窗口保存。</summary>
    private void OnMenuIdPressed(long id)
    {
        if (id == IdToggleGender)
        {
            _isFemale = !_isFemale;
            UpdateToggleLabel();
            GenderChanged?.Invoke(_isFemale);
        }
        else if (id == IdMusic && _menu != null)
        {
            MusicEnabled = !MusicEnabled;
            _menu.SetItemChecked(_menu.GetItemIndex(IdMusic), MusicEnabled);
            MusicChanged?.Invoke(MusicEnabled);
        }
        else if (id >= IdAudio && Enum.IsDefined((SoundMode)(id - IdAudio)))
        {
            var mode = (SoundMode)(id - IdAudio);
            SetSoundMode(mode);
            SoundModeChanged?.Invoke(mode);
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
