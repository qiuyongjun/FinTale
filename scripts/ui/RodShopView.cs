using System.Collections.Generic;
using FinTale.Inventory;
using FinTale.Fishing;
using Godot;

namespace FinTale.UI;

/// <summary>渔具商店，只提交当前报价的目标鱼竿，扣款由库存服务复核。</summary>
public partial class RodShopView : Control
{
    private static readonly Rect2 Panel = new(23, 5, 242, 226);
    private static readonly Rect2 Close = new(232, 9, 26, 23);
    private static readonly Rect2 LeftButton = new(35, 195, 72, 25);
    private static readonly Rect2 Buy = new(115, 195, 138, 25);
    private static readonly Color Gold = new("ffbf60"), Ink = new("fff0c6"), Muted = new("b9b5c7");
    private static readonly Color Mint = new("8ce6ce");
    private FishingRods.Tier _current = null!;
    private FishingRods.Tier? _next;
    private int _gold;
    private bool _canSave;
    private Vector2 _pointer;
    private float _time;
    public enum ActionKind { Rod, Bait, Float, Equip }
    public sealed record Order(ActionKind Kind, string Id = "", int Level = 0);
    private ActionKind _tab;
    private List<BaitGuide> _baits = null!;
    private string _weatherTime = "";
    private int _index;
    private Texture2D[] _floatTextures = null!;
    private TackleData _gear = null!;
    private const int Columns = 5, PageSize = Columns * 2;
    private readonly Dictionary<string, Texture2D> _baitIcons = new();
    private static readonly Rect2 Prev = new(104, 12, 17, 18), Next = new(148, 12, 17, 18);
    private int _hoverBait = -1;
    private float _hoverStart;
    private int Page => _index / PageSize;
    private int Pages => (_baits.Count + PageSize - 1) / PageSize;
    private string Id => _baits[_index].Id;
    private int Level => _gear.FloatLevel + 1;
    private int Cost => _tab switch
    {
        ActionKind.Rod => _next?.Cost ?? 0,
        ActionKind.Bait => Tackle.Price(Id),
        _ => Level < Tackle.Floats.Count ? Tackle.Floats[Level].Cost : 0
    };
    private bool Full => _tab == ActionKind.Bait && _gear.Count(Id) > Tackle.MaxStock - Tackle.Pack;
    private bool CanBuy => _canSave && Cost > 0 && _gold >= Cost && !Full;

    /// <summary>首次进店默认显示鱼竿，鱼饵定位到已装备项。</summary>
    public void Open(InventoryService inventory, bool canSave, Texture2D[] floatTextures,
        List<BaitGuide> baits, FishCatalog catalog, FishingCondition condition)
    {
        _current = FishingRods.Find(inventory.Rod)!;
        _next = FishingRods.Next(inventory.Rod);
        _floatTextures = floatTextures;
        _gear = inventory.Gear;
        _gold = inventory.Gold;
        _canSave = canSave;
        _tab = ActionKind.Rod;
        _baits = baits;
        _baitIcons.Clear();
        foreach (var bait in baits)
            if (bait.Id != Tackle.Universal)
                _baitIcons[bait.Id] = GD.Load<Texture2D>(catalog.GetSpecies(bait.Id).SpritePath);
        SetWeatherTime(condition);
        _index = System.Math.Max(0, _baits.FindIndex(b => b.Id == _gear.Active));
        _pointer = new Vector2(-1, -1);
        _hoverBait = -1;
        _time = 0;
        Show();
        QueueRedraw();
    }

    /// <summary>悬浮球期间时间会变化，恢复时只更新鱼饵提示，保留页签和选中项。</summary>
    public void RefreshConditions(FishingCondition condition, System.Func<string, BaitGuide> describeBait)
    {
        for (int i = 0; i < _baits.Count; i++)
            _baits[i] = describeBait(_baits[i].Id);
        SetWeatherTime(condition);
        QueueRedraw();
    }

    /// <summary>商店用游戏内的时刻和天气展示鱼饵条件。</summary>
    private void SetWeatherTime(FishingCondition condition)
    {
        string weather = condition.Weather == FishingWeather.Rain ? "雨天" : "晴天";
        _weatherTime = $"{weather} {condition.TimelineMinute / 60 % 24:00}:{condition.TimelineMinute % 60:00}";
    }

    /// <summary>页签的绘制与点击共用区域。</summary>
    private static Rect2 Tab(int index) => new(35 + index * 74, 35, 70, 21);

