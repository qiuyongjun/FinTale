using System;
using Godot;

namespace FinTale.UI;

/// <summary>光照和降雨只影响场景表现，不消耗钓鱼或其他特效的随机数。</summary>
internal sealed class PondAtmosphere
{
    private static readonly Vector2 Lantern = new(245, 151);
    private readonly ShaderMaterial _light = new();
    private static readonly Color Amber = new("ffcb9b"), Overcast = new("aecbde"), Moonlight = new("a097c2");
    private readonly Random _random = new(7139);
    private readonly Drop[] _drops = new Drop[112];
    private float _night, _rain, _morning, _sunset;
    private bool _started;
    private string _sceneId = "river";

    public Color ActorTint { get; private set; } = Colors.White;
    public float Sunshine => (1 - _rain) * (1 - _night);

    /// <summary>底图单独受光，避免给整个窗口染色。</summary>
    public void Attach(TextureRect bank)
    {
        _light.Shader = GD.Load<Shader>("res://scripts/ui/pond_light.gdshader");
        _light.SetShaderParameter("lantern", Lantern);
        bank.Material = _light;
    }

    /// <summary>重置天气过渡，避免室外的雨和夜色短暂带进洞内。</summary>
    public void SetScene(string id)
    {
        _sceneId = id;
        _started = false;
        _light.SetShaderParameter("ocean", id == "ocean");
        _light.SetShaderParameter("cave", id == "underground");
    }

    /// <summary>用连续游戏小时控制晨昏，换日跳时和晴雨转换额外缓动。</summary>
    public void Update(float hour, bool raining, float delta)
    {
        if (_sceneId == "underground")
        {
            hour = 12;
            raining = false;
        }
        float step = _started ? Mathf.Min(1, delta * 0.45f) : 1;
        _morning = Mathf.MoveToward(_morning, 1 - Mathf.SmoothStep(6, 9, hour), step);
        _sunset = Mathf.MoveToward(_sunset, Mathf.SmoothStep(15.5f, 18, hour)
            * (1 - Mathf.SmoothStep(18, 20, hour)), step);
        _night = Mathf.MoveToward(_night, Mathf.SmoothStep(18, 20.5f, hour), step);
        _rain = Mathf.MoveToward(_rain, raining ? 1 : 0, step);
        _light.SetShaderParameter("morning", _morning);
        _light.SetShaderParameter("sunset", _sunset);
        _light.SetShaderParameter("night", _night);
        _light.SetShaderParameter("rain", _rain);
        ActorTint = Colors.White.Lerp(Amber, _morning * 0.48f + _sunset)
            .Lerp(Overcast, _rain).Lerp(Moonlight, _night);

        if (_rain > 0)
        {
            for (int i = 0; i < _drops.Length; i++)
            {
                ref Drop drop = ref _drops[i];
                drop.Age += delta;
                if (drop.Speed == 0 || drop.Age >= 0.42f)
                    Reset(ref drop, drop.Speed == 0);
            }
        }
        _started = true;
    }

    /// <summary>负年龄表示下落，零点命中地面，正年龄留给涟漪扩散。</summary>
    private void Reset(ref Drop drop, bool scatter)
    {
        drop.Hit = new Vector2(_random.Next(-16, 288), _random.Next(8, 270));
        drop.Speed = _random.Next(205, 345);
        float flight = drop.Hit.Y / drop.Speed;
        drop.Age = scatter ? _random.NextSingle() * (flight + 0.42f) - flight : -flight;
    }

    /// <summary>水面检查使用原图遮罩，雨圈独立绘制，避免挤掉浮标涟漪。</summary>
    public void DrawRain(CanvasItem canvas, Func<int, int, bool> isWater)
    {
        if (_rain <= 0)
            return;
        foreach (Drop drop in _drops)
        {
            if (drop.Age < 0)
            {
                Vector2 velocity = new(-0.18f * drop.Speed, drop.Speed);
                Vector2 head = drop.Hit + velocity * drop.Age;
                float alpha = _rain * (drop.Speed - 80) / 455;
                canvas.DrawLine(head.Round(), (head - velocity * 0.035f).Round(),
                    new Color(0.78f, 0.9f, 1, alpha), 1);
            }
            else if (isWater((int)drop.Hit.X, (int)drop.Hit.Y))
            {
                float t = drop.Age / 0.42f;
                canvas.DrawSetTransform(drop.Hit, 0, new Vector2(1, 0.43f));
                canvas.DrawArc(Vector2.Zero, 1 + 6 * t, 0, Mathf.Tau, 14,
                    new Color(0.75f, 0.91f, 1, (1 - t) * _rain * 0.56f), 1.2f);
                canvas.DrawSetTransform(Vector2.Zero, 0, Vector2.One);
            }
        }
    }

    /// <summary>岸灯与底图光晕共用坐标，晴夜才出现萤火虫。</summary>
    public void DrawNight(CanvasItem canvas, float time)
    {
        if (_night <= 0)
            return;
        var ink = new Color(0.15f, 0.09f, 0.19f, _night);
        canvas.DrawRect(new Rect2(Lantern + new Vector2(-4, -5), new Vector2(9, 12)), ink);
        canvas.DrawRect(new Rect2(Lantern + new Vector2(-5, -5), new Vector2(11, 2)), ink);
        canvas.DrawRect(new Rect2(Lantern + new Vector2(-2, -7), new Vector2(5, 2)), ink);
        canvas.DrawRect(new Rect2(Lantern + new Vector2(-3, -3), new Vector2(7, 8)), new Color(1, 0.57f, 0.12f, _night));
        canvas.DrawRect(new Rect2(Lantern + new Vector2(-2, -2), new Vector2(5, 6)), new Color(1, 0.96f, 0.62f, _night));
        if (_sceneId != "river")
            return;
        for (int i = 0; i < 9; i++)
        {
            float phase = i * 4.3f + time * (0.6f + i * 0.04f);
            float alpha = _night * (1 - _rain) * Mathf.SmoothStep(-0.55f, 0.95f, Mathf.Sin(phase * 2));
            Vector2 pos = new(202 + i * 37 % 72 + Mathf.Sin(phase) * 10, 48 + i * 61 % 165 + Mathf.Cos(phase * 1.3f) * 8);
            canvas.DrawCircle(pos.Round(), 4, new Color(0.85f, 1, 0.32f, alpha * 0.15f));
            canvas.DrawRect(new Rect2(pos.Round(), Vector2.One * 2), new Color(1, 1, 0.54f, alpha));
        }
    }

    private struct Drop
    {
        public Vector2 Hit;
        public float Age, Speed;
    }
}
