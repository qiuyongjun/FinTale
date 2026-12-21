using System;
using Godot;

namespace FinTale.UI;

/// <summary>抛竿蓄力条（占位 HUD）：绿→黄→橙红分段，白色刻线表示当前力度；只读取外部传入的力度值。</summary>
public partial class CastPowerBar : Control
{
    private static readonly Color TrackColor = new(0.06f, 0.05f, 0.03f, 0.85f);
    private static readonly Color BorderColor = new(0.66f, 0.5f, 0.26f, 0.95f);
    private static readonly Color LowColor = new(0.45f, 0.78f, 0.38f, 0.95f);
    private static readonly Color MidColor = new(1.0f, 0.82f, 0.36f, 0.95f);
    private static readonly Color HighColor = new(0.95f, 0.4f, 0.3f, 0.95f);

    private double _power;

    public void SetPower(double power)
    {
        double clamped = Math.Clamp(power, 0, 1);
        if (Math.Abs(clamped - _power) < 1e-6)
            return;
        _power = clamped;
        QueueRedraw();
    }

    public override void _Draw()
    {
        var outer = new Rect2(Vector2.Zero, Size);
        DrawRect(outer, TrackColor);
        // 像素风细边框
        DrawRect(new Rect2(0, 0, Size.X, 2), BorderColor);
        DrawRect(new Rect2(0, Size.Y - 2, Size.X, 2), BorderColor);
        DrawRect(new Rect2(0, 0, 2, Size.Y), BorderColor);
        DrawRect(new Rect2(Size.X - 2, 0, 2, Size.Y), BorderColor);

        float innerWidth = Size.X - 8f;
        float fillWidth = innerWidth * (float)_power;
        Color color = _power < 0.45 ? LowColor : _power < 0.8 ? MidColor : HighColor;
        DrawRect(new Rect2(4, 4, fillWidth, Size.Y - 8), color);
        if (fillWidth > 0)
            DrawRect(new Rect2(4 + fillWidth - 1, 1, 2, Size.Y - 2), Colors.White);
    }
}