    /// <summary>切页和浏览不提交订单。</summary>
    public Order? HandleInput(Vector2 point, bool pressed, bool escape)
    {
        _pointer = point;
        int hovered = _tab == ActionKind.Bait ? BaitAt(point) : -1;
        if (hovered != _hoverBait)
        {
            _hoverBait = hovered;
            _hoverStart = _time;
        }
        if (escape || (pressed && (!Panel.HasPoint(point) || Close.HasPoint(point))))
            Hide();
        else if (pressed)
        {
            for (int i = 0; i < 3; i++)
                if (Tab(i).HasPoint(point))
                    _tab = (ActionKind)i;
            if (_tab == ActionKind.Bait)
            {
                if (Pages > 1 && (Prev.HasPoint(point) || Next.HasPoint(point)))
                    _index = (Page + (Prev.HasPoint(point) ? -1 : 1) + Pages) % Pages * PageSize;
                else if (hovered >= 0)
                    _index = hovered;
                if (LeftButton.HasPoint(point) && _canSave && _gear.Count(Id) > 0)
                {
                    Hide();
                    return new Order(ActionKind.Equip, _gear.Active == Id ? "" : Id);
                }
            }
            else if (LeftButton.HasPoint(point))
                Hide();
            if (CanBuy && Buy.HasPoint(point))
            {
                Hide();
                return _tab switch
                {
                    ActionKind.Rod => new Order(_tab, _next!.Id),
                    ActionKind.Bait => new Order(_tab, Id),
                    _ => new Order(_tab, Level: Level)
                };
            }
        }
        return null;
    }

    /// <summary>只在商店可见时更新装备预览。</summary>
    public override void _Process(double delta)
    {
        if (!IsVisibleInTree())
            return;
        _time += (float)delta;
        QueueRedraw();
    }

