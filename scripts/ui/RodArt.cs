using FinTale.Fishing;
using Godot;

namespace FinTale.UI;

/// <summary>场景与商店共用竿身和线轮，装饰跟随握把与竿尖之间的弧线。</summary>
internal static class RodArt
{
    private readonly record struct Finish(Color Ink, Color Body, Color Shine, Color Accent);

    private static readonly Finish Bamboo = new(new("492334"), new("e59742"), new("ffbf55"), new("e3f5db"));
    private static readonly Finish Steel = new(new("102540"), new("4789ba"), new("defbff"), new("51faff"));
    private static readonly Finish Gold = new(new("632133"), new("ff9b16"), new("fff78a"), new("ed3743"));
    private static readonly Finish Crystal = new(new("291347"), new("9a45fa"), new("f9adff"), new("61fff7"));

    /// <summary>保留原有竹竿轮廓，进阶竿用更宽的竿身、护箍和不同形状的轮芯。</summary>
    public static void Draw(CanvasItem canvas, string id, Vector2 grip, Vector2 tip, float time)
    {
        Finish paint = id switch
        {
            FishingRods.Iron => Steel,
            FishingRods.Gold => Gold,
            FishingRods.Iridium => Crystal,
            _ => Bamboo,
        };
        Vector2 mid = grip.Lerp(tip, 0.52f).Round() + Vector2.Up * 2;
        Vector2 reel = grip.Lerp(mid, 0.22f).Round() + Vector2.Down;
        if (id == FishingRods.Bamboo)
        {
            canvas.DrawLine(grip, mid, paint.Ink, 3);
            canvas.DrawLine(mid, tip, paint.Ink, 2);
            canvas.DrawLine(grip, mid, paint.Shine, 1);
            canvas.DrawLine(mid, tip, paint.Body, 1);
            Block(canvas, mid, 2, 3, paint.Ink);
            Block(canvas, reel + Vector2.One, 4, 4, paint.Ink);
            Block(canvas, reel + Vector2.One, 2, 2, paint.Accent);
            return;
        }

        Vector2 normal = (grip - tip).Normalized().Orthogonal();
        canvas.DrawLine(grip, mid, paint.Ink, 5);
        canvas.DrawLine(mid, tip, paint.Ink, 3);
        canvas.DrawLine(grip, mid, paint.Body, 3);
        canvas.DrawLine(mid, tip, paint.Shine, 1);
        canvas.DrawLine(grip + normal, mid + normal, paint.Shine, 1);
        Vector2 guide = mid.Lerp(tip, 0.64f).Round();
        reel += Vector2.Down * 2;
        switch (id)
        {
            case FishingRods.Iron:
                Band(canvas, mid, normal, paint);
                Band(canvas, mid.Lerp(grip, 0.34f).Round(), normal, paint);
                Band(canvas, guide, normal, paint);
                Block(canvas, reel, 7, 6, paint.Ink);
                Block(canvas, reel, 5, 4, paint.Body);
                Block(canvas, reel, 2, 4, paint.Accent);
                break;
            case FishingRods.Gold:
                Band(canvas, guide, normal, paint);
                Gem(canvas, mid, paint);
                Block(canvas, reel, 7, 5, paint.Ink);
                Block(canvas, reel, 5, 7, paint.Ink);
                Block(canvas, reel, 5, 5, paint.Body);
                Block(canvas, reel, 3, 3, paint.Accent);
                Block(canvas, reel + Vector2.Up + Vector2.Left, 2, 1, paint.Shine);
                break;
            case FishingRods.Iridium:
                canvas.DrawLine(mid, tip, paint.Body, 2);
                Gem(canvas, reel, paint);
                Gem(canvas, mid, paint);
                Star(canvas, guide, paint.Accent, 3);
                int radius = 2 + Mathf.RoundToInt(Mathf.Sin(time * 4));
                Star(canvas, mid.Lerp(grip, 0.45f).Round() + normal * 6, paint.Shine, radius);
                break;
        }
        if (id is FishingRods.Gold or FishingRods.Iron)
        {
            float sweep = time % (id == FishingRods.Gold ? 2.6f : 4f) / 0.65f;
            if (sweep < 1)
            {
                Vector2 light = sweep < 0.5f ? reel.Lerp(mid, sweep * 2) : mid.Lerp(tip, sweep * 2 - 1);
                if (id == FishingRods.Gold)
                    Star(canvas, light, paint.Shine, 1 + Mathf.RoundToInt(3 * Mathf.Sin(sweep * Mathf.Pi)));
                else
                    Block(canvas, light, 2, 2, Colors.White);
            }
        }
    }

    /// <summary>护箍垂直于竿身，抬竿时仍能看出分节。</summary>
    private static void Band(CanvasItem canvas, Vector2 center, Vector2 normal, Finish paint)
    {
        canvas.DrawLine(center - normal * 3, center + normal * 3, paint.Ink, 4);
        canvas.DrawLine(center - normal * 2, center + normal * 2, paint.Accent, 2);
    }

    /// <summary>用阶梯边缘画出带高光的菱形镶嵌。</summary>
    private static void Gem(CanvasItem canvas, Vector2 center, Finish paint)
    {
        for (int y = -4; y <= 4; y++)
        {
            int width = 9 - 2 * Mathf.Abs(y);
            Vector2 row = center + Vector2.Down * y;
            Block(canvas, row, width, 1, paint.Ink);
            if (width > 2)
                Block(canvas, row, width - 2, 1, y < 0 ? paint.Shine : paint.Body);
        }
        Block(canvas, center, 3, 3, paint.Accent);
    }

    /// <summary>四角星保持屏幕朝向，避免挥竿时细线闪烁。</summary>
    private static void Star(CanvasItem canvas, Vector2 center, Color color, int radius)
    {
        Block(canvas, center, radius * 2 + 1, 1, color);
        Block(canvas, center, 1, radius * 2 + 1, color);
        Block(canvas, center, 1, 1, Colors.White);
    }

    /// <summary>装饰对齐原生分辨率的像素网格。</summary>
    private static void Block(CanvasItem canvas, Vector2 center, int width, int height, Color color) =>
        canvas.DrawRect(new Rect2(center.Round() - new Vector2(width / 2, height / 2), new Vector2(width, height)), color);
}
