using FinTale.Inventory;
using Godot;

namespace FinTale.UI;

/// <summary>鱼篓里的单个物品格：鱼图、品质星标、数量，悬停时高亮边框。由 InventoryView 创建和定位。</summary>
public partial class InventorySlotView : Control
{
    public const int SlotWidth = 43;
    public const int SlotHeight = 35;

    private static readonly Color SlotFill = new("193246");
    private static readonly Color SlotFillHover = new("193244");
    private static readonly Color SlotFillSelected = new("22384a");
    private static readonly Color SlotBorder = new("315c62");
    private static readonly Color SlotBorderHover = new("f6b957");
    private static readonly Color SlotBorderSelected = new("fff0bd");
    private static readonly Color SlotInnerLine = new("73b19a");
    private static readonly Color CountInk = new("fff0bd");
    private static readonly Color Shadow = new("0b1020d9");

    private TextureRect? _icon;
    private TextureRect? _qualityIcon;
    private Label? _count;
    private Color _accent;
    private bool _hover;
    private bool _selected;
    private bool _locked;

    public override void _Ready()
    {
        TextureFilter = TextureFilterEnum.Nearest;
        MouseFilter = MouseFilterEnum.Ignore;
        BuildChildren();
    }

    /// <summary>绑定要显示的物品并刷新图标、品质和数量。</summary>
    public void SetItem(InventoryItem item)
    {
        _accent = item.QualityRank > 0 ? QualityColor(item.Quality) : SlotInnerLine;
        BuildChildren();

        _icon!.Texture = string.IsNullOrEmpty(item.SpritePath) ? null : GD.Load<Texture2D>(item.SpritePath);

        Texture2D? qualityTexture = LoadQualityIcon(item.Quality);
        _qualityIcon!.Texture = qualityTexture;
        _qualityIcon.Visible = qualityTexture != null;

        _locked = item.Locked;
        _count!.Text = $"×{item.Count}";
        QueueRedraw();
    }

    /// <summary>仅在鼠标进出时刷新描边。</summary>
    public void SetHover(bool hover)
    {
        if (_hover == hover)
            return;
        _hover = hover;
        QueueRedraw();
    }

    /// <summary>选中态：边框换成亮色并加深底色，与出售/锁定操作栏对应。</summary>
    public void SetSelected(bool selected)
    {
        if (_selected == selected)
            return;
        _selected = selected;
        QueueRedraw();
    }

    public override void _Draw()
    {
        Color fill = _selected ? SlotFillSelected : _hover ? SlotFillHover : SlotFill;
        Color border = _selected ? SlotBorderSelected : _hover ? SlotBorderHover : SlotBorder;
        DrawRect(new Rect2(0, 0, SlotWidth, SlotHeight), fill);
        DrawRect(new Rect2(1, 1, SlotWidth - 2, SlotHeight - 2), border, false, 1f);
        DrawRect(new Rect2(2, 23, SlotWidth - 4, 10), _selected ? new Color("644328") : new Color("101928"));
        DrawRect(new Rect2(15, 1, 13, 1), _accent);
        if (_selected)
        {
            // 角标保持选中目标可辨，即使鼠标已移到另一格。
            for (int x = 0; x < SlotWidth; x += SlotWidth - 6)
            {
                DrawRect(new Rect2(x, 0, 6, 2), SlotBorderHover);
                DrawRect(new Rect2(x, SlotHeight - 2, 6, 2), SlotBorderHover);
            }
        }
        DrawLockGlyph();
    }

    /// <summary>左上角的像素锁标记（收藏锁定）；锁在格子自绘层，不与鱼图、星标、数量重叠。</summary>
    private void DrawLockGlyph()
    {
        if (!_locked)
            return;
        Vector2 o = new(3, 3);
        Color gold = new("f6b957");
        Color dark = new("2a1a12");
        // 深色衬底保证在深色格子上也清晰
        DrawRect(new Rect2(o + new Vector2(-1, -1), new Vector2(10, 10)), new Color("0b1020cc"));
        // 锁梁
        DrawRect(new Rect2(o + new Vector2(2, 0), new Vector2(4, 1)), gold);
        DrawRect(new Rect2(o + new Vector2(1, 1), new Vector2(1, 2)), gold);
        DrawRect(new Rect2(o + new Vector2(6, 1), new Vector2(1, 2)), gold);
        // 锁体与钥匙孔
        DrawRect(new Rect2(o + new Vector2(0, 3), new Vector2(8, 5)), gold);
        DrawRect(new Rect2(o + new Vector2(3, 4), new Vector2(2, 2)), dark);
        DrawRect(new Rect2(o + new Vector2(3, 6), new Vector2(2, 1)), dark);
    }

    private void BuildChildren()
    {
        if (_icon != null)
            return;

        _icon = new TextureRect
        {
            Name = "FishIcon",
            Position = new Vector2(10, 1),
            Size = new Vector2(24, 24),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        AddChild(_icon);

        _qualityIcon = new TextureRect
        {
            Name = "QualityIcon",
            Position = new Vector2(30, 3),
            Size = new Vector2(10, 10),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false,
        };
        AddChild(_qualityIcon);

        _count = new Label
        {
            Name = "Count",
            Position = new Vector2(2, 22),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _count.AddThemeFontSizeOverride("font_size", 8);
        _count.AddThemeColorOverride("font_color", CountInk);
        _count.AddThemeColorOverride("font_shadow_color", Shadow);
        _count.AddThemeConstantOverride("shadow_offset_x", 1);
        _count.AddThemeConstantOverride("shadow_offset_y", 1);
        AddChild(_count);
        // 字号覆盖与入树之后才设置 Size，避免 Label 按默认字号被撑高后把数量文字压到格子底边
        _count.Size = new Vector2(39, 11);
    }

    /// <summary>品质文字色（与结算卡片一致）。</summary>
    public static Color QualityColor(string? quality) => quality switch
    {
        ItemQuality.Silver => new Color("b7dcff"),
        ItemQuality.Gold => new Color("ffd764"),
        ItemQuality.Iridium => new Color("e6a8ff"),
        _ => new Color("d5e2d4"),
    };

    /// <summary>品质星标贴图路径；普通品质没有星标。</summary>
    private static string? QualityIconPath(string? quality) => quality switch
    {
        ItemQuality.Silver => "res://assets/art/fish/silver.png",
        ItemQuality.Gold => "res://assets/art/fish/gold.png",
        ItemQuality.Iridium => "res://assets/art/fish/iridium.png",
        _ => null,
    };

    /// <summary>星标原图 48×48 中只有左下 24×24 有图案，这里裁出实际星标区域再缩小显示。</summary>
    public static Texture2D? LoadQualityIcon(string? quality)
    {
        string? path = QualityIconPath(quality);
        if (path == null)
            return null;
        return new AtlasTexture
        {
            Atlas = GD.Load<Texture2D>(path),
            Region = new Rect2(0, 24, 24, 24),
        };
    }
}
