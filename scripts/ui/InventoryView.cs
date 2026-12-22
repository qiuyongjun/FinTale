using System;
using System.Collections.Generic;
using FinTale.Inventory;
using Godot;

namespace FinTale.UI;

/// <summary>点击鱼篓后的面板处理结果。</summary>
public enum InventoryPressResult
{
    KeepOpen,
    CloseButton,
    CloseOutside,
}

/// <summary>
/// 鱼篓面板与岸边鱼篓交互层：关闭时只负责鱼篓悬停微光；打开后绘制像素木牌面板、
/// 物品格子（InventorySlotView）、滚动条、详情浮窗、排序/筛选按钮、出售/锁定操作栏与一键出售确认框。
/// 所有输入由 MainWindow 轮询后转交，面板本身不依赖 Godot GUI 事件（窗口不抢焦点）。
/// 面板只负责显示与交互状态；出售/锁定等会改动库存的动作通过事件交给 MainWindow 执行并保存。
/// </summary>
public partial class InventoryView : Control
{
    public const int SceneWidth = 288;
    public const int SceneHeight = 236;

    /// <summary>场景局部坐标下的鱼篓点击范围（bank.png 里鱼篓位于 x 220..238、y 128..144）。</summary>
    public static readonly Rect2 BasketRect = new(217, 124, 26, 24);

    private const int Columns = 5;
    private const int VisibleRows = 3;
    private const int GapX = 4;
    private const int GapY = 4;
    private const int ScrollNotchStep = InventorySlotView.SlotHeight + GapY;

    private static readonly Rect2 PanelRect = new(10, 8, 268, 220);
    private static readonly Rect2 CloseRect = new(250, 12, 20, 20);
    private static readonly Rect2 SortRect = new(106, 13, 68, 18);
    private static readonly Rect2 FilterRect = new(178, 13, 68, 18);
    private static readonly Rect2 GridRect = new(22, 62,
        Columns * (InventorySlotView.SlotWidth + GapX) - GapX, VisibleRows * ScrollNotchStep - GapY);
    private static readonly Rect2 ScrollTrack = new(260, GridRect.Position.Y, 6, GridRect.Size.Y);
    private static readonly Rect2 ScrollHit = new(254, GridRect.Position.Y, 18, GridRect.Size.Y);
    private static readonly Rect2 SellOneRect = new(22, 201, 51, 19);
    private static readonly Rect2 SellStackRect = new(77, 201, 55, 19);
    private static readonly Rect2 LockRect = new(136, 201, 48, 19);
    private static readonly Rect2 SellAllRect = new(194, 201, 72, 19);
    private static readonly Rect2 ConfirmPanelRect = new(34, 57, 220, 122);
    private static readonly Rect2 ConfirmCancelRect = new(50, 146, 88, 21);
    private static readonly Rect2 ConfirmSellRect = new(150, 146, 88, 21);

    private const int TooltipWidth = 116;
    private const int TooltipTextWidth = TooltipWidth - 16;
    private static readonly Color Mint = new("82d8c4");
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
    private static readonly Color ButtonBgDisabled = new("14111ecc");
    private static readonly Color TextDisabled = new("6f7d76");

    private readonly List<InventorySlotView> _slots = new();
    private readonly List<InventoryItem> _viewItems = new();
    private IReadOnlyList<InventoryItem> _items = Array.Empty<InventoryItem>();

    private Control _panelRoot = null!;
    private Control _viewport = null!;
    private Control _content = null!;
    private Label _countLabel = null!;
    private Label _valueLabel = null!;
    private Label _goldLabel = null!;
    private Label _emptyLabel = null!;
    private Panel _tooltip = null!;
    private Label _selection = null!;
    private Label _selectionValue = null!;
    private Label _tipName = null!;
    private Label _tipQuality = null!;
    private Label _tipQty = null!;
    private Label _tipUnitPrice = null!;
    private Label _tipTotalPrice = null!;
    private Label _tipDescription = null!;

    private PixelButton _sortButton = null!;
    private PixelButton _filterButton = null!;
    private PixelButton _sellOneButton = null!;
    private PixelButton _sellStackButton = null!;
    private PixelButton _lockButton = null!;
    private PixelButton _sellAllButton = null!;
    private PixelButton _confirmCancelButton = null!;
    private PixelButton _confirmSellButton = null!;

    private Control _confirmLayer = null!;
    private Label _confirmSummary = null!;

    private bool _open;
    private bool _basketHover;
    private float _pulse;
    private int _gold;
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
    private InventoryItem? _tooltipItem;
    private InventoryItem? _selectedItem;
    private InventorySortMode _sortMode = InventorySortMode.Default;
    private InventoryFilterMode _filterMode = InventoryFilterMode.All;
    private bool _confirmOpen;
    private Label _confirmScope = null!;
    private Label _confirmProceeds = null!;

