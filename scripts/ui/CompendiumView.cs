using System;
using System.Collections.Generic;
using System.Linq;
using FinTale.Collection;
using FinTale.Fishing;
using FinTale.Inventory;
using Godot;

namespace FinTale.UI;

/// <summary>
/// 图鉴页从主界面打开。顶部场景按钮循环浏览河流/海洋/地下河（不改变实际钓场），
/// 分类筛选覆盖六类图鉴，底部可只看未收集。按力度分组、每行四格可滚动；
/// 未发现显示剪影与力度提示，已发现悬停展示图片、介绍与本地纪录，点击点亮已读。
/// 所有输入由 MainWindow 轮询转交，面板本身不依赖 Godot GUI 事件。
/// </summary>
public partial class CompendiumView : Control
{
    private const int Columns = 4;
    private const int GapX = 8;
    private const int GapY = 4;
    private const float HeaderHeight = 18f;
    private const float ZoneGap = 4f;
    private const int ScrollNotchStep = CompendiumSlotView.SlotHeight + GapY;

    private static readonly Rect2 PanelRect = new(10, 8, 268, 220);
    private static readonly Rect2 CloseRect = new(250, 12, 20, 20);
    private static readonly Rect2 SceneButtonRect = new(104, 13, 74, 18);
    private static readonly Rect2 CategoryButtonRect = new(180, 13, 66, 18);
    private static readonly Rect2 GridRect = new(26, 42, 224, 144);
    private static readonly Rect2 ScrollTrack = new(260, 42, 6, 144);
    private static readonly Rect2 ScrollHit = new(254, 40, 18, 148);
    private static readonly Rect2 UncollectedRect = new(190, 204, 76, 16);

    private const int TooltipWidth = 118;
    private const int TooltipPadX = 8;
    private const int TooltipTextWidth = TooltipWidth - TooltipPadX * 2;
    private const float TooltipBandTop = 38f;
    private const float TooltipBandBottom = 188f;

    private static readonly Color Backdrop = new("091723b8");
    private static readonly Color Panel = new("241d32f5");
    private static readonly Color PanelDeep = new("171b2af5");
    private static readonly Color Ink = new("fff0bd");
    private static readonly Color MutedInk = new("b8c7bd");
    private static readonly Color Gold = new("f6b957");
    private static readonly Color DividerLight = new("8c5b4d");
    private static readonly Color DividerDark = new("3d3650");
    private static readonly Color Shadow = new("0b1020d9");
    private static readonly Color ButtonBg = new("171b2af0");
    private static readonly Color ButtonBgHover = new("3a2c44");

    private enum CategoryFilter
    {
        All,
        Common,
        NightMarket,
        Legendary,
        LegendaryII,
        CrabPot,
        Other,
    }

    private readonly List<CompendiumSlotView> _slots = new();
    private readonly List<(FishSpecies Species, FishZone Zone, Vector2 Position)> _entries = new();

    private FishCatalog? _catalog;
    private CompendiumService? _compendium;
    private string _currentSceneId = "river";
    private string _viewSceneId = "river";
    private CategoryFilter _category = CategoryFilter.All;
    private bool _uncollectedOnly;

    private Control _panelRoot = null!;
    private Control _viewport = null!;
    private Control _content = null!;
    private Label _infoLabel = null!;
    private Label _totalLabel = null!;
    private Label _emptyLabel = null!;
    private PixelButton _sceneButton = null!;
    private PixelButton _categoryButton = null!;
    private FishingCondition _condition;
    private PixelButton _uncollectedButton = null!;
    private Panel _tooltip = null!;
    private ColorRect _tipDividerTop = null!;

    private Label _tipName = null!;
    private Label _tipMeta = null!;
    private Label _tipRecord = null!;
    private Label _tipLength = null!;
    private Label _tipAvailability = null!;
    private Label _tipStatus = null!;
    private Label _tipDesc = null!;

    private bool _open;
    private int _scrollPx;
    private int _maxScrollPx;
    private int _wheelAccum;
    private bool _draggingScrollbar;
    private float _dragOffset;
    private bool _closeHover;
    private bool _scrollbarHover;
    private int _hoverIndex = -1;
    private bool _hasCursor;
    private Vector2 _lastCursor;

    public bool IsOpen => _open;

    /// <summary>点击已发现的图鉴格，请求把该格标记为已读并保存。</summary>
    public event Action<string, string>? EntryReadRequested;

    public override void _Ready()
    {
        TextureFilter = TextureFilterEnum.Nearest;
        MouseFilter = MouseFilterEnum.Ignore;
        BuildUi();
    }

    /// <summary>跨时段后即使鼠标未移动，也刷新当前条目的可钓状态。</summary>
    public void SetCondition(FishingCondition condition)
    {
        if (_condition == condition)
            return;
        _condition = condition;
        if (_open)
            UpdateTooltip();
    }