    /// <summary>显示两档装备的基础属性，满级时只展示已装备的鱼竿。</summary>
    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), new Color("100d21a8"));
        DrawRect(Panel, new Color("251e33"));
        DrawRect(Panel.Grow(-2), Gold, false);
        if (_tab == ActionKind.Bait)
        {
            Text(_weatherTime, 35, 21, 70, 11, Gold);
            if (Pages > 1)
            {
                Button(Prev, "‹", true, false);
                Text($"{Page + 1}/{Pages}", 121, 21, 27, 10, Ink);
                Button(Next, "›", true, false);
            }
        }
        else
            Text("渔具商店", 36, 21, 62, 13, Gold);
        bool paged = _tab == ActionKind.Bait && Pages > 1;
        string balance = paged && _gold >= 1000000 ? $"{_gold:N0}" : $"{_gold:N0} 金币";
        Text(balance, paged ? 166 : 105, 21, paged ? 59 : 120, paged ? 9 : 11, Ink, HorizontalAlignment.Right);
        Text("×", 232, 21, 26, 16, Close.HasPoint(_pointer) ? Gold : Ink);
        Button(Tab(0), "鱼竿", true, _tab == ActionKind.Rod);
        Button(Tab(1), "鱼饵", true, _tab == ActionKind.Bait);
        Button(Tab(2), "浮漂", true, _tab == ActionKind.Float);
        if (_tab == ActionKind.Bait)
            DrawBait();
        else if (_tab == ActionKind.Float)
            DrawFloat();
        else
        {
            Card(_current, _next == null ? 144 : 86, false);
            if (_next != null)
            {
                Card(_next, 202, true);
                Text("›", 137, 108, 14, 18, Gold);
            }
        }
        if (_tab != ActionKind.Bait)
        {
            string hint = Cost == 0 ? "已装备最高等级"
                : !_canSave ? "暂时无法保存，购买已停用"
                : !CanBuy ? $"还差 {Cost - _gold:N0} 金币，可去鱼篓卖鱼"
                : "购买后自动装备，下一竿生效";
            Text(hint, 30, 177, 228, 10, CanBuy ? Mint : Muted);
            Button(LeftButton, "返回", true, false);
            Button(Buy, Cost == 0 ? "已满级" : $"升级 · {Cost:N0} 金币", CanBuy, true);
        }
        if (_tab == ActionKind.Bait && _hoverBait >= 0 && _time - _hoverStart >= 0.2f)
            DrawBaitTooltip(_hoverBait);
    }

    /// <summary>格子间的留白不响应点击。</summary>
    private static Rect2 BaitCell(int slot) => new(35 + slot % Columns * 44, 64 + slot / Columns * 64, 42, 59);

    /// <summary>悬停和选中共用命中范围，忽略末页空位。</summary>
    private int BaitAt(Vector2 point)
    {
        int start = Page * PageSize;
        for (int slot = 0; slot < PageSize && start + slot < _baits.Count; slot++)
            if (BaitCell(slot).HasPoint(point))
                return start + slot;
        return -1;
    }

    /// <summary>操作栏只跟随选中项，悬停预览不会改变订单。</summary>
    private void DrawBait()
    {
        for (int slot = 0; slot < PageSize; slot++)
            DrawBaitCell(BaitCell(slot), Page * PageSize + slot);

        Button(LeftButton, _gear.Active == Id ? "卸下" : "装备", _canSave && _gear.Count(Id) > 0, true);
        string label = $"买{Tackle.Pack}颗 · {Cost:N0} 金币";
        if (!CanBuy && Buy.HasPoint(_pointer))
            label = !_canSave ? "暂时无法保存" : Full ? "库存空间不足" : $"还差 {Cost - _gold:N0} 金币";
        Button(Buy, label, CanBuy, true);
    }

    /// <summary>按格子选边，鼠标在中间格内移动时浮窗不会左右跳动。</summary>
    private void DrawBaitTooltip(int index)
    {
        const int width = 116, inner = width - 12, lineHeight = 15;
        var bait = _baits[index];
        var cell = BaitCell(index % PageSize);
        bool onRight = cell.GetCenter().X <= Panel.GetCenter().X;
        float offset = cell.Size.X / 2 + 5;
        float left = onRight ? Mathf.Max(cell.End.X + 4, _pointer.X + offset)
            : Mathf.Min(cell.Position.X - 4, _pointer.X - offset) - width;
        int x = Mathf.Clamp(Mathf.RoundToInt(left), 3, (int)Size.X - width - 3);
        var times = bait.Conditions.Split('、');
        var status = GetThemeDefaultFont().GetStringSize(bait.Status, fontSize: 10).X > inner
            ? bait.Status.Split(" · ") : new[] { bait.Status };
        int height = 123 + (times.Length + status.Length - 2) * lineHeight;
        // 将两排格子的纵向移动映射到浮窗可用空间，靠下时仍可跟随且不盖住按钮。
        float progress = Mathf.InverseLerp(BaitCell(0).Position.Y, BaitCell(PageSize - 1).End.Y, _pointer.Y);
        int y = Mathf.RoundToInt(Mathf.Lerp(Panel.Position.Y + 4, Buy.Position.Y - height - 5, progress));
        var card = new Rect2(x, y, width, height);
        DrawRect(new Rect2(x + 1, y + 2, width, height), new Color("100d2199"));
        DrawRect(card, new Color("171b2a"));
        DrawRect(card, Gold, false);
        x += 6;
        Text(bait.Name, x, y + 13, inner, 12, Gold, HorizontalAlignment.Left);
        Text($"{Tackle.Price(bait.Id)} 金币 / {Tackle.Pack} 颗", x, y + 30, inner, 10, Ink, HorizontalAlignment.Left);
        DrawRect(new Rect2(x, y + 40, inner, 1), new Color("51435a"));
        Text(bait.Location, x, y + 51, inner, 10, Ink, HorizontalAlignment.Left);
        y += 66;
        foreach (string time in times)
        {
            BaitDetailLine(time, x, y, inner, Ink);
            y += lineHeight;
        }
        bool universal = bait.Id == Tackle.Universal;
        Text(universal ? "35% 概率等待减半" : "目标鱼权重 ×3", x, y, inner, 10, Muted, HorizontalAlignment.Left);
        Text(universal ? "遛鱼类权重 ×2" : "生效才扣 1 颗", x, y + lineHeight, inner, 10, Muted, HorizontalAlignment.Left);
        foreach (string line in status)
        {
            BaitDetailLine(line, x, y + 31, inner, bait.CanUse ? Mint : new Color("ffad90"));
            y += lineHeight;
        }
    }

    /// <summary>仅在时段或状态过长时缩小字号，避免窄浮窗截字。</summary>
    private void BaitDetailLine(string value, int x, int y, int width, Color color)
    {
        int size = GetThemeDefaultFont().GetStringSize(value, fontSize: 10).X > width ? 9 : 10;
        Text(value, x, y, width, size, color, HorizontalAlignment.Left);
    }

    /// <summary>沿用鱼篓的底色与数量栏，绿色勾单独标识已装备的饵。</summary>
    private void DrawBaitCell(Rect2 cell, int index)
    {
        if (index >= _baits.Count)
        {
            DrawRect(cell, new Color("171b2a"));
            DrawRect(cell, new Color("393448"), false);
            return;
        }
        string id = _baits[index].Id;
        bool selected = index == _index;
        bool hover = cell.HasPoint(_pointer);
        int x = (int)cell.Position.X, y = (int)cell.Position.Y;
        DrawRect(cell, new Color(selected ? "22384a" : "193246"));
        DrawRect(cell, selected ? Ink : hover ? Gold : new Color("315c62"), false);
        DrawRect(new Rect2(x + 1, y + 44, 40, 14), new Color(selected ? "644328" : "101928"));
        if (_baitIcons.TryGetValue(id, out var icon))
        {
            Vector2 size = icon.GetSize();
            size = (size * Mathf.Min(38 / size.X, 40 / size.Y)).Round();
            DrawTextureRect(icon, new Rect2((new Vector2(x + 21, y + 22) - size / 2).Round(), size), false);
        }
        else
            DrawWorm(x + 6, y + 13);
        int count = _gear.Count(id);
        Text($"×{count}", x, y + 51, 42, 10, count > 0 ? Ink : Muted);
        if (_gear.Active == id)
        {
            DrawLine(new Vector2(x + 2, y + 5), new Vector2(x + 5, y + 8), Mint, 2);
            DrawLine(new Vector2(x + 5, y + 8), new Vector2(x + 9, y + 2), Mint, 2);
        }
    }

    /// <summary>通用饵不绑定鱼种，用弯曲的像素蚯蚓表示。</summary>
    private void DrawWorm(int x, int y)
    {
        System.ReadOnlySpan<int> offsets = [7, 5, 2, 1, 3, 6, 7, 6, 3];
        for (int i = 0; i < offsets.Length; i++)
        {
            int top = y + offsets[i] * 3 / 2;
            DrawRect(new Rect2(x + 3 * i, top, 6, 8), new Color("cd5467"));
            DrawRect(new Rect2(x + 3 * i, top, 5, 5), new Color("ff9982"));
            DrawRect(new Rect2(x + 3 * i, top, 3, 2), Ink);
        }
        DrawRect(new Rect2(x + 27, y + 6, 2, 2), new Color("251e33"));
    }

    /// <summary>以当前装备为基准，显示只升一级浮漂的实际增幅。</summary>
    private void DrawFloat()
    {
        bool maxLevel = Level >= Tackle.Floats.Count;
        int height = maxLevel ? 100 : 80;
        for (int i = 0; i < Tackle.Floats.Count; i++)
        {
            int x = 35 + i * 56;
            bool current = i == _gear.FloatLevel;
            Color accent = current ? Mint : i == Level ? Gold : Muted;
            var card = new Rect2(x, 62, 50, height);
            DrawRect(card, new Color("171b2a"));
            DrawRect(card, current || i == Level ? accent : new Color("51435a"), false);
            Text(current ? "已装备" : i == Level ? "下一级" : i < Level ? "已拥有" : "待解锁",
                x, 74, 50, 10, accent);
            DrawTextureRect(_floatTextures[i], new Rect2(x + 13, card.GetCenter().Y - 17, 24, 32), false);
            Text(Tackle.Floats[i].Name, x, (int)card.End.Y - 13, 50, 11, accent);
        }
        if (maxLevel)
            return;

        double before = Tackle.HalfHeight(_current, _gear.FloatLevel);
        double after = Tackle.HalfHeight(_current, Level);
        double gain = (after / before - 1) * 100;
        Text($"遛鱼条长度 +{gain:F1}%", 30, 158, 228, 12, Mint);
    }

    /// <summary>商店与实战共用外观、品质表与接鱼条加成。</summary>
    private void Card(FishingRods.Tier tier, int center, bool upgrade)
    {
        int x = center - 51;
        var rect = new Rect2(x, 62, 102, 100);
        DrawRect(rect, new Color("171b2a"));
        DrawRect(rect, upgrade ? Gold : new Color("64556b"), false);
        Text(upgrade ? "下一档" : "当前装备", x, 72, 102, 9, upgrade ? Gold : Muted);
        RodArt.Draw(this, tier.Id, new Vector2(center + 20, 106), new Vector2(center - 19, 84), _time);
        Text(tier.Name, x, 121, 102, 12, upgrade ? Gold : Ink);
        Text($"银星及以上 {100 - FishingRules.QualityPercent[tier.Id][0]}%", x, 138, 102, 10, Ink);
        Text(tier.BarBonusPercent == 0 ? "接鱼条  基础" : $"接鱼条  +{tier.BarBonusPercent}%", x, 152, 102, 10, Mint);
    }

    /// <summary>灰色按钮与实际购买条件保持一致。</summary>
    private void Button(Rect2 area, string label, bool enabled, bool primary)
    {
        bool hover = enabled && area.HasPoint(_pointer);
        Color color = !enabled ? Muted : hover || !primary ? Ink : Gold;
        DrawRect(area, new Color(hover ? "51435a" : "171b2a"));
        DrawRect(area, enabled ? color : new Color("64556b"), false);
        Text(label, (int)area.Position.X, (int)area.GetCenter().Y, (int)area.Size.X, 11, color);
    }

    /// <summary>按字体基线居中，避免不同字号上下偏移。</summary>
    private void Text(string value, int x, int y, int width, int size, Color color,
        HorizontalAlignment alignment = HorizontalAlignment.Center)
    {
        Font font = GetThemeDefaultFont();
        float baseline = Mathf.Round(y + (font.GetAscent(size) - font.GetDescent(size)) / 2);
        DrawString(font, new Vector2(x, baseline), value, alignment, width, size, color);
    }
}
