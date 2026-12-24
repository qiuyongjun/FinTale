using System.Collections.Generic;
using FinTale.Collection;
using FinTale.Fishing;
using Godot;

namespace FinTale.UI;

/// <summary>首次发现/解锁/集齐时的结算进度；重复钓获补齐全铱星时也会生成（NewDiscovery 为 false）。</summary>
public readonly record struct DiscoverySummary(
    bool NewDiscovery,
    string SceneName,
    SceneProgress Progress,
    string Unlocked,
    bool NewIridiumCompletion,
    bool AllScenesCompleted,
    int OverallDiscovered,
    int OverallTotal);

/// <summary>显示钓获或跑鱼的结算卡片。</summary>
public partial class FishingSettlementView : Control
{
    private const float IntroSeconds = 0.18f;

    public bool CanDismiss => IsVisibleInTree() && _age >= IntroSeconds;

    private static readonly Color Backdrop = new("091723b8");
    private static readonly Color Panel = new("241d32f5");
    private static readonly Color PanelDeep = new("171b2af5");
    private static readonly Color Ink = new("fff0bd");
    private static readonly Color MutedInk = new("b8c7bd");
    private static readonly Color Gold = new("f6b957");

    private FishCatch? _catch;
    private TextureRect _fishIcon = null!;
    private TextureRect _qualityIcon = null!;
    private Label _title = null!;
    private Label _discoveryTitle = null!;
    private Label _progress = null!;
    private Label _unlock = null!;
    private DiscoverySummary? _summary;
    private Label _name = null!;
    private Label _quality = null!;
    private Label _price = null!;
    private Label _description = null!;
    private Label _difficulty = null!;
    private Label _hint = null!;
    private float _age;
    private float _pulse;
    private bool _shown;

    /// <summary>建立结算卡片的文字和像素素材层。</summary>
    public override void _Ready()
    {
        TextureFilter = TextureFilterEnum.Nearest;
        MouseFilter = MouseFilterEnum.Ignore;
        BuildContent();
        Visible = false;
    }

    /// <summary>处理入场、提示闪烁和像素重绘。</summary>
    public override void _Process(double delta)
    {
        if (!_shown || !IsVisibleInTree())
            return;

        _age += (float)delta;
        _pulse += (float)delta;
        float intro = Mathf.Clamp(_age / IntroSeconds, 0f, 1f);
        _hint.Visible = CanDismiss;
        float eased = 1f - Mathf.Pow(1f - intro, 3f);
        Scale = Vector2.One * Mathf.Lerp(0.96f, 1f, eased);
        Modulate = new Color(1f, 1f, 1f, eased);
        QueueRedraw();
    }

    /// <summary>跑鱼直接显示，只有成功钓获需要等上鱼动画结束。</summary>
    public void SetResult(FishingSession session, bool catchReady, DiscoverySummary? summary)
    {
        if (session.Phase == FishingPhase.Result && !session.IsSuccess)
        {
            if (!_shown)
                ShowEscape(session);
            return;
        }

        FishCatch? fish = session.Catch;
        if (fish == null || !catchReady)
        {
            _shown = false;
            Visible = false;
            _catch = null;
            return;
        }

        bool changed = _catch != fish;
        _catch = fish;
        if (changed)
        {
            ApplyDiscovery(summary);
            ApplyCatch(fish);
        }

        if (!_shown)
        {
            _age = 0f;
            Scale = Vector2.One * 0.96f;
            Modulate = Colors.Transparent;
        }
        _shown = true;
        Visible = true;
    }

    /// <summary>只展示本竿抽中的鱼，不生成渔获或图鉴奖励。</summary>
    private void ShowEscape(FishingSession session)
    {
        bool missed = session.Failure == FailureReason.MissedBite;
        ApplyDiscovery(null);
        _title.Text = "跑鱼了";
        _fishIcon.Texture = GD.Load<Texture2D>(session.FishSpritePath);
        _name.Text = session.FishDisplayName;
        _qualityIcon.Visible = _quality.Visible = _difficulty.Visible = false;
        _price.Text = missed ? "没及时抬竿" : "遛鱼时脱钩";
        _description.Text = missed ? "下次看到鱼讯，及时点击抬竿。" : "按住上升，松开下降，让绿条跟住鱼。";
        _age = IntroSeconds;
        Scale = Vector2.One;
        Modulate = Colors.White;
        _shown = Visible = _hint.Visible = true;
        QueueRedraw();
    }