    /// <summary>打开图鉴并默认显示当前钓场场景；关闭确认框等状态。</summary>
    public void Open(FishCatalog catalog, CompendiumService compendium, string currentSceneId)
    {
        _catalog = catalog;
        _compendium = compendium;
        _currentSceneId = currentSceneId;
        _viewSceneId = catalog.TryGetScene(currentSceneId, out _) ? currentSceneId : compendium.InitialSceneId();
        _category = CategoryFilter.All;
        _uncollectedOnly = false;
        _open = true;
        _scrollPx = 0;
        _wheelAccum = 0;
        _draggingScrollbar = false;
        _closeHover = false;
        _scrollbarHover = false;
        _hoverIndex = -1;
        _hasCursor = false;
        _tooltip.Visible = false;
        ClearButtonHovers();
        _panelRoot.Visible = true;
        Reload(resetScroll: true);
        QueueRedraw();
    }

    /// <summary>图鉴状态变化（已读/新纪录）后刷新当前显示。</summary>
    public void Refresh()
    {
        if (!_open || _catalog == null || _compendium == null)
            return;
        Reload(resetScroll: false);
        QueueRedraw();
    }

    public void Close()
    {
        _open = false;
        _draggingScrollbar = false;
        _closeHover = false;
        _scrollbarHover = false;
        _hoverIndex = -1;
        _hasCursor = false;
        _wheelAccum = 0;
        _tooltip.Visible = false;
        ClearButtonHovers();
        _panelRoot.Visible = false;
        QueueRedraw();
    }

    /// <summary>返回主按钮按下处理结果（沿用鱼篓的关闭语义）。</summary>
    public InventoryPressResult HandlePress(Vector2 local)
    {
        if (!_open || _catalog == null || _compendium == null)
            return InventoryPressResult.KeepOpen;

        _hasCursor = true;
        _lastCursor = local;

        if (CloseRect.HasPoint(local))
            return InventoryPressResult.CloseButton;
        if (!PanelRect.HasPoint(local))
            return InventoryPressResult.CloseOutside;

        if (SceneButtonRect.HasPoint(local))
        {
            _viewSceneId = NextSceneId();
            Reload(resetScroll: true);
            return InventoryPressResult.KeepOpen;
        }
        if (CategoryButtonRect.HasPoint(local))
        {
            _category = (CategoryFilter)(((int)_category + 1) % Enum.GetValues<CategoryFilter>().Length);
            Reload(resetScroll: true);
            return InventoryPressResult.KeepOpen;
        }
        if (UncollectedRect.HasPoint(local))
        {
            _uncollectedOnly = !_uncollectedOnly;
            Reload(resetScroll: true);
            return InventoryPressResult.KeepOpen;
        }

        if (_maxScrollPx > 0 && ScrollHit.HasPoint(local))
        {
            Rect2 thumb = ScrollbarThumbRect();
            if (thumb.HasPoint(local))
            {
                _draggingScrollbar = true;
                _dragOffset = local.Y - thumb.Position.Y;
                UpdateHoverStates(false, true, -1);
            }
            else
            {
                int page = (int)GridRect.Size.Y;
                SetScroll(local.Y < thumb.Position.Y ? _scrollPx - page : _scrollPx + page);
                UpdateHover(local);
            }
            return InventoryPressResult.KeepOpen;
        }

        int index = SlotIndexAt(local);
        if (index >= 0 && _compendium.IsUnlocked(_viewSceneId))
        {
            FishSpecies species = _entries[index].Species;
            if (_compendium.IsDiscovered(_viewSceneId, species.Id))
                EntryReadRequested?.Invoke(_viewSceneId, species.Id);
        }
        return InventoryPressResult.KeepOpen;
    }

    public void HandleRelease()
    {
        _draggingScrollbar = false;
    }

    public void HandleCursor(Vector2 local)
    {
        if (!_open)
            return;
        _hasCursor = true;
        _lastCursor = local;
        if (_draggingScrollbar)
        {
            Rect2 thumb = ScrollbarThumbRect();
            float travel = ScrollTrack.Size.Y - thumb.Size.Y;
            float t = travel <= 0f
                ? 0f
                : Mathf.Clamp((local.Y - _dragOffset - ScrollTrack.Position.Y) / travel, 0f, 1f);
            SetScroll(Mathf.RoundToInt(t * _maxScrollPx));
            UpdateHoverStates(false, true, -1);
            return;
        }
        UpdateHover(local);
    }

    public void ClearHover()
    {
        _hasCursor = false;
        if (!_open)
            return;
        UpdateHoverStates(false, false, -1);
        ClearButtonHovers();
    }

    public void ScrollByWheelDelta(int delta)
    {
        if (!_open || _maxScrollPx <= 0)
        {
            _wheelAccum = 0;
            return;
        }
        _wheelAccum += delta;
        bool changed = false;
        while (_wheelAccum >= 120)
        {
            _wheelAccum -= 120;
            int before = _scrollPx;
            SetScroll(_scrollPx - ScrollNotchStep);
            changed |= before != _scrollPx;
        }
        while (_wheelAccum <= -120)
        {
            _wheelAccum += 120;
            int before = _scrollPx;
            SetScroll(_scrollPx + ScrollNotchStep);
            changed |= before != _scrollPx;
        }
        if (changed && _hasCursor && !_draggingScrollbar)
            UpdateHover(_lastCursor);
    }

