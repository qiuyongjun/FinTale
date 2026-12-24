using FinTale.Fishing;
using Godot;

namespace FinTale.UI;

public partial class FishingHud : Control
{
    public enum Item { None, Book, Scene, Shop, Bait, Clock }
    private static readonly Rect2 Book = new(8, 8, 28, 28);
    private static readonly Rect2 Scene = new(40, 8, 28, 28);
    private static readonly Rect2 Shop = new(72, 8, 28, 28);
    private static readonly Rect2 BaitBox = new(104, 11, 46, 22);
    private static readonly Rect2 ClockBox = new(184, 8, 96, 28);
    private static readonly Color Gold = new("f6b957"), Ink = new("fff0bd"), Muted = new("b8c7bd");
    private static readonly Color Panel = new("241d32f5");
    private bool _navigation;
    private Item _hover;
    private FishingCondition _condition;
    private BaitGuide? _bait;
    private int _stock;
    private string _forecast = "";

    /// <summary>与绘制共用边界，占位按钮也拦截场景点击。</summary>
    public Item HitTest(Vector2 point) =>
        Book.HasPoint(point) ? Item.Book : Scene.HasPoint(point) ? Item.Scene :
        Shop.HasPoint(point) ? Item.Shop : _bait != null && BaitBox.HasPoint(point) ? Item.Bait :
        ClockBox.HasPoint(point) ? Item.Clock : Item.None;

    private Vector2 _baitPointer;

    /// <summary>只有鱼饵详情跟随鼠标，其他区域仍按悬停状态刷新。</summary>
    public void SetNavigation(bool available, Item hover, Vector2 pointer)
    {
        if (!available)
            hover = Item.None;
        Vector2 anchor = hover == Item.Bait ? pointer.Round() : Vector2.Zero;
        if (_navigation == available && _hover == hover && _baitPointer == anchor)
            return;
        _baitPointer = anchor;
        _navigation = available;
        _hover = hover;
        QueueRedraw();
    }

    /// <summary>耗尽或卸下后让出图标区域，恢复抛竿点击。</summary>
    public void SetBait(BaitGuide? bait, int stock)
    {
        if (_bait == bait && _stock == stock)
            return;
        _bait = bait;
        _stock = stock;
        QueueRedraw();
    }

    /// <summary>只在显示的分钟或天气变化时重绘。</summary>
    public void SetClock(FishingClock clock)
    {
        if (_condition == clock.Condition && _forecast == clock.State.Forecast)
            return;
        _condition = clock.Condition;
        _forecast = clock.State.Forecast;
        QueueRedraw();
    }

    /// <summary>晴夜用月亮区分白昼，天气文字保持一致。</summary>
    public override void _Draw()
    {
        if (_navigation)
            DrawNavigation();
        if (_bait != null)
            DrawBait(_bait);
        Box(ClockBox, Gold);
        int hour = _condition.TimelineMinute / 60 % 24;
        bool rain = _condition.Weather == FishingWeather.Rain;
        if (rain)
        {
            Pixel(194, 16, 8, 6, Ink);
            Pixel(190, 19, 16, 5, Muted);
            for (int x = 192; x <= 202; x += 5)
                Pixel(x, 26, 2, 4, new Color("82dafa"));
        }
        else if (hour >= 18 || hour < 6)
        {
            Pixel(192, 17, 10, 10, Ink);
            Pixel(194, 15, 6, 14, Ink);
            Pixel(197, 15, 6, 9, Panel);
            Pixel(203, 16, 2, 2, Gold);
        }
        else
        {
            Pixel(194, 18, 8, 8, Gold);
            Pixel(196, 20, 4, 4, Ink);
            foreach (int i in new[] { 190, 204 })
                Pixel(i, 21, 2, 2, Ink);
            Pixel(197, 14, 2, 2, Ink);
            Pixel(197, 28, 2, 2, Ink);
        }
        Text(rain ? "雨天" : "晴天", 207, 22, 26, 10, Ink);
        Pixel(234, 15, 1, 14, Muted);
        Text($"{hour:00}:{_condition.TimelineMinute % 60:00}", 235, 22, 41, 12, Ink);
        if (_hover == Item.Clock)
            Hint(184, 96, _forecast == FishingWeather.Rain ? "明日 · 雨天" : "明日 · 晴天");
    }

