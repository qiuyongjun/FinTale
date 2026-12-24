using System.Collections.Generic;
using FinTale.Collection;
using FinTale.Fishing;
using Godot;

namespace FinTale.UI;

/// <summary>钓场选择面板，展示每站实景、图鉴进度和解锁条件。</summary>
public partial class ScenePicker : Control
{
    private sealed record Row(string Id, string Name, string Progress, string Action,
        bool Unlocked, bool Current, Texture2D? Preview);
    private readonly List<Row> _rows = new();
    private static readonly Rect2 Panel = new(25, 20, 238, 196);
    private static readonly Rect2 CloseButton = new(232, 25, 24, 22);
    private static readonly Color Gold = new("ffbf60"), Ink = new("fff0c6"), Muted = new("b9b5c7");
    private int _hover = -1;

    /// <summary>打开时读取进度，锁定行显示上一个钓场尚缺的鱼种数量。</summary>
    public void Open(FishCatalog catalog, CompendiumService book, string current)
    {
        _rows.Clear();
        foreach (SceneCatalog scene in book.OrderedScenes())
        {
            string id = scene.Id;
            SceneProgress progress = book.GetProgress(id);
            bool unlocked = book.IsUnlocked(id);
            string action = id == current ? "当前钓场" : "前往  ›";
            if (!unlocked)
            {
                SceneCatalog previous = catalog.GetScene(scene.PrerequisiteScene);
                SceneProgress need = book.GetProgress(previous.Id);
                action = book.IsUnlocked(previous.Id)
                    ? $"{previous.DisplayName}还差 {need.Total - need.Discovered} 种"
                    : $"需集齐{previous.DisplayName}图鉴";
            }
            _rows.Add(new Row(id, scene.DisplayName, $"图鉴 {progress.Discovered}/{progress.Total}",
                action, unlocked, id == current, GD.Load<Texture2D>(scene.BackgroundPath)));
        }
        _hover = -1;
        Show();
        QueueRedraw();
    }

    /// <summary>绘制和点击共用整行边界。</summary>
    private static Rect2 Bounds(int i) => new(34, 51 + i * 54, 220, 49);

    /// <summary>面板内的空白与锁定行不触发切换，关闭操作由主窗口吞掉。</summary>
    public string? HandleInput(Vector2 point, bool pressed, bool escape)
    {
        int hover = -1;
        for (int i = 0; i < _rows.Count; i++)
            if (Bounds(i).HasPoint(point) && _rows[i].Unlocked)
                hover = i;
        if (_hover != hover)
        {
            _hover = hover;
            QueueRedraw();
        }
        if (escape || (pressed && (!Panel.HasPoint(point) || CloseButton.HasPoint(point))))
            Hide();
        else if (pressed && hover >= 0)
        {
            Hide();
            return _rows[hover].Id;
        }
        return null;
    }

    /// <summary>用金边标明所在钓场，灰色缩略图区分未解锁的钓场。</summary>
    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), new Color("100d218c"));
        DrawRect(Panel, new Color("251e33"));
        DrawRect(Panel.Grow(-2), Gold, false);
        Text("选择钓场", 36, 36, 100, 13, Gold);
        Text("×", 238, 36, 17, 16, Ink);
        for (int i = 0; i < _rows.Count; i++)
        {
            Row row = _rows[i];
            Rect2 rect = Bounds(i);
            int y = (int)rect.Position.Y;
            DrawRect(rect, new Color(i == _hover ? "51435a" : "332c42"));
            DrawRect(rect, row.Current ? Gold : i == _hover ? Ink : new Color("64556b"), false);
            if (row.Preview != null)
                DrawTextureRectRegion(row.Preview, new Rect2(39, y + 5, 58, 39),
                    new Rect2(114, 1, 174, 117), row.Unlocked ? Colors.White : new Color("888596"));
            Text(row.Name, 104, y + 16, 57, 12, row.Unlocked ? Ink : Muted);
            Text(row.Progress, 104, y + 33, 66, 10, Muted);
            Text(row.Action, 165, y + 24, 83, 10, row.Unlocked ? Gold : Muted, HorizontalAlignment.Right);
        }
    }

    /// <summary>以像素中心线对齐不同字号。</summary>
    private void Text(string value, int x, int y, int width, int size, Color color,
        HorizontalAlignment alignment = HorizontalAlignment.Left)
    {
        Font font = GetThemeDefaultFont();
        float baseline = Mathf.Round(y + (font.GetAscent(size) - font.GetDescent(size)) / 2);
        DrawString(font, new Vector2(x, baseline), value, alignment, width, size, color);
    }
}