    public override void _Draw()
    {
        if (!_open)
            return;

        DrawRect(new Rect2(0, 0, InventoryView.SceneWidth, InventoryView.SceneHeight), Backdrop);
        DrawRect(new Rect2(PanelRect.Position + new Vector2(2, 3), PanelRect.Size), new Color("0b101bcc"));
        DrawRect(PanelRect, Panel);
        DrawRect(new Rect2(PanelRect.Position + Vector2.One * 3, PanelRect.Size - Vector2.One * 6), PanelDeep, false, 2f);
        DrawRect(new Rect2(22, 36, 244, 1), DividerLight);
        DrawRect(new Rect2(22, 37, 244, 1), DividerDark);
        DrawRect(new Rect2(22, 190, 244, 1), DividerLight);
        DrawRect(new Rect2(22, 191, 244, 1), DividerDark);
        DrawBookGlyph(new Vector2(23, 17));

        if (_closeHover)
            DrawRect(CloseRect, new Color("3a2c44"));
        DrawCloseGlyph();

        if (_maxScrollPx > 0)
        {
            DrawRect(ScrollTrack, new Color("120f1c"));
            DrawRect(ScrollTrack, DividerDark, false, 1f);
            Rect2 thumb = ScrollbarThumbRect();
            Color thumbColor = _draggingScrollbar ? Ink : _scrollbarHover ? Gold : new Color("b37945");
            DrawRect(thumb, thumbColor);
            DrawRect(new Rect2(thumb.Position, new Vector2(thumb.Size.X, 1)), new Color("ffe6a0"));
        }
    }