    /// <summary>用鱼钩与饵粒标记库存，悬停说明下一竿是否会消耗。</summary>
    private void DrawBait(BaitGuide bait)
    {
        Color accent = bait.CanUse ? new Color("8ce6ad") : new Color("aaa7b3");
        Box(BaitBox, _hover == Item.Bait ? Ink : accent);
        Pixel(115, 17, 2, 9, accent);
        Pixel(112, 25, 5, 2, accent);
        Pixel(110, 22, 2, 4, accent);
        Pixel(112, 22, 1, 1, accent);
        Pixel(114, 18, 7, 4, accent);
        Pixel(116, 16, 3, 8, accent);
        Pixel(116, 18, 2, 2, Panel);
        Text($"×{_stock}", 121, 22, 25, 9, accent);
        if (_hover != Item.Bait)
            return;
        int x = Mathf.Clamp((int)_baitPointer.X - 112, 4, (int)Size.X - 228);
        int y = Mathf.Max((int)BaitBox.End.Y + 3, (int)_baitPointer.Y + 14);
        Box(new Rect2(x, y, 224, 70), accent);
        Text($"{bait.Name} · 剩余 {_stock} 颗", x + 4, y + 12, 216, 11, Gold);
        Text(bait.Location, x + 4, y + 28, 216, 10, Ink);
        Text(bait.Conditions, x + 4, y + 43, 216, 10, Ink);
        Text(bait.CanUse ? bait.Status : $"{bait.Status} · 不扣饵", x + 4, y + 58, 216, 10, accent);
    }

    /// <summary>展开书页、山景与店铺雨棚。</summary>
    private void DrawNavigation()
    {
        Box(Book, _hover == Item.Book ? Ink : Gold);
        Box(Scene, _hover == Item.Scene ? Ink : Gold);
        Box(Shop, _hover == Item.Shop ? Ink : Gold);
        Pixel(14, 17, 16, 12, Gold);
        for (int x = 15; x <= 23; x += 8)
        {
            Pixel(x, 16, 6, 11, Ink);
            for (int y = 18; y <= 24; y += 3)
                Pixel(x + 1, y, 4, 1, Gold);
        }
        Pixel(46, 15, 16, 14, new Color("80b4ca"));
        Pixel(48, 17, 3, 3, Ink);
        for (int i = 0; i < 5; i++)
            Pixel(56 - i * 2, 19 + i * 2, 2 + i * 3, 2, new Color("427672"));
        Pixel(56, 19, 2, 2, Ink);
        Pixel(79, 20, 14, 10, Ink);
        Pixel(81, 23, 4, 4, Panel);
        Pixel(87, 23, 4, 7, Panel);
        Pixel(79, 14, 14, 2, Gold);
        for (int i = 0; i < 6; i++)
            Pixel(77 + 3 * i, 16, 3, 5, i % 2 == 0 ? new Color("dc8065") : Ink);
        if (_hover == Item.Book)
            Hint(8, 32, "图鉴");
        if (_hover == Item.Scene || _hover == Item.Shop)
            Hint(_hover == Item.Scene ? 40 : 72, 88, _hover == Item.Scene ? "切换钓场" : "渔具商店");
    }

    /// <summary>提示放在下方，避免遮住相邻按钮。</summary>
    private void Hint(int x, int width, string text)
    {
        Pixel(x, 39, width, 18, Panel);
        Text(text, x, 48, width, 10, Ink);
    }

    /// <summary>沿用图鉴的暗底和内边框。</summary>
    private void Box(Rect2 rect, Color border)
    {
        DrawRect(new Rect2(rect.Position + new Vector2(1, 2), rect.Size), new Color("091723b8"));
        DrawRect(rect, Panel);
        DrawRect(rect.Grow(-2), border, false, 1);
    }

    /// <summary>按字体基线居中对齐中英文。</summary>
    private void Text(string text, int x, int y, int width, int size, Color color)
    {
        Font font = GetThemeDefaultFont();
        float baseline = Mathf.Round(y + (font.GetAscent(size) - font.GetDescent(size)) / 2);
        DrawString(font, new Vector2(x, baseline), text, HorizontalAlignment.Center, width, size, color);
    }

    /// <summary>用整数坐标保持像素边缘清晰。</summary>
    private void Pixel(int x, int y, int w, int h, Color color) => DrawRect(new Rect2(x, y, w, h), color);
}
