using System;
using FinTale.Fishing;
using Godot;

namespace FinTale.UI;

/// <summary>抛竿蓄力条：橙红→黄→绿分段，白色刻线表示当前力度（蓄力时来回摆动）；只读取外部传入的力度值。</summary>
public partial class CastPowerBar : Control
{
    private static readonly Color TrackColor = new("39212c");
    private static readonly Color BorderColor = new("f8ad4a");
    private static readonly Color LowColor = new("ff936b");
    private static readonly Color MidColor = new("ffcc45");
    private static readonly Color HighColor = new("68e5be");

    private double _power;

    /// <summary>仅在力度变化时重绘。</summary>
    public void SetPower(double power)
    {
        double clamped = Math.Clamp(power, 0, 1);
        if (Math.Abs(clamped - _power) < 1e-6)
            return;
        _power = clamped;
        QueueRedraw();
    }

    /// <summary>图鉴和抛竿共用分区颜色，方便对照目标鱼种。</summary>
    internal static Color ZoneColor(FishZone zone) => zone switch
    {
        FishZone.Near => LowColor,
        FishZone.Middle => MidColor,
        _ => HighColor,
    };

    /// <summary>每段对应一个鱼池，峰值仍显示 MAX。</summary>
    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), TrackColor);
        DrawRect(new Rect2(Vector2.One, Size - Vector2.One * 2), BorderColor);
        DrawRect(new Rect2(2, 2, Size.X - 4, Size.Y - 4), TrackColor);

        float width = _power > 0 ? Mathf.Max(1f, Mathf.Round((Size.X - 6) * (float)_power)) : 0f;
        FishZone zone = CastZones.ZoneFor(_power);
        Color color = ZoneColor(zone);
        float nearEnd = Mathf.Round(3f + (Size.X - 6f) * (float)CastZones.NearLimit);
        float farStart = Mathf.Round(3f + (Size.X - 6f) * (float)CastZones.FarLimit);
        DrawRect(new Rect2(3, 3, nearEnd - 3, Size.Y - 6), LowColor.Darkened(0.68f));
        DrawRect(new Rect2(nearEnd, 3, farStart - nearEnd, Size.Y - 6), MidColor.Darkened(0.68f));
        DrawRect(new Rect2(farStart, 3, Size.X - 3 - farStart, Size.Y - 6), HighColor.Darkened(0.68f));
        if (width > 0)
        {
            DrawRect(new Rect2(3, 3, width, Size.Y - 6), color);
            DrawRect(new Rect2(3, 3, width, 1), color.Lightened(0.5f));
            DrawRect(new Rect2(2 + width, 2, 1, Size.Y - 4), Colors.White);
        }

        // 与抽鱼共用 CastZones 的分界刻度：近岸 / 中距离 / 远水
        Color tick = new Color(1f, 0.94f, 0.74f, 0.55f);
        DrawRect(new Rect2(nearEnd, 3, 1, Size.Y - 6), tick);
        DrawRect(new Rect2(farStart, 3, 1, Size.Y - 6), tick);

        string label = _power >= FishConfig.MaxCastThreshold ? "远水 MAX" : CastZones.Label(zone);
        DrawRect(new Rect2(0, -14, Size.X, 14), TrackColor);
        DrawString(GetThemeDefaultFont(), new Vector2(0, -3), label,
            HorizontalAlignment.Center, Size.X, 10, color);
    }
}