    public bool IsOpen => _open;

    /// <summary>单独出售 1 条（参数为当前选中的格子）。</summary>
    public event Action<InventoryItem>? SellOneRequested;

    /// <summary>出售选中格子的全部数量。</summary>
    public event Action<InventoryItem>? SellStackRequested;

    /// <summary>切换选中格子的收藏锁定。</summary>
    public event Action<InventoryItem>? ToggleLockRequested;

    /// <summary>一键出售确认后触发（出售全部未锁定格）。</summary>
    public event Action? SellAllRequested;

    public override void _Ready()
    {
        TextureFilter = TextureFilterEnum.Nearest;
        MouseFilter = MouseFilterEnum.Ignore;
        BuildUi();
    }

    public override void _Process(double delta)
    {
        if (_open || !_basketHover)
            return;
        _pulse += (float)delta;
        QueueRedraw();
    }

    /// <summary>光标是否落在岸边鱼篓的点击范围内（场景局部坐标）。</summary>
    public static bool IsOnBasket(Vector2 sceneLocal) => BasketRect.HasPoint(sceneLocal);

    /// <summary>面板内部（含标题栏/背景）判定，滚轮只在面板上生效。</summary>
    public static bool IsPointInPanel(Vector2 sceneLocal) => PanelRect.HasPoint(sceneLocal);

    /// <summary>悬停在鱼篓上时边缘发亮；面板打开期间不显示。</summary>
    public void SetBasketHover(bool hover)
    {
        hover &= !_open;
        if (_basketHover == hover)
            return;
        _basketHover = hover;
        _pulse = 0f;
        QueueRedraw();
    }

    /// <summary>打开鱼篓并展示传入的库存列表与持有金币。</summary>
    public void Open(IReadOnlyList<InventoryItem> items, int gold)
    {
        _items = items;
        _gold = gold;
        _selectedItem = null;
        _open = true;
        _basketHover = false;
        _scrollPx = 0;
        _wheelAccum = 0;
        _draggingScrollbar = false;
        _closeHover = false;
        _scrollbarHover = false;
        _hoverIndex = -1;
        _hasCursor = false;
        _tooltipItem = null;
        _tooltip.Visible = false;
        CloseConfirm();
        ClearButtonHovers();
        Reload();
        _panelRoot.Visible = true;
        QueueRedraw();
    }

    /// <summary>库存或金币变化后刷新面板，保留当前选中格、滚动位置、排序与筛选。</summary>
    public void Refresh(IReadOnlyList<InventoryItem> items, int gold)
    {
        _items = items;
        _gold = gold;
        if (_open)
            Reload();
    }

    /// <summary>关闭鱼篓，只保留场景层的鱼篓微光能力。</summary>
    public void Close()
    {
        _open = false;
        _draggingScrollbar = false;
        _closeHover = false;
        _scrollbarHover = false;
        _hoverIndex = -1;
        _hasCursor = false;
        _wheelAccum = 0;
        _selectedItem = null;
        _tooltip.Visible = false;
        CloseConfirm();
        ClearButtonHovers();
        _panelRoot.Visible = false;
        QueueRedraw();
    }

    /// <summary>ESC 优先关闭一键出售确认框；返回 true 表示已处理，主界面不应关闭鱼篓。</summary>
    public bool HandleEscape()
    {
        if (!_open || !_confirmOpen)
            return false;
        CloseConfirm();
        return true;
    }

