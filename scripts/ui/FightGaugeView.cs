using System;
using Godot;

namespace FinTale.UI;

/// <summary>
/// T2 占位遛鱼仪表（星露谷式升降条）：
/// 左侧进度条（满=成功，空=脱钩）；右侧量程列内，绿色接鱼条随按住上浮/松开下沉，
/// 鱼标记上下移动；两者重叠时进度上升（接鱼条变亮）、否则下降。冲刺预警时在鱼上方画“!”。
/// 纯显示控件，只读取外部传入的状态值。
/// </summary>
public partial class FightGaugeView : Control
{
    private static readonly Color PanelColor = new(0.05f, 0.13f, 0.19f, 0.92f);
    private static readonly Color PanelBorder = new(0.72f, 0.88f, 0.93f, 0.6f);
    private static readonly Color ColumnColor = new(0.02f, 0.07f, 0.11f, 0.92f);
    private static readonly Color ColumnBorder = new(0.45f, 0.6f, 0.7f, 0.55f);
    private static readonly Color TrackColor = new(0.03f, 0.09f, 0.13f, 0.9f);
    private static readonly Color ProgressColor = new(1.0f, 0.86f, 0.45f, 0.95f);
    private static readonly Color ProgressLowColor = new(1.0f, 0.5f, 0.42f, 0.95f);
    private static readonly Color BarColor = new(0.33f, 0.78f, 0.45f, 0.5f);
    private static readonly Color BarColorOverlap = new(0.45f, 0.9f, 0.55f, 0.72f);
    private static readonly Color BarBorder = new(0.66f, 0.96f, 0.74f, 0.95f);
    private static readonly Color WarnColor = new(1.0f, 0.84f, 0.38f, 1.0f);

    private StyleBoxFlat? _panelStyle;
    private StyleBoxFlat? _columnStyle;
    private StyleBoxFlat? _barStyle;
    private StyleBoxFlat? _barOverlapStyle;
    private Texture2D? _fishTexture;

    private double _progress;
    private double _barCenter = 0.5;
    private double _barHalf = 0.11;
    private double _fishPos = 0.5;
    private double _fishHalf = 0.045;
    private bool _overlap;
    private bool _telegraph;

    public override void _Ready()
    {
        _panelStyle = MakeStyle(PanelColor, PanelBorder, 12, 2);
        _columnStyle = MakeStyle(ColumnColor, ColumnBorder, 8, 1);
        _barStyle = MakeStyle(BarColor, BarBorder, 7, 2);
        _barOverlapStyle = MakeStyle(BarColorOverlap, BarBorder, 7, 2);
        _fishTexture = GD.Load<Texture2D>("res://assets/placeholder/fish_marker.svg");
    }

    public void SetState(double progress, double barCenter, double barHalf, double fishPos, double fishHalf, bool overlap, bool telegraph)
    {
        _progress = Math.Clamp(progress, 0, 1);
        _barCenter = Math.Clamp(barCenter, 0, 1);
        _barHalf = barHalf;
        _fishPos = Math.Clamp(fishPos, 0, 1);
        _fishHalf = fishHalf;
        _overlap = overlap;
        _telegraph = telegraph;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_panelStyle == null || _columnStyle == null || _barStyle == null || _barOverlapStyle == null)
            return;

        DrawStyleBox(_panelStyle, new Rect2(Vector2.Zero, Size));

        const float top = 14f;
        float height = Size.Y - 28f;
        float bottom = top + height;

        // 左侧进度条（从下往上）
        const float progressX = 14f;
        const float progressWidth = 12f;
        DrawRect(new Rect2(progressX, top, progressWidth, height), TrackColor);
        float progressHeight = height * (float)_progress;
        Color progressColor = _progress < 0.25 ? ProgressLowColor : ProgressColor;
        DrawRect(new Rect2(progressX, bottom - progressHeight, progressWidth, progressHeight), progressColor);

        // 右侧量程列
        const float columnX = 40f;
        float columnWidth = Size.X - columnX - 14f;
        DrawStyleBox(_columnStyle, new Rect2(columnX, top, columnWidth, height));

        // 接鱼条（绿色，随 barCenter 上下）
        float barHeight = Math.Max(8f, (float)(_barHalf * 2 * height));
        float barY = bottom - (float)_barCenter * height - barHeight / 2f;
        DrawStyleBox(_overlap ? _barOverlapStyle : _barStyle, new Rect2(columnX + 4f, barY, columnWidth - 8f, barHeight));

        // 鱼标记
        float fishY = bottom - (float)_fishPos * height;
        if (_fishTexture != null)
        {
            var fishSize = new Vector2(28f, 17.5f);
            DrawTextureRect(_fishTexture, new Rect2(columnX + (columnWidth - fishSize.X) / 2f, fishY - fishSize.Y / 2f, fishSize), false);
        }

        // 冲刺预警“!”
        if (_telegraph)
        {
            Font font = GetThemeDefaultFont();
            float warnY = Math.Max(top + 14f, fishY - 14f);
            DrawString(font, new Vector2(columnX + columnWidth / 2f - 4f, warnY), "!", HorizontalAlignment.Left, -1, 20, WarnColor);
        }
    }

    private static StyleBoxFlat MakeStyle(Color bg, Color border, int radius, int borderWidth)
    {
        var box = new StyleBoxFlat { BgColor = bg, BorderColor = border, AntiAliasing = true };
        box.SetCornerRadiusAll(radius);
        box.SetBorderWidthAll(borderWidth);
        return box;
    }
}
