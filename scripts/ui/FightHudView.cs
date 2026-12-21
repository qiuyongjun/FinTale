using System;
using Godot;

namespace FinTale.UI;

/// <summary>
/// T2 占位战斗仪表：上行张力条（低张力区/安全区/危险区 + 当前张力），下行捕获进度条。
/// 纯显示控件，只读取外部传入的状态值。
/// </summary>
public partial class FightHudView : Control
{
    private static readonly Color TrackColor = new(0.04f, 0.11f, 0.16f, 0.88f);
    private static readonly Color SlackZoneColor = new(0.38f, 0.52f, 0.66f, 0.58f);
    private static readonly Color SafeZoneColor = new(0.22f, 0.55f, 0.45f, 0.52f);
    private static readonly Color DangerZoneColor = new(0.78f, 0.26f, 0.30f, 0.62f);
    private static readonly Color TensionNormalColor = new(1.0f, 0.80f, 0.36f, 0.95f);
    private static readonly Color TensionSlackColor = new(0.62f, 0.76f, 0.86f, 0.95f);
    private static readonly Color TensionDangerColor = new(1.0f, 0.38f, 0.38f, 1.0f);
    private static readonly Color ProgressColor = new(1.0f, 0.86f, 0.45f, 0.95f);
    private static readonly Color CaptionColor = new(0.86f, 0.93f, 0.97f, 0.92f);

    private double _tension;
    private double _progress;
    private double _slackThreshold = 0.15;
    private double _dangerThreshold = 0.85;

    public void SetState(double tension, double progress, double slackThreshold, double dangerThreshold)
    {
        _tension = Math.Clamp(tension, 0, 1);
        _progress = Math.Clamp(progress, 0, 1);
        _slackThreshold = slackThreshold;
        _dangerThreshold = dangerThreshold;
        QueueRedraw();
    }

    public override void _Draw()
    {
        Font font = GetThemeDefaultFont();
        const int fontSize = 11;
        const float barX = 48f;
        float barWidth = Math.Max(10f, Size.X - barX - 18f);

        DrawString(font, new Vector2(16, 24), "张力", HorizontalAlignment.Left, -1, fontSize, CaptionColor);
        DrawTensionBar(new Rect2(barX, 12, barWidth, 14));

        DrawString(font, new Vector2(16, 48), "进度", HorizontalAlignment.Left, -1, fontSize, CaptionColor);
        DrawRect(new Rect2(barX, 37, barWidth, 12), TrackColor);
        DrawRect(new Rect2(barX, 37, barWidth * (float)_progress, 12), ProgressColor);
    }

    private void DrawTensionBar(Rect2 bar)
    {
        float width = bar.Size.X;
        DrawRect(bar, TrackColor);
        DrawRect(new Rect2(bar.Position.X, bar.Position.Y, width * (float)_slackThreshold, bar.Size.Y), SlackZoneColor);
        DrawRect(new Rect2(bar.Position.X + width * (float)_slackThreshold, bar.Position.Y, width * (float)(_dangerThreshold - _slackThreshold), bar.Size.Y), SafeZoneColor);
        DrawRect(new Rect2(bar.Position.X + width * (float)_dangerThreshold, bar.Position.Y, width * (float)(1 - _dangerThreshold), bar.Size.Y), DangerZoneColor);

        // 当前张力：底部亮条 + 竖直白线标记，叠加在分区之上
        Color fillColor = _tension >= _dangerThreshold ? TensionDangerColor
            : _tension < _slackThreshold ? TensionSlackColor
            : TensionNormalColor;
        float fillWidth = width * (float)_tension;
        DrawRect(new Rect2(bar.Position.X, bar.Position.Y + bar.Size.Y - 6, fillWidth, 6), fillColor);
        DrawRect(new Rect2(bar.Position.X + fillWidth - 1, bar.Position.Y - 2, 2, bar.Size.Y + 4), Colors.White);
    }
}
