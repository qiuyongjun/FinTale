using FinTale.Collection;
using FinTale.Fishing;
using FinTale.Inventory;
using Godot;

namespace FinTale.UI;

/// <summary>图鉴页的单个图鉴格：已发现显示鱼图、最高品质星标、累计数量与新标记；未发现显示剪影与力度提示。</summary>
public partial class CompendiumSlotView : Control
{
    public const int SlotWidth = 50;
    public const int SlotHeight = 38;

    private static readonly Color SlotFill = new("122030");
    private static readonly Color SlotFillHover = new("193244");
    private static readonly Color SlotFillLocked = new("0f1824");
    private static readonly Color SlotBorder = new("315c62");
    private static readonly Color SlotBorderHover = new("f6b957");
    private static readonly Color SlotInnerLine = new("73b19a");
    private static readonly Color CountInk = new("fff0bd");
    private static readonly Color Shadow = new("0b1020d9");

    private TextureRect? _icon;
    private TextureRect? _qualityIcon;
    private Label? _count;
    private Label? _newBadge;
    private FishZone _zone;
    private bool _hover;
    private bool _discovered;
    private bool _lockedScene;

    public FishSpecies? Species { get; private set; }

    public override void _Ready()
    {
        TextureFilter = TextureFilterEnum.Nearest;
        MouseFilter = MouseFilterEnum.Ignore;
        BuildChildren();
    }

    /// <summary>未发现仅展示剪影，已发现展示本地纪录。</summary>
    public void SetEntry(FishSpecies species, CompendiumRecordData? record, FishZone zone, bool sceneLocked)
    {
        Species = species;
        _zone = zone;
        BuildChildren();
        _lockedScene = sceneLocked;
        _discovered = record != null && !sceneLocked;
        Texture2D? fishTexture = string.IsNullOrEmpty(species.SpritePath) ? null : GD.Load<Texture2D>(species.SpritePath);

        if (_discovered && record != null)
        {
            _icon!.Texture = fishTexture;
            _icon.Modulate = Colors.White;
            Texture2D? qualityTexture = InventorySlotView.LoadQualityIcon(record.BestQuality);
            _qualityIcon!.Texture = qualityTexture;
            _qualityIcon.Visible = qualityTexture != null;
            _count!.Text = record.Count > 9999 ? "×9999+" : $"×{record.Count}";
            _count.Visible = true;
            _newBadge!.Visible = !record.Read;
        }
        else
        {
            _icon!.Texture = fishTexture;
            _icon.Modulate = new Color(0, 0, 0, 0.76f);
            _qualityIcon!.Texture = null;
            _qualityIcon.Visible = false;
            _count!.Text = "";
            _count.Visible = false;
            _newBadge!.Visible = false;
        }
        QueueRedraw();
    }

    public void SetHover(bool hover)
    {
        if (_hover == hover)
            return;
        _hover = hover;
        QueueRedraw();
    }

    public override void _Draw()
    {
        Color fill = _hover ? SlotFillHover : _lockedScene ? SlotFillLocked : _discovered ? SlotFill : new Color("294556");
        Color border = _hover ? SlotBorderHover : _discovered ? SlotInnerLine : SlotBorder;
        DrawRect(new Rect2(0, 0, SlotWidth, SlotHeight), fill);
        DrawRect(new Rect2(2, 2, SlotWidth - 4, SlotHeight - 4), border, false, 1f);
        if (_hover)
        {
            DrawRect(new Rect2(1, 1, SlotWidth - 2, 1), new Color("fff0bd"));
            DrawRect(new Rect2(1, SlotHeight - 2, SlotWidth - 2, 1), new Color("b37945"));
        }
        else
        {
            DrawRect(new Rect2(4, 4, SlotWidth - 8, 1), new Color(SlotInnerLine.R, SlotInnerLine.G, SlotInnerLine.B, 0.35f));
        }

        if (!_discovered)
        {
            // 滚出分区标题后仍可从亮起的刻度辨认抛竿力度。
            for (int i = 0; i < 3; i++)
                DrawRect(new Rect2(12 + i * 9, 30, 8, 3),
                    i == (int)_zone ? CastPowerBar.ZoneColor(_zone) : SlotFillLocked);
        }
        if (_lockedScene)
            DrawLockGlyph();
    }

    private void DrawLockGlyph()
    {
        Vector2 o = new(37, 4);
        Color gold = new("b37945");
        DrawRect(new Rect2(o + new Vector2(2, 0), new Vector2(4, 1)), gold);
        DrawRect(new Rect2(o + new Vector2(1, 1), new Vector2(1, 2)), gold);
        DrawRect(new Rect2(o + new Vector2(6, 1), new Vector2(1, 2)), gold);
        DrawRect(new Rect2(o + new Vector2(0, 3), new Vector2(8, 5)), gold);
    }

    private void BuildChildren()
    {
        if (_icon != null)
            return;

        _icon = new TextureRect
        {
            Name = "FishIcon",
            Position = new Vector2(13, 3),
            Size = new Vector2(24, 24),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        AddChild(_icon);

        _qualityIcon = new TextureRect
        {
            Name = "QualityIcon",
            Position = new Vector2(34, 5),
            Size = new Vector2(12, 12),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false,
        };
        AddChild(_qualityIcon);

        _count = new Label
        {
            Name = "Count",
            Position = new Vector2(4, 24),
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
        _count.Size = new Vector2(42, 11);

        _newBadge = new Label
        {
            Name = "NewBadge",
            Text = "新",
            Position = new Vector2(2, 3),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false,
        };
        _newBadge.AddThemeFontSizeOverride("font_size", 8);
        _newBadge.AddThemeColorOverride("font_color", new Color("f6b957"));
        _newBadge.AddThemeColorOverride("font_shadow_color", Shadow);
        _newBadge.AddThemeConstantOverride("shadow_offset_x", 1);
        _newBadge.AddThemeConstantOverride("shadow_offset_y", 1);
        AddChild(_newBadge);
        _newBadge.Size = new Vector2(14, 11);
    }
}