    private void BuildUi()
    {
        _panelRoot = new Control
        {
            Name = "PanelRoot",
            Position = Vector2.Zero,
            Size = new Vector2(InventoryView.SceneWidth, InventoryView.SceneHeight),
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false,
        };
        AddChild(_panelRoot);

        _viewport = new Control
        {
            Name = "EntriesViewport",
            Position = GridRect.Position,
            Size = GridRect.Size,
            ClipContents = true,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _panelRoot.AddChild(_viewport);

        _content = new Control
        {
            Name = "EntriesContent",
            Position = Vector2.Zero,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _viewport.AddChild(_content);

        AddLabel(_panelRoot, "鱼类图鉴", 14, Ink, new Rect2(42, 12, 60, 22), HorizontalAlignment.Left);
        _sceneButton = CreateButton(_panelRoot, SceneButtonRect, 10);
        _categoryButton = CreateButton(_panelRoot, CategoryButtonRect, 10);

        _emptyLabel = AddLabel(_panelRoot, "没有符合条件的图鉴条目", 11, MutedInk, new Rect2(24, 42, 232, 144),
            HorizontalAlignment.Center, VerticalAlignment.Center);
        _emptyLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;

        _totalLabel = AddLabel(_panelRoot, "", 8, MutedInk, new Rect2(22, 192, 244, 12), HorizontalAlignment.Center);
        _infoLabel = AddLabel(_panelRoot, "", 9, Ink, new Rect2(22, 204, 166, 20), HorizontalAlignment.Center);
        _infoLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _uncollectedButton = CreateButton(_panelRoot, UncollectedRect, 9);
        _uncollectedButton.Label.Text = "只看未收集";

        BuildTooltip();
        UpdateButtonLabels();
    }

    /// <summary>复用同一张浮层，避免悬停时重复创建控件。</summary>
    private void BuildTooltip()
    {
        _tooltip = new Panel
        {
            Name = "EntryTooltip",
            Size = new Vector2(TooltipWidth, 120),
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false,
        };
        var style = new StyleBoxFlat
        {
            BgColor = new Color("171b2afa"),
            BorderColor = DividerLight,
            BorderWidthLeft = 2,
            BorderWidthRight = 2,
            BorderWidthTop = 2,
            BorderWidthBottom = 2,
            ShadowColor = new Color("0b101bcc"),
            ShadowSize = 2,
            ShadowOffset = new Vector2(2, 3),
        };
        _tooltip.AddThemeStyleboxOverride("panel", style);
        _panelRoot.AddChild(_tooltip);

        _tipName = AddLabel(_tooltip, "", 12, Ink, new Rect2(TooltipPadX, 6, TooltipTextWidth, 18), HorizontalAlignment.Left);
        _tipMeta = AddLabel(_tooltip, "", 8, MutedInk, new Rect2(TooltipPadX, 25, TooltipTextWidth, 12), HorizontalAlignment.Left);
        _tipRecord = AddLabel(_tooltip, "", 8, Ink, new Rect2(TooltipPadX, 38, TooltipTextWidth, 12), HorizontalAlignment.Left);
        _tipLength = AddLabel(_tooltip, "", 9, Ink, new Rect2(TooltipPadX, 51, TooltipTextWidth, 12), HorizontalAlignment.Left);
        _tipAvailability = AddLabel(_tooltip, "", 8, MutedInk, new Rect2(TooltipPadX, 64, TooltipTextWidth, 24),
            HorizontalAlignment.Left, VerticalAlignment.Top);
        _tipAvailability.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _tipStatus = AddLabel(_tooltip, "", 9, Gold, new Rect2(TooltipPadX, 88, TooltipTextWidth, 12), HorizontalAlignment.Left);
        _tipDividerTop = AddSeparator(_tooltip, new Rect2(TooltipPadX, 102, TooltipTextWidth, 1), DividerDark);

        _tipDesc = AddLabel(_tooltip, "", 9, MutedInk, new Rect2(TooltipPadX, 106, TooltipTextWidth, 26),
            HorizontalAlignment.Left, VerticalAlignment.Top);
        _tipDesc.AddThemeConstantOverride("line_spacing", 0);
        _tipDesc.AutowrapMode = TextServer.AutowrapMode.WordSmart;
    }

    /// <summary>按当前场景、分类与未收集筛选重建分组网格与统计。</summary>
    private void Reload(bool resetScroll)
    {
        if (_catalog == null || _compendium == null)
            return;

        foreach (Node child in _content.GetChildren())
        {
            _content.RemoveChild(child);
            child.QueueFree();
        }
        _slots.Clear();
        _entries.Clear();
        _hoverIndex = -1;
        _tooltip.Visible = false;

        SceneCatalog scene = _catalog.GetScene(_viewSceneId);
        bool sceneUnlocked = _compendium.IsUnlocked(_viewSceneId);
        float contentY = 0f;
        int offsetX = (int)((GridRect.Size.X - (Columns * CompendiumSlotView.SlotWidth + (Columns - 1) * GapX)) / 2f);

        foreach (FishZone zone in new[] { FishZone.Near, FishZone.Middle, FishZone.Far })
        {
            List<SceneSlot> zoneSlots = scene.SlotsFor(zone).ToList();
            List<SceneSlot> visible = zoneSlots.Where(slot =>
            {
                if (!_catalog.TryGetSpecies(slot.FishId, out FishSpecies species))
                    return false;
                bool discovered = sceneUnlocked && _compendium.IsDiscovered(_viewSceneId, slot.FishId);
                return MatchesFilter(species, discovered);
            }).ToList();
            if (visible.Count == 0)
                continue;

            int discoveredInZone = zoneSlots.Count(slot => sceneUnlocked && _compendium.IsDiscovered(_viewSceneId, slot.FishId));
            Color accent = CastPowerBar.ZoneColor(zone);
            AddSeparator(_content, new Rect2(0, contentY + 3, 3, 10), accent);
            Label header = AddLabel(_content, CastZones.Label(zone), 10, accent,
                new Rect2(8, contentY, 34, 16), HorizontalAlignment.Left);
            header.Name = $"ZoneHeader_{zone}";
            string hint = zone switch { FishZone.Near => "轻抛", FishZone.Middle => "中等力度", _ => "用力抛" };
            AddLabel(_content, hint, 9, MutedInk, new Rect2(44, contentY, 58, 16), HorizontalAlignment.Left);
            AddLabel(_content, $"{discoveredInZone}/{zoneSlots.Count}", 10, Ink,
                new Rect2(179, contentY, 44, 16), HorizontalAlignment.Right);
            AddSeparator(_content, new Rect2(101, contentY + 6, 80, 4), PanelDeep);
            if (discoveredInZone > 0)
                AddSeparator(_content, new Rect2(101, contentY + 6, Mathf.Round(80f * discoveredInZone / zoneSlots.Count), 4), accent);
            contentY += HeaderHeight;

            float startY = contentY;
            for (int i = 0; i < visible.Count; i++)
            {
                SceneSlot slot = visible[i];
                if (!_catalog.TryGetSpecies(slot.FishId, out FishSpecies species))
                    continue;
                int col = i % Columns;
                int row = i / Columns;
                Vector2 position = new(offsetX + col * (CompendiumSlotView.SlotWidth + GapX),
                    startY + row * (CompendiumSlotView.SlotHeight + GapY));
                var view = new CompendiumSlotView
                {
                    Name = $"Entry{i}",
                    Position = position,
                    Size = new Vector2(CompendiumSlotView.SlotWidth, CompendiumSlotView.SlotHeight),
                    MouseFilter = MouseFilterEnum.Ignore,
                };
                _content.AddChild(view);
                CompendiumRecordData? record = sceneUnlocked ? _compendium.GetRecord(_viewSceneId, slot.FishId) : null;
                view.SetEntry(species, record, zone, !sceneUnlocked);
                _slots.Add(view);
                _entries.Add((species, zone, position));
            }
            int rowCount = (visible.Count + Columns - 1) / Columns;
            contentY += rowCount * (CompendiumSlotView.SlotHeight + GapY) + ZoneGap;
        }

        float contentHeight = Mathf.Max(0f, contentY - ZoneGap);
        _content.Size = new Vector2(GridRect.Size.X, contentHeight);
        _content.Position = Vector2.Zero;
        _maxScrollPx = Mathf.Max(0, Mathf.CeilToInt(contentHeight - GridRect.Size.Y));
        if (resetScroll)
            _scrollPx = 0;
        _scrollPx = Mathf.Clamp(_scrollPx, 0, _maxScrollPx);
        _content.Position = new Vector2(0, -_scrollPx);
        _emptyLabel.Visible = _entries.Count == 0;

        UpdateButtonLabels();
        if (_hasCursor)
            UpdateHover(_lastCursor);
        else
            _tooltip.Visible = false;
        QueueRedraw();
    }

    private bool MatchesFilter(FishSpecies species, bool discovered)
    {
        if (_uncollectedOnly && discovered)
            return false;
        return _category switch
        {
            CategoryFilter.All => true,
            CategoryFilter.Common => species.Category == FishCategories.Common,
            CategoryFilter.NightMarket => species.Category == FishCategories.NightMarket,
            CategoryFilter.Legendary => species.Category == FishCategories.Legendary,
            CategoryFilter.LegendaryII => species.Category == FishCategories.LegendaryII,
            CategoryFilter.CrabPot => species.Category == FishCategories.CrabPot,
            CategoryFilter.Other => species.Category == FishCategories.Other,
            _ => true,
        };
    }

    private void UpdateButtonLabels()
    {
        if (_catalog == null || _compendium == null)
            return;
        SceneCatalog scene = _catalog.GetScene(_viewSceneId);
        SceneProgress progress = _compendium.GetProgress(_viewSceneId);
        CollectionProgress overall = _compendium.GetOverallProgress();
        _sceneButton.Label.Text = $"{scene.DisplayName} {progress.Discovered}/{progress.Total} ›";
        _totalLabel.Text = $"总收集 {overall.Discovered}/{overall.Total} · 全铱星 {overall.IridiumCount}/{overall.IridiumTotal}";
        _totalLabel.AddThemeColorOverride("font_color", overall.AllCompleted ? Gold : MutedInk);
        _categoryButton.Label.Text = $"{CategoryLabel(_category)} ›";
        _categoryButton.Primary = _category != CategoryFilter.All;
        ApplyButtonStyle(_categoryButton);
        _uncollectedButton.Label.Text = _uncollectedOnly ? "显示全部" : "只看未收集";
        _uncollectedButton.Primary = _uncollectedOnly;
        ApplyButtonStyle(_uncollectedButton);
        _infoLabel.Text = BuildInfoText(scene, progress);
    }

    /// <summary>图鉴解锁不代表对应钓场已开放；已解锁场景始终显示铱星进度。</summary>
    private string BuildInfoText(SceneCatalog scene, SceneProgress progress)
    {
        if (_catalog == null || _compendium == null)
            return "";
        if (!_compendium.IsUnlocked(scene.Id))
            return $"需集齐{_catalog.GetScene(scene.PrerequisiteScene).DisplayName}图鉴";
        string iridium = $"铱星 {progress.IridiumCount}/{progress.IridiumTotal}";
        if (_viewSceneId != _currentSceneId)
            return $"钓场暂未开放 · {iridium}";
        SceneCatalog? next = _catalog.Scenes.FirstOrDefault(candidate => candidate.PrerequisiteScene == scene.Id);
        if (next == null)
        {
            if (progress.Completed)
            {
                CollectionProgress overall = _compendium.GetOverallProgress();
                return $"三场景图鉴完成 · {overall.Discovered}/{overall.Total} · 铱星 {overall.IridiumCount}/{overall.IridiumTotal}";
            }
            return $"{iridium} · 还差 {progress.Total - progress.Discovered} 种";
        }
        return progress.Completed
            ? $"{iridium} · 已解锁{next.DisplayName}图鉴"
            : $"{iridium} · 集齐解锁{next.DisplayName}图鉴";
    }

    private static string CategoryLabel(CategoryFilter filter) => filter switch
    {
        CategoryFilter.Common => "常规",
        CategoryFilter.NightMarket => "夜市",
        CategoryFilter.Legendary => "传说",
        CategoryFilter.LegendaryII => "二代",
        CategoryFilter.CrabPot => "蟹笼",
        CategoryFilter.Other => "其他",
        _ => "全部",
    };

    private static string CategoryFullName(string category) => category switch
    {
        FishCategories.Common => "常规鱼类",
        FishCategories.NightMarket => "夜市鱼",
        FishCategories.Legendary => "传说鱼",
        FishCategories.LegendaryII => "传说鱼类二代",
        FishCategories.CrabPot => "蟹笼鱼",
        FishCategories.Other => "其他",
        _ => "鱼类",
    };

    private string NextSceneId()
    {
        if (_catalog == null)
            return "river";
        string[] order = { "river", "ocean", "underground" };
        List<string> ids = order.Where(id => _catalog.TryGetScene(id, out _)).ToList();
        if (ids.Count == 0)
            return _viewSceneId;
        int index = ids.IndexOf(_viewSceneId);
        return ids[(index + 1) % ids.Count];
    }

    private void UpdateHover(Vector2 local)
    {
        bool closeHover = CloseRect.HasPoint(local);
        bool scrollHover = _maxScrollPx > 0 && ScrollHit.HasPoint(local);
        int index = SlotIndexAt(local);
        UpdateHoverStates(closeHover, scrollHover, index);

        SetButtonHover(_sceneButton, SceneButtonRect.HasPoint(local));
        SetButtonHover(_categoryButton, CategoryButtonRect.HasPoint(local));
        SetButtonHover(_uncollectedButton, UncollectedRect.HasPoint(local));
    }

    private void UpdateHoverStates(bool closeHover, bool scrollHover, int index)
    {
        bool changed = closeHover != _closeHover || scrollHover != _scrollbarHover || index != _hoverIndex;
        _closeHover = closeHover;
        _scrollbarHover = scrollHover;
        if (_hoverIndex != index)
        {
            if (_hoverIndex >= 0 && _hoverIndex < _slots.Count)
                _slots[_hoverIndex].SetHover(false);
            _hoverIndex = index;
            if (_hoverIndex >= 0 && _hoverIndex < _slots.Count)
                _slots[_hoverIndex].SetHover(true);
            UpdateTooltip();
        }
        if (changed)
            QueueRedraw();
    }

    /// <summary>切换条目时重算内容，提示卡优先放在格子另一侧。</summary>
    private void UpdateTooltip()
    {
        if (_hoverIndex < 0 || _hoverIndex >= _entries.Count || _draggingScrollbar || _catalog == null || _compendium == null)
        {
            _tooltip.Visible = false;
            return;
        }

        (FishSpecies species, FishZone zone, Vector2 position) = _entries[_hoverIndex];
        bool sceneUnlocked = _compendium.IsUnlocked(_viewSceneId);
        CompendiumRecordData? record = sceneUnlocked ? _compendium.GetRecord(_viewSceneId, species.Id) : null;
        bool discovered = record != null;

        _tipName.Text = discovered ? species.DisplayName : "？？？";
        _tipMeta.Text = $"{CategoryFullName(species.Category)} · {CastZones.Label(zone)}";
        if (discovered)
        {
            _tipRecord.Text = $"×{record!.Count} · 最高{record.BestQuality}";
            _tipLength.Text = record.MaxLengthCm > 0 ? $"最大长度 {record.MaxLengthCm} cm" : "暂无长度纪录";
        }
        else
        {
            _tipRecord.Text = "尚未发现";
        }
        _tipLength.Visible = discovered && species.HasSize;
        _tipAvailability.Text = BuildAvailabilityText(species);
        var check = FishAvailability.Check(species, _condition);
        bool prerequisiteMet = string.IsNullOrEmpty(species.RequiresCatch)
            || (sceneUnlocked && _compendium.IsDiscovered(_viewSceneId, species.RequiresCatch));
        if (!sceneUnlocked)
            _tipStatus.Text = "场景未解锁";
        else if (_viewSceneId != _currentSceneId)
            _tipStatus.Text = "钓场暂未开放";
        else if (!prerequisiteMet)
            _tipStatus.Text = $"需先钓到{ParentName(species.RequiresCatch)}";
        else if (!check.TimeMet && !check.WeatherMet)
            _tipStatus.Text = "时段和天气不符";
        else if (!check.TimeMet)
            _tipStatus.Text = "不在出没时段";
        else if (!check.WeatherMet)
            _tipStatus.Text = species.Weather == FishingWeather.Rain ? "需等雨天" : "需等晴天";
        else
            _tipStatus.Text = "现在可钓";
        _tipStatus.AddThemeColorOverride("font_color", sceneUnlocked && _viewSceneId == _currentSceneId && prerequisiteMet && check.TimeMet && check.WeatherMet ? Gold : MutedInk);
        _tipDesc.Text = discovered ? species.Description
            : !sceneUnlocked ? _infoLabel.Text
            : _viewSceneId != _currentSceneId ? "当前仅可浏览图鉴。"
            : $"在{CastZones.Label(zone)}钓到它，就能点亮这一格。";
        LayoutTooltip();

        float x = position.X + GridRect.Position.X + CompendiumSlotView.SlotWidth + 4f;
        float maxX = PanelRect.End.X - 6f - TooltipWidth;
        if (x > maxX)
            x = position.X + GridRect.Position.X - 4f - TooltipWidth;
        x = Mathf.Clamp(x, PanelRect.Position.X + 6f, maxX);
        float maxY = Mathf.Max(TooltipBandTop, TooltipBandBottom - _tooltip.Size.Y);
        float y = Mathf.Clamp(position.Y + GridRect.Position.Y - _scrollPx, TooltipBandTop, maxY);
        _tooltip.Position = new Vector2(Mathf.Round(x), Mathf.Round(y));
        _tooltip.Visible = true;
    }

    private string BuildAvailabilityText(FishSpecies species)
    {
        string time = !_condition.UseTime || species.Windows.Count == 0
            ? "全天"
            : string.Join("、", species.Windows.Select(window => $"{FormatMinute(window.StartMinute)}–{FormatMinute(window.EndMinute)}"));
        string weather = !_condition.UseWeather ? "不限" : species.Weather switch
        {
            FishingWeather.Sunny => "晴天",
            FishingWeather.Rain => "雨天",
            _ => "不限",
        };
        string text = $"{time} · 天气{weather}";
        if (!string.IsNullOrEmpty(species.RequiresCatch))
            text += $"\n前置 {ParentName(species.RequiresCatch)}";
        return text;
    }

    private string ParentName(string fishId)
    {
        if (_catalog != null && _catalog.TryGetSpecies(fishId, out FishSpecies parent))
            return parent.DisplayName;
        return fishId;
    }

    private static string FormatMinute(int timelineMinute)
    {
        if (timelineMinute == 24 * 60)
            return "24:00";
        int clock = ((timelineMinute % 1440) + 1440) % 1440;
        return $"{clock / 60:00}:{clock % 60:00}";
    }

    /// <summary>按实际换行数排版，无尺寸渔获不预留长度行。</summary>
    private void LayoutTooltip()
    {
        float y = 6f;
        float titleHeight = Mathf.Max(_tipName.GetLineHeight(), 17f);
        _tipName.Position = new Vector2(TooltipPadX, y);
        _tipName.Size = new Vector2(TooltipTextWidth, titleHeight);
        y += titleHeight + 1f;

        float metaHeight = Mathf.Max(_tipMeta.GetLineHeight(), 11f);
        _tipMeta.Position = new Vector2(TooltipPadX, y);
        _tipMeta.Size = new Vector2(TooltipTextWidth, metaHeight);
        y += metaHeight + 1f;

        float rowHeight = Mathf.Max(_tipRecord.GetLineHeight() + 1f, 13f);
        _tipRecord.Position = new Vector2(TooltipPadX, y);
        _tipRecord.Size = new Vector2(TooltipTextWidth, rowHeight);
        y += rowHeight;
        if (_tipLength.Visible)
        {
            _tipLength.Position = new Vector2(TooltipPadX, y);
            _tipLength.Size = new Vector2(TooltipTextWidth, rowHeight);
            y += rowHeight;
        }

        int availabilityLines = _tipAvailability.GetLineCount();
        float lineHeight = _tipAvailability.GetLineHeight();
        int spacing = _tipAvailability.GetThemeConstant("line_spacing");
        float availabilityHeight = availabilityLines * lineHeight + Mathf.Max(0, availabilityLines - 1) * spacing;
        _tipAvailability.Position = new Vector2(TooltipPadX, y);
        _tipAvailability.Size = new Vector2(TooltipTextWidth, availabilityHeight);
        y += availabilityHeight + 1f;

        _tipStatus.Position = new Vector2(TooltipPadX, y);
        _tipStatus.Size = new Vector2(TooltipTextWidth, rowHeight);
        y += rowHeight + 2f;

        _tipDividerTop.Position = new Vector2(TooltipPadX, y);
        y += 4f;

        int descLines = _tipDesc.GetLineCount();
        float descLineHeight = _tipDesc.GetLineHeight();
        int descSpacing = _tipDesc.GetThemeConstant("line_spacing");
        float descHeight = descLines * descLineHeight + Mathf.Max(0, descLines - 1) * descSpacing;
        _tipDesc.Position = new Vector2(TooltipPadX, y);
        _tipDesc.Size = new Vector2(TooltipTextWidth, descHeight);
        y += descHeight + 6f;
        _tooltip.Size = new Vector2(TooltipWidth, Mathf.Ceil(y));
    }

    private int SlotIndexAt(Vector2 local)
    {
        if (!GridRect.HasPoint(local))
            return -1;
        Vector2 contentPoint = new(local.X - GridRect.Position.X, local.Y - GridRect.Position.Y + _scrollPx);
        for (int i = 0; i < _entries.Count; i++)
        {
            Vector2 position = _entries[i].Position;
            if (contentPoint.X >= position.X && contentPoint.X < position.X + CompendiumSlotView.SlotWidth
                && contentPoint.Y >= position.Y && contentPoint.Y < position.Y + CompendiumSlotView.SlotHeight)
                return i;
        }
        return -1;
    }

    private void SetScroll(int value)
    {
        value = Mathf.Clamp(value, 0, _maxScrollPx);
        if (value == _scrollPx)
            return;
        _scrollPx = value;
        if (_hoverIndex >= 0)
            UpdateHoverStates(false, false, -1);
        _content.Position = new Vector2(0, -_scrollPx);
        QueueRedraw();
    }

    private Rect2 ScrollbarThumbRect()
    {
        float contentHeight = Mathf.Max(GridRect.Size.Y, _content.Size.Y);
        float ratio = GridRect.Size.Y / contentHeight;
        float thumbHeight = Mathf.Max(18f, ScrollTrack.Size.Y * ratio);
        float travel = ScrollTrack.Size.Y - thumbHeight;
        float t = _maxScrollPx <= 0 ? 0f : (float)_scrollPx / _maxScrollPx;
        return new Rect2(
            ScrollTrack.Position.X,
            Mathf.Round(ScrollTrack.Position.Y + travel * t),
            ScrollTrack.Size.X,
            Mathf.Round(thumbHeight));
    }

    /// <summary>展开的书页区分图鉴与鱼篓入口。</summary>
    private void DrawBookGlyph(Vector2 origin)
    {
        DrawRect(new Rect2(origin, new Vector2(15, 11)), DividerLight);
        for (int x = 1; x <= 8; x += 7)
        {
            DrawRect(new Rect2(origin + new Vector2(x, -1), new Vector2(6, 10)), Ink);
            for (int y = 2; y <= 6; y += 2)
                DrawRect(new Rect2(origin + new Vector2(x + 1, y), new Vector2(4, 1)), Gold);
        }
    }

    private void DrawCloseGlyph()
    {
        Color color = _closeHover ? Ink : new Color("d8c9a3");
        Vector2 origin = CloseRect.Position;
        for (int i = 0; i < 5; i++)
        {
            DrawRect(new Rect2(origin.X + 5 + i * 2, origin.Y + 5 + i * 2, 2, 2), color);
            DrawRect(new Rect2(origin.X + 13 - i * 2, origin.Y + 5 + i * 2, 2, 2), color);
        }
    }

    private void ClearButtonHovers()
    {
        SetButtonHover(_sceneButton, false);
        SetButtonHover(_categoryButton, false);
        SetButtonHover(_uncollectedButton, false);
    }

    private static Label AddLabel(Control parent, string text, int fontSize, Color color, Rect2 rect,
        HorizontalAlignment horizontal = HorizontalAlignment.Center,
        VerticalAlignment vertical = VerticalAlignment.Center)
    {
        var label = new Label
        {
            Text = text,
            Position = rect.Position,
            HorizontalAlignment = horizontal,
            VerticalAlignment = vertical,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        label.AddThemeFontSizeOverride("font_size", fontSize);
        label.AddThemeColorOverride("font_color", color);
        label.AddThemeColorOverride("font_shadow_color", Shadow);
        label.AddThemeConstantOverride("shadow_offset_x", 1);
        label.AddThemeConstantOverride("shadow_offset_y", 1);
        parent.AddChild(label);
        label.Size = rect.Size;
        return label;
    }

    private static ColorRect AddSeparator(Control parent, Rect2 rect, Color color)
    {
        var separator = new ColorRect
        {
            Position = rect.Position,
            Size = rect.Size,
            Color = color,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        parent.AddChild(separator);
        return separator;
    }

    private static PixelButton CreateButton(Control parent, Rect2 rect, int fontSize, bool primary = false)
    {
        var style = new StyleBoxFlat
        {
            BorderWidthLeft = 1,
            BorderWidthRight = 1,
            BorderWidthTop = 1,
            BorderWidthBottom = 1,
        };
        var panel = new Panel
        {
            Name = "Button",
            Position = rect.Position,
            Size = rect.Size,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        panel.AddThemeStyleboxOverride("panel", style);
        parent.AddChild(panel);

        var label = new Label
        {
            Position = Vector2.Zero,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        panel.AddChild(label);
        label.AddThemeFontSizeOverride("font_size", fontSize);
        label.AddThemeColorOverride("font_shadow_color", Shadow);
        label.AddThemeConstantOverride("shadow_offset_x", 1);
        label.AddThemeConstantOverride("shadow_offset_y", 1);
        label.Size = rect.Size;

        var button = new PixelButton { Panel = panel, Style = style, Label = label, Primary = primary };
        ApplyButtonStyle(button);
        return button;
    }

    private static void ApplyButtonStyle(PixelButton button)
    {
        if (button.Hover)
        {
            button.Style.BgColor = ButtonBgHover;
            button.Style.BorderColor = Gold;
            button.Label.AddThemeColorOverride("font_color", Ink);
            return;
        }
        button.Style.BgColor = ButtonBg;
        button.Style.BorderColor = button.Primary ? Gold : DividerLight;
        button.Label.AddThemeColorOverride("font_color", button.Primary ? Gold : Ink);
    }

    private static void SetButtonHover(PixelButton button, bool hover)
    {
        if (button.Hover == hover)
            return;
        button.Hover = hover;
        ApplyButtonStyle(button);
    }

    private sealed class PixelButton
    {
        public Panel Panel = null!;
        public StyleBoxFlat Style = null!;
        public Label Label = null!;
        public bool Hover;
        public bool Primary;
    }
}