    /// <summary>主按钮按下：关闭按钮或面板外返回关闭结果，面板内消耗点击（按钮、滚动条、选中格子）。</summary>
    public InventoryPressResult HandlePress(Vector2 local)
    {
        if (!_open)
            return InventoryPressResult.KeepOpen;

        _hasCursor = true;
        _lastCursor = local;

        if (_confirmOpen)
        {
            bool confirmed = ConfirmSellRect.HasPoint(local);
            CloseConfirm();
            if (confirmed)
                SellAllRequested?.Invoke();
            UpdateHover(local);
            return InventoryPressResult.KeepOpen;
        }

        if (CloseRect.HasPoint(local))
            return InventoryPressResult.CloseButton;
        if (!PanelRect.HasPoint(local))
            return InventoryPressResult.CloseOutside;

        if (SortRect.HasPoint(local))
        {
            _sortMode = InventoryQuery.NextSort(_sortMode);
            _scrollPx = _wheelAccum = 0;
            Reload();
            return InventoryPressResult.KeepOpen;
        }
        if (FilterRect.HasPoint(local))
        {
            _filterMode = InventoryQuery.NextFilter(_filterMode);
            _scrollPx = _wheelAccum = 0;
            Reload();
            return InventoryPressResult.KeepOpen;
        }
        if (SellOneRect.HasPoint(local))
        {
            if (_selectedItem is { Locked: false } item)
                SellOneRequested?.Invoke(item);
            return InventoryPressResult.KeepOpen;
        }
        if (SellStackRect.HasPoint(local))
        {
            if (_selectedItem is { Locked: false } item)
                SellStackRequested?.Invoke(item);
            return InventoryPressResult.KeepOpen;
        }
        if (LockRect.HasPoint(local))
        {
            if (_selectedItem is { } item)
                ToggleLockRequested?.Invoke(item);
            return InventoryPressResult.KeepOpen;
        }
        if (SellAllRect.HasPoint(local))
        {
            OpenConfirm();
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
        if (index >= 0)
        {
            InventoryItem item = _viewItems[index];
            SelectItem(ReferenceEquals(_selectedItem, item) ? null : item);
        }
        return InventoryPressResult.KeepOpen;
    }

    public void HandleRelease()
    {
        _draggingScrollbar = false;
    }

    /// <summary>每帧更新光标悬停：格子高亮与详情浮窗、滚动条拖动、按钮悬停。</summary>
    public void HandleCursor(Vector2 local)
    {
        if (!_open)
            return;

        _hasCursor = true;
        bool crossedCenter = (_lastCursor.X < SceneWidth / 2) != (local.X < SceneWidth / 2);
        _lastCursor = local;
        if (crossedCenter && _tooltip.Visible)
            PositionTooltip();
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

    /// <summary>滚轮增量（Windows 一格 120）：向上滚看前面的格子，向下滚看后面的格子；确认框打开时忽略滚轮。</summary>
    public void ScrollByWheelDelta(int delta)
    {
        if (!_open || _confirmOpen || _maxScrollPx <= 0)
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
        {
            if (_basketHover)
                DrawBasketGlow();
            return;
        }

        DrawRect(new Rect2(0, 0, SceneWidth, SceneHeight), Backdrop);
        DrawRect(new Rect2(PanelRect.Position + new Vector2(2, 3), PanelRect.Size), new Color("0b101bcc"));
        DrawRect(PanelRect, Panel);
        DrawRect(new Rect2(PanelRect.Position + Vector2.One * 3, PanelRect.Size - Vector2.One * 6), PanelDeep, false, 2f);

        DrawBasketGlyph(new Vector2(24, 18));
        DrawRect(new Rect2(22, 36, 244, 1), DividerLight);
        DrawRect(new Rect2(22, 37, 244, 21), PanelDeep);
        DrawRect(new Rect2(86, 41, 1, 13), DividerDark);
        DrawRect(new Rect2(181, 41, 1, 13), DividerDark);
        DrawCoin(new Vector2(188, 43));
        DrawRect(new Rect2(22, 179, 244, 18), PanelDeep);
        DrawRect(new Rect2(22, 179, 3, 18), _selectedItem == null ? DividerDark : Gold);

        if (_viewItems.Count == 0)
        {
            DrawRect(GridRect, new Color("141929"));
            DrawRect(new Rect2(94, 98, 28, 1), DividerDark);
            DrawRect(new Rect2(154, 98, 28, 1), DividerDark);
            DrawBasketGlyph(new Vector2(132, 92));
        }
        else if (_maxScrollPx == 0)
        {
            for (int i = _viewItems.Count; i < Columns * VisibleRows; i++)
            {
                Rect2 cell = GridCellRect(i);
                DrawRect(cell, new Color("141929"));
                DrawRect(new Rect2(cell.Position + Vector2.One, cell.Size - Vector2.One * 2), new Color("293247"), false, 1f);
                DrawRect(new Rect2(cell.Position + new Vector2(20, 16), new Vector2(3, 3)), DividerDark);
            }
        }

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

    /// <summary>金币图标与鱼篓提手采用同样的像素尺寸。</summary>
    private void DrawCoin(Vector2 origin)
    {
        DrawRect(new Rect2(origin + new Vector2(2, 0), new Vector2(6, 10)), Gold);
        DrawRect(new Rect2(origin + new Vector2(0, 2), new Vector2(10, 6)), Gold);
        DrawRect(new Rect2(origin + new Vector2(2, 2), new Vector2(6, 6)), new Color("b36a31"));
        DrawRect(new Rect2(origin + new Vector2(4, 3), new Vector2(2, 4)), Ink);
        DrawRect(new Rect2(origin + new Vector2(2, 0), new Vector2(4, 1)), Ink);
    }

    /// <summary>统计、渔获网格和选中操作分区显示，滚动只移动网格。</summary>
    private void BuildUi()
    {
        _panelRoot = new Control
        {
            Name = "PanelRoot",
            Position = Vector2.Zero,
            Size = new Vector2(SceneWidth, SceneHeight),
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false,
        };
        AddChild(_panelRoot);

        _viewport = new Control
        {
            Name = "SlotsViewport",
            Position = GridRect.Position,
            Size = GridRect.Size,
            ClipContents = true,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _panelRoot.AddChild(_viewport);

        _content = new Control
        {
            Name = "SlotsContent",
            Position = Vector2.Zero,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _viewport.AddChild(_content);

        AddLabel(_panelRoot, "我的鱼篓", 14, Ink, new Rect2(42, 12, 56, 22), HorizontalAlignment.Left);
        _sortButton = CreateButton(_panelRoot, SortRect, 9);
        _filterButton = CreateButton(_panelRoot, FilterRect, 9);

        _emptyLabel = AddLabel(_panelRoot, "", 11, MutedInk, new Rect2(22, 109, GridRect.Size.X, 20));
        _countLabel = AddLabel(_panelRoot, "", 10, Mint, new Rect2(23, 38, 62, 18));
        _valueLabel = AddLabel(_panelRoot, "", 10, Ink, new Rect2(87, 38, 93, 18));
        _goldLabel = AddLabel(_panelRoot, "", 10, Gold, new Rect2(200, 38, 62, 18), HorizontalAlignment.Right);
        _selection = AddLabel(_panelRoot, "", 9, MutedInk, new Rect2(30, 179, 132, 18), HorizontalAlignment.Left);
        _selection.ClipText = true;
        _selectionValue = AddLabel(_panelRoot, "", 9, Gold, new Rect2(162, 179, 99, 18), HorizontalAlignment.Right);

        _sellOneButton = CreateButton(_panelRoot, SellOneRect, 10);
        _sellOneButton.Label.Text = "卖 1 条";
        _sellStackButton = CreateButton(_panelRoot, SellStackRect, 10);
        _sellStackButton.Label.Text = "卖整格";
        _lockButton = CreateButton(_panelRoot, LockRect, 10);
        _sellAllButton = CreateButton(_panelRoot, SellAllRect, 10, primary: true);
        _sellAllButton.Label.Text = "一键出售";

        BuildTooltip();
        BuildConfirmLayer();

        UpdateToolbarLabels();
        UpdateActionButtons();
    }

    /// <summary>鱼名独占一行，避免长名称和品质重叠。</summary>
    private void BuildTooltip()
    {
        _tooltip = new Panel
        {
            Name = "Tooltip",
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

        _tipName = AddLabel(_tooltip, "", 12, Ink, new Rect2(8, 4, TooltipTextWidth, 18), HorizontalAlignment.Left);
        _tipQuality = AddLabel(_tooltip, "", 9, Mint, new Rect2(8, 22, TooltipTextWidth, 14), HorizontalAlignment.Left);
        _tipQty = AddLabel(_tooltip, "", 9, Ink, new Rect2(64, 22, 44, 14), HorizontalAlignment.Right);
        AddSeparator(_tooltip, new Rect2(8, 38, TooltipTextWidth, 1), DividerLight);
        _tipUnitPrice = AddLabel(_tooltip, "", 9, MutedInk, new Rect2(8, 41, TooltipTextWidth, 14), HorizontalAlignment.Left);
        _tipTotalPrice = AddLabel(_tooltip, "", 9, Gold, new Rect2(8, 55, TooltipTextWidth, 14), HorizontalAlignment.Left);
        AddSeparator(_tooltip, new Rect2(8, 71, TooltipTextWidth, 1), DividerDark);
        _tipDescription = AddLabel(_tooltip, "", 9, MutedInk, new Rect2(8, 76, TooltipTextWidth, 14),
            HorizontalAlignment.Left, VerticalAlignment.Top);
        _tipDescription.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _tipDescription.AddThemeConstantOverride("line_spacing", 0);
    }

    /// <summary>批量出售始终作用于整个鱼篓，在确认层单独说明。</summary>
    private void BuildConfirmLayer()
    {
        _confirmLayer = new Control
        {
            Name = "ConfirmLayer",
            Position = Vector2.Zero,
            Size = new Vector2(SceneWidth, SceneHeight),
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false,
        };
        _panelRoot.AddChild(_confirmLayer);

        var dim = new ColorRect
        {
            Position = PanelRect.Position,
            Size = PanelRect.Size,
            Color = new Color("0b101bc0"),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _confirmLayer.AddChild(dim);

        var dialog = new Panel
        {
            Name = "ConfirmDialog",
            Position = ConfirmPanelRect.Position,
            Size = ConfirmPanelRect.Size,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        var style = new StyleBoxFlat
        {
            BgColor = new Color("171b2af8"),
            BorderColor = DividerLight,
            BorderWidthLeft = 2,
            BorderWidthRight = 2,
            BorderWidthTop = 2,
            BorderWidthBottom = 2,
            ShadowColor = new Color("0b101bcc"),
            ShadowSize = 2,
            ShadowOffset = new Vector2(2, 3),
        };
        dialog.AddThemeStyleboxOverride("panel", style);
        _confirmLayer.AddChild(dialog);

        AddLabel(dialog, "出售全部未锁定渔获", 12, Ink, new Rect2(0, 6, 220, 19));
        AddSeparator(dialog, new Rect2(14, 28, 192, 1), DividerLight);
        _confirmSummary = AddLabel(dialog, "", 10, MutedInk, new Rect2(0, 32, 220, 15));
        _confirmProceeds = AddLabel(dialog, "", 12, Gold, new Rect2(0, 48, 220, 19));
        _confirmScope = AddLabel(dialog, "", 9, Mint, new Rect2(0, 68, 220, 15));

        _confirmCancelButton = CreateButton(_confirmLayer, ConfirmCancelRect, 10);
        _confirmCancelButton.Label.Text = "取消";
        _confirmSellButton = CreateButton(_confirmLayer, ConfirmSellRect, 10, primary: true);
        _confirmSellButton.Label.Text = "确认出售";
    }

    /// <summary>大额统计按万或亿缩写，详情和出售确认保留精确金额。</summary>
    private static string Compact(long value) => value switch
    {
        >= 100_000_000 => $"{value / 100_000_000d:0.#}亿",
        >= 1_000_000 => $"{value / 10_000d:0.#}万",
        _ => value.ToString(),
    };

    /// <summary>按当前库存、排序与筛选重建显示列表、格子与统计，并刷新按钮与浮窗。</summary>
    private void Reload()
    {
        _viewItems.Clear();
        _viewItems.AddRange(InventoryQuery.Apply(_items, _sortMode, _filterMode));

        // 选中的格子被卖光或筛选隐藏后取消选中，避免操作栏对不可见的格子仍可出售/锁定
        if (_selectedItem != null && !ContainsReference(_viewItems, _selectedItem))
            _selectedItem = null;

        _hoverIndex = -1;
        _tooltip.Visible = false;
        RebuildSlots();

        long totalCount = 0;
        long totalValue = 0;
        foreach (InventoryItem item in _viewItems)
        {
            totalCount += item.Count;
            totalValue += item.TotalValue;
        }
        _countLabel.Text = $"{Compact(totalCount)} 条";
        _valueLabel.Text = $"价值 {Compact(totalValue)}";
        _goldLabel.Text = $"{_gold:N0}";
        _goldLabel.AddThemeFontSizeOverride("font_size", _gold >= 100_000_000 ? 9 : 10);
        _emptyLabel.Visible = _viewItems.Count == 0;
        _emptyLabel.Text = _items.Count == 0 ? "鱼篓还是空的，去钓条鱼吧！" : "没有符合筛选条件的鱼";

        UpdateToolbarLabels();
        UpdateActionButtons();

        _tooltipItem = null;
        if (_hasCursor)
            UpdateHover(_lastCursor);
        else
            _tooltip.Visible = false;
        QueueRedraw();
    }

    private static bool ContainsReference(IReadOnlyList<InventoryItem> items, InventoryItem target)
    {
        for (int i = 0; i < items.Count; i++)
        {
            if (ReferenceEquals(items[i], target))
                return true;
        }
        return false;
    }

    /// <summary>重建筛选结果后限制滚动范围，避免售空最后一行时留下空页。</summary>
    private void RebuildSlots()
    {
        foreach (Node child in _content.GetChildren())
        {
            _content.RemoveChild(child);
            child.QueueFree();
        }
        _slots.Clear();

        for (int i = 0; i < _viewItems.Count; i++)
        {
            int col = i % Columns;
            int row = i / Columns;
            var slot = new InventorySlotView
            {
                Name = $"Slot{i}",
                Position = new Vector2(
                    col * (InventorySlotView.SlotWidth + GapX),
                    row * (InventorySlotView.SlotHeight + GapY)),
                Size = new Vector2(InventorySlotView.SlotWidth, InventorySlotView.SlotHeight),
                MouseFilter = MouseFilterEnum.Ignore,
            };
            _content.AddChild(slot);
            slot.SetItem(_viewItems[i]);
            slot.SetSelected(ReferenceEquals(_viewItems[i], _selectedItem));
            _slots.Add(slot);
        }

        int rows = (_viewItems.Count + Columns - 1) / Columns;
        int contentHeight = rows == 0
            ? 0
            : rows * InventorySlotView.SlotHeight + (rows - 1) * GapY;
        _content.Size = new Vector2(GridRect.Size.X, contentHeight);
        _content.Position = Vector2.Zero;
        _maxScrollPx = Mathf.Max(0, contentHeight - (int)GridRect.Size.Y);
        _scrollPx = Mathf.Clamp(_scrollPx, 0, _maxScrollPx);
        _content.Position = new Vector2(0, -_scrollPx);
    }

    private int SlotIndexAt(Vector2 local)
    {
        if (!GridRect.HasPoint(local))
            return -1;
        float relX = local.X - GridRect.Position.X;
        float relY = local.Y - GridRect.Position.Y + _scrollPx;
        int col = Mathf.FloorToInt(relX / (InventorySlotView.SlotWidth + GapX));
        int row = Mathf.FloorToInt(relY / (InventorySlotView.SlotHeight + GapY));
        if (col < 0 || col >= Columns || row < 0)
            return -1;
        float cellX = relX - col * (InventorySlotView.SlotWidth + GapX);
        float cellY = relY - row * (InventorySlotView.SlotHeight + GapY);
        int candidate = row * Columns + col;
        if (cellX >= InventorySlotView.SlotWidth || cellY >= InventorySlotView.SlotHeight
            || candidate >= _viewItems.Count)
            return -1;
        return candidate;
    }

    private void SelectItem(InventoryItem? item)
    {
        if (ReferenceEquals(_selectedItem, item))
            return;
        _selectedItem = item;
        for (int i = 0; i < _slots.Count; i++)
            _slots[i].SetSelected(i < _viewItems.Count && ReferenceEquals(_viewItems[i], _selectedItem));
        UpdateActionButtons();
        QueueRedraw();
    }

    private void UpdateHover(Vector2 local)
    {
        if (_confirmOpen)
        {
            UpdateHoverStates(false, false, -1);
            ClearPanelButtonHovers();
            SetButtonHover(_confirmCancelButton, ConfirmCancelRect.HasPoint(local));
            SetButtonHover(_confirmSellButton, ConfirmSellRect.HasPoint(local));
            return;
        }

        bool closeHover = CloseRect.HasPoint(local);
        bool scrollHover = _maxScrollPx > 0 && ScrollHit.HasPoint(local);
        int index = SlotIndexAt(local);
        UpdateHoverStates(closeHover, scrollHover, index);

        SetButtonHover(_sortButton, SortRect.HasPoint(local));
        SetButtonHover(_filterButton, FilterRect.HasPoint(local));
        SetButtonHover(_sellOneButton, SellOneRect.HasPoint(local));
        SetButtonHover(_sellStackButton, SellStackRect.HasPoint(local));
        SetButtonHover(_lockButton, LockRect.HasPoint(local));
        SetButtonHover(_sellAllButton, SellAllRect.HasPoint(local));
        SetButtonHover(_confirmCancelButton, false);
        SetButtonHover(_confirmSellButton, false);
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

    /// <summary>切换格子才更新详情，保持原始数量和售价。</summary>
    private void UpdateTooltip()
    {
        if (_confirmOpen || _hoverIndex < 0 || _hoverIndex >= _viewItems.Count || _draggingScrollbar)
        {
            _tooltip.Visible = false;
            return;
        }

        InventoryItem item = _viewItems[_hoverIndex];
        if (!ReferenceEquals(_tooltipItem, item))
        {
            _tooltipItem = item;
            string quality = string.IsNullOrEmpty(item.Quality) ? ItemQuality.Normal : item.Quality;
            _tipName.Text = item.DisplayName;
            _tipQuality.AddThemeColorOverride("font_color", InventorySlotView.QualityColor(quality));
            _tipQuality.Text = item.Locked ? $"{quality} · 已锁定" : quality;
            _tipQty.Text = $"×{item.Count}";
            _tipUnitPrice.Text = $"单价  {item.UnitPrice:N0} 金币";
            _tipTotalPrice.Text = $"总价  {item.TotalValue} 金币";
            _tipDescription.Text = item.Description;
            int height = _tipDescription.GetLineCount() * _tipDescription.GetLineHeight();
            _tipDescription.Size = new Vector2(TooltipTextWidth, height);
            _tooltip.Size = new Vector2(TooltipWidth, 83 + height);
        }

        PositionTooltip();
        _tooltip.Visible = true;
    }

    /// <summary>中列左右都放不下整张卡片，按鼠标所在半边避让。</summary>
    private void PositionTooltip()
    {
        Rect2 slot = SlotRectAt(_hoverIndex);
        float x = _lastCursor.X < SceneWidth / 2 ? PanelRect.End.X - TooltipWidth - 6 : PanelRect.Position.X + 6;
        float y = Mathf.Clamp(slot.Position.Y, 38f, Mathf.Max(38f, 197 - _tooltip.Size.Y));
        _tooltip.Position = new Vector2(x, y);
    }

    private void UpdateToolbarLabels()
    {
        _sortButton.Label.Text = $"{InventoryQuery.SortName(_sortMode)}排序 ›";
        _sortButton.Primary = _sortMode != InventorySortMode.Default;
        ApplyButtonStyle(_sortButton);
        _filterButton.Label.Text = $"筛选 {InventoryQuery.FilterName(_filterMode)} ›";
        _filterButton.Primary = _filterMode != InventoryFilterMode.All;
        ApplyButtonStyle(_filterButton);
    }

    /// <summary>操作栏始终跟随选中格，悬停其它渔获不会改变出售目标。</summary>
    private void UpdateActionButtons()
    {
        if (_selectedItem is { } selected)
        {
            _selection.Text = $"{selected.DisplayName} · {selected.Quality} ×{selected.Count}";
            _selection.AddThemeColorOverride("font_color", InventorySlotView.QualityColor(selected.Quality));
            _selectionValue.Text = selected.Locked ? "已锁定 · 不可售" : $"整格 {selected.TotalValue} 金币";
        }
        else
        {
            _selection.Text = _viewItems.Count == 0 ? "暂无可选渔获" : "点击渔获，可出售或锁定";
            _selection.AddThemeColorOverride("font_color", MutedInk);
            _selectionValue.Text = _filterMode == InventoryFilterMode.All ? $"共 {_viewItems.Count} 格" : $"筛选后 {_viewItems.Count} 格";
        }
        bool hasSelection = _selectedItem != null;
        bool canSell = hasSelection && !_selectedItem!.Locked;
        SetButtonDisabled(_sellOneButton, !canSell);
        SetButtonDisabled(_sellStackButton, !canSell);
        _lockButton.Primary = _selectedItem is { Locked: true };
        _lockButton.Label.Text = _lockButton.Primary ? "解锁" : "锁定";
        ApplyButtonStyle(_lockButton);
        SetButtonDisabled(_lockButton, !hasSelection);
        SetButtonDisabled(_sellAllButton, CountUnlocked() == 0);
    }

    private long CountUnlocked()
    {
        long count = 0;
        foreach (InventoryItem item in _items)
        {
            if (!item.Locked)
                count += item.Count;
        }
        return count;
    }

    private void OpenConfirm()
    {
        long count = 0;
        long value = 0;
        foreach (InventoryItem item in _items)
        {
            if (item.Locked)
                continue;
            count += item.Count;
            value += item.TotalValue;
        }
        if (count == 0)
            return;
        _confirmSummary.Text = $"共出售 {count:N0} 条";
        _confirmProceeds.Text = $"+ {value:N0} 金币";
        _confirmScope.Text = _filterMode is InventoryFilterMode.All or InventoryFilterMode.Unlocked
            ? "已锁定的渔获会保留" : "包含筛选外的渔获，已锁定的会保留";
        _confirmOpen = true;
        _confirmLayer.Visible = true;
        _tooltip.Visible = false;
        _tooltipItem = null;
        UpdateHover(_hasCursor ? _lastCursor : new Vector2(-1, -1));
    }

    private void CloseConfirm()
    {
        if (!_confirmOpen)
            return;
        _confirmOpen = false;
        _confirmLayer.Visible = false;
        SetButtonHover(_confirmCancelButton, false);
        SetButtonHover(_confirmSellButton, false);
    }

    private void SetScroll(int value)
    {
        value = Mathf.Clamp(value, 0, _maxScrollPx);
        if (value == _scrollPx)
            return;
        _scrollPx = value;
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

    private static Rect2 GridCellRect(int index)
    {
        int col = index % Columns;
        int row = index / Columns;
        return new Rect2(
            GridRect.Position.X + col * (InventorySlotView.SlotWidth + GapX),
            GridRect.Position.Y + row * (InventorySlotView.SlotHeight + GapY),
            InventorySlotView.SlotWidth,
            InventorySlotView.SlotHeight);
    }

    private Rect2 SlotRectAt(int index)
    {
        Rect2 cell = GridCellRect(index);
        return new Rect2(cell.Position.X, cell.Position.Y - _scrollPx, cell.Size);
    }

    /// <summary>只给鱼篓轮廓外侧描一圈会呼吸的暖色像素边，不改动 bank.png。</summary>
    private void DrawBasketGlow()
    {
        float pulse = 0.5f + 0.28f * Mathf.Sin(_pulse * 4.2f);
        var edge = new Color(1f, 0.93f, 0.62f, pulse);
        var halo = new Color(1f, 0.9f, 0.55f, pulse * 0.35f);

        // 提手外沿
        DrawRect(new Rect2(226, 127, 7, 1), edge);
        DrawRect(new Rect2(224, 128, 2, 1), edge);
        DrawRect(new Rect2(234, 128, 2, 1), edge);
        DrawRect(new Rect2(222, 129, 2, 1), edge);
        DrawRect(new Rect2(235, 129, 2, 1), edge);
        DrawRect(new Rect2(221, 130, 1, 2), edge);
        DrawRect(new Rect2(238, 130, 1, 2), edge);
        // 篮身两侧与底部
        DrawRect(new Rect2(219, 133, 1, 12), edge);
        DrawRect(new Rect2(239, 133, 1, 12), edge);
        DrawRect(new Rect2(221, 145, 18, 1), edge);

        // 柔光外晕
        DrawRect(new Rect2(225, 126, 9, 1), halo);
        DrawRect(new Rect2(218, 136, 1, 6), halo);
        DrawRect(new Rect2(240, 136, 1, 6), halo);
        DrawRect(new Rect2(224, 146, 12, 1), halo);
        // 篮口内沿微亮
        DrawRect(new Rect2(223, 133, 14, 1), new Color(1f, 0.9f, 0.6f, pulse * 0.22f));
    }

    private void DrawBasketGlyph(Vector2 origin)
    {
        var light = new Color("f1c27d");
        var mid = new Color("d9a066");
        var body = new Color("a9653a");
        var dark = new Color("7a4528");

        DrawRect(new Rect2(origin + new Vector2(4, 0), new Vector2(4, 1)), light);
        DrawRect(new Rect2(origin + new Vector2(3, 1), new Vector2(1, 2)), mid);
        DrawRect(new Rect2(origin + new Vector2(8, 1), new Vector2(1, 2)), mid);
        DrawRect(new Rect2(origin + new Vector2(1, 3), new Vector2(10, 2)), mid);
        DrawRect(new Rect2(origin + new Vector2(1, 3), new Vector2(10, 1)), light);
        DrawRect(new Rect2(origin + new Vector2(2, 5), new Vector2(8, 5)), body);
        DrawRect(new Rect2(origin + new Vector2(2, 9), new Vector2(8, 1)), dark);
        for (int i = 0; i < 3; i++)
            DrawRect(new Rect2(origin + new Vector2(3 + i * 2, 5), new Vector2(1, 1)), light);
        for (int i = 0; i < 3; i++)
            DrawRect(new Rect2(origin + new Vector2(4 + i * 2, 7), new Vector2(1, 1)), light);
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
        if (button.Disabled)
        {
            button.Style.BgColor = ButtonBgDisabled;
            button.Style.BorderColor = DividerDark;
            button.Label.AddThemeColorOverride("font_color", TextDisabled);
            return;
        }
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
        hover &= !button.Disabled;
        if (button.Hover == hover)
            return;
        button.Hover = hover;
        ApplyButtonStyle(button);
    }

    private static void SetButtonDisabled(PixelButton button, bool disabled)
    {
        if (button.Disabled == disabled)
            return;
        button.Disabled = disabled;
        if (disabled)
            button.Hover = false;
        ApplyButtonStyle(button);
    }

    private void ClearPanelButtonHovers()
    {
        SetButtonHover(_sortButton, false);
        SetButtonHover(_filterButton, false);
        SetButtonHover(_sellOneButton, false);
        SetButtonHover(_sellStackButton, false);
        SetButtonHover(_lockButton, false);
        SetButtonHover(_sellAllButton, false);
    }

    private void ClearButtonHovers()
    {
        ClearPanelButtonHovers();
        SetButtonHover(_confirmCancelButton, false);
        SetButtonHover(_confirmSellButton, false);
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
        // 字号覆盖与入树之后才设置 Size：否则 Label 会先按默认 16 号字的最小高度（约 23px）把高度撑大，
        // 后续即使字号变小，尺寸也不会自动缩回，紧凑布局里文字就会偏低并与下方分隔线重叠。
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

    /// <summary>面板里的像素风小按钮：Panel + Label，样式按悬停/禁用/高亮切换。</summary>
    private sealed class PixelButton
    {
        public Panel Panel = null!;
        public StyleBoxFlat Style = null!;
        public Label Label = null!;
        public bool Hover;
        public bool Disabled;
        public bool Primary;
    }
}