    /// <summary>首次收录使用专属标题，同时展示解锁与收集进度，保留完整的鱼种介绍。</summary>
    private void ApplyDiscovery(DiscoverySummary? summary)
    {
        _summary = summary;
        _title.Visible = summary == null;
        _discoveryTitle.Visible = _progress.Visible = summary != null;
        if (summary is not { } entry)
        {
            _unlock.Visible = false;
            _hint.HorizontalAlignment = HorizontalAlignment.Center;
            return;
        }

        SceneProgress progress = entry.Progress;
        _discoveryTitle.Text = entry.NewDiscovery
            ? progress.Completed ? "图鉴集齐" : "图鉴新收录"
            : entry.NewIridiumCompletion ? "全铱星达成" : "图鉴进度";
        _progress.Text = entry.NewDiscovery
            ? $"{entry.SceneName}  {progress.Discovered} / {progress.Total}"
            : entry.NewIridiumCompletion
                ? $"{entry.SceneName}  铱星 {progress.IridiumCount} / {progress.IridiumTotal}"
                : $"{entry.SceneName}  {progress.Discovered} / {progress.Total}";
        string unlockText = BuildProgressText(entry);
        _unlock.Text = unlockText;
        _unlock.Visible = unlockText.Length > 0;
        _hint.HorizontalAlignment = _unlock.Visible ? HorizontalAlignment.Right : HorizontalAlignment.Center;
    }

    /// <summary>同一竿首次收录且补齐全铱星时，在底行保留铱星提示。</summary>
    private static string BuildProgressText(DiscoverySummary entry)
    {
        var parts = new List<string>();
        if (entry.Unlocked.Length > 0)
            parts.Add($"已解锁{entry.Unlocked}钓场");
        if (entry.AllScenesCompleted)
            parts.Add($"三场景图鉴完成 · {entry.OverallDiscovered}/{entry.OverallTotal}");
        if (entry.NewDiscovery && entry.NewIridiumCompletion)
            parts.Add("全铱星达成");
        return string.Join(" · ", parts);
    }

    /// <summary>把渔获数据映射到像素图标、品质色和说明文字。</summary>
    private void ApplyCatch(FishCatch fish)
    {
        _title.Text = "钓获成功";
        _quality.Visible = _difficulty.Visible = true;
        _fishIcon.Texture = GD.Load<Texture2D>(fish.SpritePath);
        _qualityIcon.Texture = InventorySlotView.LoadQualityIcon(fish.Quality);
        _qualityIcon.Visible = _qualityIcon.Texture != null;

        Color qualityColor = fish.Quality switch
        {
            "银星" => new Color("b7dcff"),
            "金星" => new Color("ffd764"),
            "铱星" => new Color("e6a8ff"),
            _ => new Color("d5e2d4"),
        };
        _name.Text = fish.Name;
        _quality.Text = fish.LengthCm > 0 ? $"品质  {fish.Quality} · {fish.LengthCm} cm" : $"品质  {fish.Quality}";
        _quality.AddThemeColorOverride("font_color", qualityColor);
        _price.Text = $"{fish.Price} 金币";
        _description.Text = fish.Description;
        _difficulty.Text = fish.Difficulty <= 0 ? "直接收取" : $"难度  {fish.Difficulty}";
        QueueRedraw();
    }

    /// <summary>创建卡片上的文字节点，并统一使用最近邻像素风格。</summary>
    private void BuildContent()
    {
        _title = AddLabel("钓获成功", 16, Ink, new Rect2(24, 16, 240, 24));
        _title.HorizontalAlignment = HorizontalAlignment.Center;
        _discoveryTitle = AddLabel("", 15, Gold, new Rect2(44, 16, 100, 24));
        _progress = AddLabel("", 11, Ink, new Rect2(148, 13, 114, 19));
        _progress.HorizontalAlignment = HorizontalAlignment.Right;
        _unlock = AddLabel("", 10, Gold, new Rect2(24, 198, 192, 22));

        _fishIcon = AddTexture(new Rect2(32, 58, 64, 64));
        _qualityIcon = AddTexture(new Rect2(75, 94, 24, 24));

        _name = AddLabel("", 14, Ink, new Rect2(118, 53, 142, 22));
        _name.HorizontalAlignment = HorizontalAlignment.Left;
        _quality = AddLabel("", 10, MutedInk, new Rect2(118, 75, 142, 18));
        _quality.HorizontalAlignment = HorizontalAlignment.Left;
        _price = AddLabel("", 17, Gold, new Rect2(118, 95, 142, 26));
        _price.HorizontalAlignment = HorizontalAlignment.Left;
        _description = AddLabel("", 9, MutedInk, new Rect2(26, 149, 236, 42));
        _description.HorizontalAlignment = HorizontalAlignment.Center;
        _description.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _difficulty = AddLabel("", 10, Ink, new Rect2(118, 122, 55, 18));
        _difficulty.HorizontalAlignment = HorizontalAlignment.Left;
        _hint = AddLabel("点击继续", 10, new Color("ffe6a0"), new Rect2(24, 201, 240, 16));
        _hint.HorizontalAlignment = HorizontalAlignment.Center;
    }

