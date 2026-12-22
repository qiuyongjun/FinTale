using System;
using Godot;

namespace FinTale.UI;

/// <summary>
/// 纵向遛鱼仪表：鱼标记和接鱼条沿量程移动，重叠时进度上升，脱离时进度下降。
/// 纯显示控件，只读取外部传入的状态值。
/// </summary>
public partial class FightGaugeView : Control
{
    // 与 gauge.png 中的水槽、进度槽共用上下边界。
    private const int Top = 6;
    private const int HeightPx = 108;
    private const int TrackX = 15;
    private const int TrackWidth = 13;
    private const int ProgressX = 32;

    private Texture2D? _gaugeTexture;
    private Texture2D? _fishTexture;

    private double _progress;
    private double _barCenter = 0.5;
    private double _barHalf = 0.11;
    private double _fishPos = 0.5;
    private bool _overlap;
    private bool _telegraph;

    /// <summary>统一鱼标，成功上鱼时才揭晓鱼种。</summary>
    public override void _Ready()
    {
        _fishTexture = GD.Load<Texture2D>("res://assets/art/spring/marker.png");
        _gaugeTexture = GD.Load<Texture2D>("res://assets/art/spring/gauge.png");
    }

    /// <summary>同步玩法提供的鱼和接鱼条位置。</summary>
    public void SetState(double progress, double barCenter, double barHalf, double fishPos, bool overlap, bool telegraph)
    {
        _progress = Math.Clamp(progress, 0, 1);
        _barCenter = Math.Clamp(barCenter, 0, 1);
        _barHalf = barHalf;
        _fishPos = Math.Clamp(fishPos, 0, 1);
        _overlap = overlap;
        _telegraph = telegraph;
        QueueRedraw();
    }

    /// <summary>按从下往上的量程绘制进度和鱼讯。</summary>
    public override void _Draw()
    {
        if (_gaugeTexture == null || _fishTexture == null)
            return;

        DrawTexture(_gaugeTexture, Vector2.Zero);
        int progress = Mathf.RoundToInt(HeightPx * (float)_progress);
        if (progress > 0)
        {
            Color color = _progress < 0.33 ? new("ff7824") : _progress < 0.66 ? new("ffcb25") : new("8af615");
            int y = Top + HeightPx - progress;
            DrawRect(new Rect2(ProgressX, y, 4, progress), color);
            DrawRect(new Rect2(ProgressX, y, 1, progress), color.Lightened(0.35f));
        }

        int top = TrackY(_barCenter + _barHalf);
        int bottom = TrackY(_barCenter - _barHalf);
        DrawRect(new Rect2(TrackX, top, TrackWidth, bottom - top), new Color("266031"));
        DrawRect(new Rect2(TrackX + 1, top + 1, TrackWidth - 2, bottom - top - 2),
            _overlap ? new Color("81eb15") : new Color("77c343cc"));
        DrawRect(new Rect2(TrackX + 1, top + 1, TrackWidth - 2, 1), new Color("e7ff88"));

        int fishY = TrackY(_fishPos);
        DrawTexture(_fishTexture, new Vector2(TrackX, fishY - 5));
        if (_telegraph)
        {
            // 鱼贴近顶端时将预警移到鱼下方，避免越出水槽。
            int y = fishY < Top + 17 ? fishY + 7 : fishY - 17;
            DrawRect(new Rect2(19, y, 5, 10), new Color("682839"));
            DrawRect(new Rect2(20, y + 1, 3, 5), new Color("fff55d"));
            DrawRect(new Rect2(20, y + 7, 3, 2), new Color("fff55d"));
        }
    }

    /// <summary>进度从底部起算，鱼和接鱼条在同一像素网格上移动。</summary>
    private static int TrackY(double position) => Top + Mathf.RoundToInt((float)(1 - position) * HeightPx);
}