    /// <summary>创建一块保持原始像素采样的贴图控件。</summary>
    private TextureRect AddTexture(Rect2 rect)
    {
        var texture = new TextureRect
        {
            Position = rect.Position,
            Size = rect.Size,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        AddChild(texture);
        return texture;
    }

    /// <summary>创建带轻微像素阴影的标签。</summary>
    private Label AddLabel(string text, int fontSize, Color color, Rect2 rect)
    {
        var label = new Label
        {
            Text = text,
            Position = rect.Position,
            Size = rect.Size,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        label.AddThemeFontSizeOverride("font_size", fontSize);
        label.AddThemeColorOverride("font_color", color);
        label.AddThemeColorOverride("font_shadow_color", new Color("0b1020d9"));
        label.AddThemeConstantOverride("shadow_offset_x", 1);
        label.AddThemeConstantOverride("shadow_offset_y", 1);
        AddChild(label);
        return label;
    }

    /// <summary>绘制半透明水面遮罩、像素边框、鱼卡片和难度刻度。</summary>
    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), Backdrop);

        Rect2 panel = new(10, 8, 268, 220);
        DrawRect(new Rect2(panel.Position + new Vector2(2, 3), panel.Size), new Color("0b101bcc"));
        DrawRect(panel, Panel);
        DrawRect(new Rect2(panel.Position + Vector2.One * 3, panel.Size - Vector2.One * 6), PanelDeep, false, 2f);
        DrawRect(new Rect2(22, 46, 244, 1), new Color("8c5b4d"));
        DrawRect(new Rect2(22, 47, 244, 1), new Color("3d3650"));

        Rect2 fishCard = new(22, 51, 84, 89);
        DrawRect(fishCard, new Color("122b3a"));
        DrawRect(new Rect2(fishCard.Position + Vector2.One * 2, fishCard.Size - Vector2.One * 4),
            _summary.HasValue ? Gold : new Color("315c62"), false, 2f);
        DrawRect(new Rect2(22, 145, 244, 1), new Color("3d3650"));
        DrawRect(new Rect2(22, 194, 244, 1), new Color("3d3650"));

        if (_catch is { Difficulty: > 0 })
        {
            // 难度分值按配置档位显示，避免 41 分以上都显示满格。
            int filled = FishingRules.ProfileForDifficulty(_catch.Difficulty) switch
            {
                FishProfiles.Easy => 1,
                FishProfiles.Normal => 2,
                FishProfiles.Hard => 3,
                FishProfiles.Expert => 4,
                _ => 5,
            };
            for (int i = 0; i < 5; i++)
            {
                Color pip = i < filled ? new Color("f6b957") : new Color("463e4e");
                DrawRect(new Rect2(174 + i * 14, 130, 7, 5), pip);
                if (i < filled)
                    DrawRect(new Rect2(176 + i * 14, 128, 3, 2), pip);
            }
        }

        float blink = 0.55f + Mathf.Sin(_pulse * 4.5f) * 0.25f;
        if (!_unlock.Visible)
        {
            DrawRect(new Rect2(114, 210, 4, 4), new Color(1f, 0.82f, 0.42f, blink));
            DrawRect(new Rect2(171, 210, 4, 4), new Color(1f, 0.82f, 0.42f, blink));
        }

        if (_summary is { } summary)
        {
            DrawDiscovery(summary);
            return;
        }

        // 标题两侧的像素装饰，水平线对齐标题文字视觉中心（y=28）。
        DrawRect(new Rect2(77, 28, 26, 1), new Color("d98a54"));
        DrawRect(new Rect2(184, 28, 26, 1), new Color("d98a54"));
        DrawRect(new Rect2(89, 26, 2, 5), new Color("f6b957"));
        DrawRect(new Rect2(196, 26, 2, 5), new Color("f6b957"));
    }

    /// <summary>首次发现让收集进度涨一格；重复钓获补齐全铱星时改为展示铱星进度。</summary>
    private void DrawDiscovery(DiscoverySummary entry)
    {
        SceneProgress progress = entry.Progress;
        DrawRect(new Rect2(29, 20, 4, 16), Gold);
        DrawRect(new Rect2(23, 26, 16, 4), Gold);
        DrawRect(new Rect2(27, 24, 8, 8), Ink);
        DrawRect(new Rect2(150, 34, 112, 4), new Color("49384a"));
        float gained = Mathf.Clamp(_age / 0.45f, 0f, 1f);
        float fraction;
        if (entry.NewDiscovery)
            fraction = (progress.Discovered - 1 + gained) / Mathf.Max(1, progress.Total);
        else if (entry.NewIridiumCompletion)
            fraction = (progress.IridiumCount - 1 + gained) / Mathf.Max(1, progress.IridiumTotal);
        else
            fraction = progress.Completed ? 1f : (float)progress.Discovered / Mathf.Max(1, progress.Total);
        fraction = Mathf.Clamp(fraction, 0f, 1f);
        DrawRect(new Rect2(150, 34, Mathf.Round(112 * fraction), 4), Gold);
    }
}
