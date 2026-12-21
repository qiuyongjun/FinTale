using System;
using System.Collections.Generic;
using FinTale.Fishing;
using Godot;

namespace FinTale.UI;

/// <summary>
/// 场景动效层（覆盖场景 288x236 局部坐标，纯展示，不参与玩法判定）：
/// - 人物精灵（从原场景裁出，叠在无人物背景上）：待机呼吸起伏、蓄力后仰+满力抖动、松手前冲挥竿、
///   鱼讯紧张抖动、遛鱼前倾、成功小跳、失败垂头；CurrentFisherOffset 供鱼线跟随竿尖。
/// - 水面：波光闪烁、随机小涟漪、水下鱼影游动、浮标周围涟漪、落水/鱼讯像素水花、成功时鱼跃出水。
/// - 环境：飘落花瓣与落叶、花丛边的蝴蝶扇翅。
/// </summary>
public partial class PondEffectsView : Control
{
    public const int SceneW = 288;
    public const int SceneH = 236;

    // 人物精灵（原场景中的人物+板凳+鱼竿裁剪块）与它在场景中的位置
    private static readonly Rect2 FisherRect = new(108, 60, 116, 96);
    // 水面取点范围（避开顶部芦苇与倒影区）
    private const float WaterMinX = 12f;
    private const float WaterMaxX = 146f;
    private const float WaterMinY = 104f;
    private const float WaterMaxY = 224f;

    private readonly Random _rng = new(20261221);
    private readonly List<Ripple> _ripples = new();
    private readonly List<SplashDrop> _drops = new();
    private readonly List<Sparkle> _sparkles = new();
    private readonly List<Petal> _petals = new();
    private readonly List<FishShadow> _fishShadows = new();
    private readonly List<Butterfly> _butterflies = new();

    private Texture2D? _fisherTexture;
    private Texture2D? _fishTexture;
    private bool[]? _waterMask;
    private bool _initialized;

    private float _time;
    private FishingPhase _phase = FishingPhase.Idle;
    private FishingPhase _prevPhase = FishingPhase.Idle;
    private double _chargePower;
    private float _castK = 1f;
    private float _phaseTime;
    private bool _resultSuccess;
    private Vector2 _landAnchor = new(94f, 152f);
    private float _ambientRippleTimer;
    private float _bobberRippleTimer;
    private JumpFish _jump;

    /// <summary>人物精灵当前相对原位（FisherRect.Position）的像素偏移，鱼线竿尖锚点需叠加它。</summary>
    public Vector2I CurrentFisherOffset { get; private set; }

    /// <summary>每帧由 MainWindow 调用：传入会话状态与浮标落点（场景局部坐标），推进并排入重绘。</summary>
    public void Sync(double delta, FishingSession s, Vector2 landAnchorLocal)
    {
        EnsureInit();
        float dt = (float)delta;
        _time += dt;
        _landAnchor = landAnchorLocal;
        _phase = s.Phase;
        _chargePower = s.ChargePower;
        _phaseTime = (float)s.PhaseTimeSeconds;
        _resultSuccess = s.IsSuccess;
        _castK = _phase == FishingPhase.Casting
            ? Mathf.Clamp(_phaseTime / Mathf.Max(0.01f, (float)s.CastFlightSeconds), 0f, 1f)
            : 1f;

        // 阶段切换时触发水花/涟漪/鱼跃
        if (_phase != _prevPhase)
        {
            switch (_phase)
            {
                case FishingPhase.Waiting when _prevPhase == FishingPhase.Casting:
                    SpawnSplash(_landAnchor, 8, 1.0f);
                    SpawnRipple(_landAnchor, 15f, 0.8f, 0.75f);
                    _bobberRippleTimer = 0.25f;
                    break;
                case FishingPhase.Bite:
                    SpawnSplash(_landAnchor, 11, 1.25f);
                    SpawnRipple(_landAnchor, 17f, 0.7f, 0.85f);
                    break;
                case FishingPhase.Result:
                    if (s.IsSuccess)
                    {
                        _jump = new JumpFish { Active = true, Age = 0f, From = _landAnchor };
                        SpawnSplash(_landAnchor + new Vector2(-14f, 0f), 6, 0.9f);
                    }
                    else if (s.Failure == FailureReason.HookOff)
                    {
                        SpawnRipple(_landAnchor, 13f, 0.9f, 0.6f);
                    }
                    break;
            }
            _prevPhase = _phase;
        }

        CurrentFisherOffset = FisherOffset();

        // 安静阶段的远处小涟漪（等待/蓄力/待机时水面不静止）
        if (_phase == FishingPhase.Idle || _phase == FishingPhase.Waiting || _phase == FishingPhase.Charging)
        {
            _ambientRippleTimer -= dt;
            if (_ambientRippleTimer <= 0f)
            {
                _ambientRippleTimer = 1.6f + (float)_rng.NextDouble() * 1.6f;
                SpawnRipple(RandomWaterPoint(110f, 220f), 8f + (float)_rng.NextDouble() * 6f, 1.3f, 0.4f);
            }
        }

        // 浮标周围涟漪
        if (_phase == FishingPhase.Waiting)
        {
            _bobberRippleTimer -= dt;
            if (_bobberRippleTimer <= 0f)
            {
                _bobberRippleTimer = 1.3f;
                SpawnRipple(_landAnchor, 12f, 0.9f, 0.55f);
            }
        }
        else if (_phase == FishingPhase.Bite)
        {
            _bobberRippleTimer -= dt;
            if (_bobberRippleTimer <= 0f)
            {
                _bobberRippleTimer = 0.32f;
                SpawnRipple(_landAnchor, 11f, 0.5f, 0.7f);
            }
        }

        // 粒子推进
        for (int i = _ripples.Count - 1; i >= 0; i--)
        {
            Ripple r = _ripples[i];
            r.Age += dt;
            if (r.Age >= r.Life)
                _ripples.RemoveAt(i);
            else
                _ripples[i] = r;
        }
        for (int i = _drops.Count - 1; i >= 0; i--)
        {
            SplashDrop d = _drops[i];
            d.Age += dt;
            d.Vel = new Vector2(d.Vel.X, d.Vel.Y + 170f * dt);
            d.Pos += d.Vel * dt;
            if (d.Age >= d.Life)
                _drops.RemoveAt(i);
            else
                _drops[i] = d;
        }
        for (int i = 0; i < _petals.Count; i++)
        {
            Petal p = _petals[i];
            p.Pos = new Vector2(
                p.Pos.X + (p.SpeedX + Mathf.Sin(_time * p.SwayFreq + p.Phase) * p.SwayAmp) * dt,
                p.Pos.Y + p.SpeedY * dt);
            if (p.Pos.X < -8f || p.Pos.Y > SceneH + 6f)
                p.Pos = new Vector2(280f + (float)_rng.NextDouble() * 30f, -(float)_rng.NextDouble() * 30f);
            _petals[i] = p;
        }
        for (int i = 0; i < _fishShadows.Count; i++)
        {
            FishShadow f = _fishShadows[i];
            f.X += f.Speed * f.Dir * dt;
            if (f.X < 18f)
            {
                f.X = 18f;
                f.Dir = 1;
            }
            else if (f.X > 116f)
            {
                f.X = 116f;
                f.Dir = -1;
            }
            _fishShadows[i] = f;
        }
        for (int i = 0; i < _butterflies.Count; i++)
        {
            Butterfly b = _butterflies[i];
            b.Pos = b.Anchor + new Vector2(
                Mathf.Sin(_time * 0.55f + b.Phase) * 16f + Mathf.Sin(_time * 1.7f + b.Phase) * 4f,
                Mathf.Cos(_time * 0.75f + b.Phase) * 9f + Mathf.Sin(_time * 2.3f + b.Phase) * 3f);
            _butterflies[i] = b;
        }
        if (_jump.Active)
        {
            _jump.Age += dt;
            if (_jump.Age >= 0.75f)
                _jump.Active = false;
        }

        QueueRedraw();
    }

    public override void _Draw()
    {
        if (!_initialized || _fisherTexture == null)
            return;

        // ---- 水面：水下鱼影 ----
        var shadowColor = new Color(0.05f, 0.24f, 0.32f, 0.26f);
        foreach (FishShadow f in _fishShadows)
        {
            Vector2 p = new(f.X, f.Y + Mathf.Sin(_time * 1.6f + f.Phase) * 1.5f);
            DrawSetTransform(p, 0, new Vector2(1f, 0.5f));
            DrawCircle(Vector2.Zero, f.Size, shadowColor);
            DrawColoredPolygon(new[]
            {
                new Vector2(f.Size * 0.6f * f.Dir, 0),
                new Vector2(f.Size * 1.5f * f.Dir, f.Size * 0.55f),
                new Vector2(f.Size * 1.5f * f.Dir, -f.Size * 0.55f),
            }, shadowColor);
        }
        DrawSetTransform(Vector2.Zero, 0, Vector2.One);

        // ---- 水面：波光闪烁 ----
        foreach (Sparkle sp in _sparkles)
        {
            float tw = Mathf.Sin(_time * sp.Speed + sp.Phase);
            if (tw <= 0.2f)
                continue;
            float a = Mathf.Clamp((tw - 0.2f) / 0.8f, 0f, 1f) * 0.55f;
            var c = new Color(0.92f, 0.99f, 1f, a);
            DrawRect(new Rect2(sp.Pos.X - sp.Size * 0.5f, sp.Pos.Y, sp.Size, 1f), c);
            DrawRect(new Rect2(sp.Pos.X - 0.5f, sp.Pos.Y - 1f, 1f, 3f), new Color(0.92f, 0.99f, 1f, a * 0.7f));
        }

        // ---- 水面：涟漪（椭圆环） ----
        foreach (Ripple r in _ripples)
        {
            float k = r.Age / r.Life;
            float radius = Mathf.Lerp(2f, r.MaxRadius, k);
            Color tint = r.Tint;
            var col = new Color(tint.R, tint.G, tint.B, tint.A * (1f - k));
            DrawSetTransform(r.Center, 0, new Vector2(1f, 0.45f));
            DrawArc(Vector2.Zero, radius, 0, Mathf.Tau, 20, col, 1.2f, false);
        }
        DrawSetTransform(Vector2.Zero, 0, Vector2.One);

        // ---- 水花像素滴 ----
        foreach (SplashDrop d in _drops)
        {
            float a = Mathf.Clamp(1f - d.Age / d.Life, 0f, 1f);
            DrawRect(new Rect2(Mathf.Round(d.Pos.X), Mathf.Round(d.Pos.Y), 2f, 2f), new Color(0.88f, 0.98f, 1f, a));
        }

        // ---- 人物精灵（像素级偏移动作） ----
        DrawTextureRect(_fisherTexture, new Rect2(FisherRect.Position + CurrentFisherOffset, FisherRect.Size), false);

        // ---- 鱼跃（成功结算时从左向右跃出水面） ----
        if (_jump.Active && _fishTexture != null)
        {
            float k = Mathf.Clamp(_jump.Age / 0.75f, 0f, 1f);
            float x = Mathf.Lerp(_jump.From.X + 12f, _jump.From.X - 22f, k);
            float y = _jump.From.Y - Mathf.Sin(k * Mathf.Pi) * 26f;
            float tilt = Mathf.Cos(k * Mathf.Pi) * 0.55f;
            DrawSetTransform(new Vector2(x, y), tilt, Vector2.One);
            DrawTextureRect(_fishTexture, new Rect2(-16, -10, 32, 20), false);
            DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        }

        // ---- 飘落花瓣与落叶 ----
        foreach (Petal pt in _petals)
            DrawRect(new Rect2(Mathf.Round(pt.Pos.X), Mathf.Round(pt.Pos.Y), pt.Size, 2f), pt.Tint);

        // ---- 蝴蝶（花丛边扇翅） ----
        foreach (Butterfly b in _butterflies)
        {
            float flap = Mathf.Sin(_time * 16f + b.Phase);
            float wing = 2.2f + Mathf.Abs(flap) * 2.2f;
            Vector2 c = b.Pos;
            DrawColoredPolygon(new[] { c, c + new Vector2(-wing, -2.5f), c + new Vector2(-wing * 0.7f, 0.5f) }, b.Wing);
            DrawColoredPolygon(new[] { c, c + new Vector2(wing, -2.5f), c + new Vector2(wing * 0.7f, 0.5f) }, b.Wing);
            DrawRect(new Rect2(c.X - 0.5f, c.Y - 1.5f, 1.5f, 3.5f), new Color(0.2f, 0.16f, 0.1f, 0.9f));
        }
    }

    // ---------- 人物动作 ----------

    private Vector2I FisherOffset()
    {
        switch (_phase)
        {
            case FishingPhase.Idle:
            {
                // 待机呼吸：约 3 秒一个周期，身体偶尔下沉 1px
                int bob = Mathf.Sin(_time * 2.1f) > 0.35f ? 1 : 0;
                return new Vector2I(0, bob);
            }
            case FishingPhase.Charging:
            {
                // 后仰蓄力；力度越大抖动越明显
                int jitter = _chargePower > 0.7 && ((int)(_time * 30f) & 1) == 0 ? 1 : 0;
                return new Vector2I(1 + jitter, -1);
            }
            case FishingPhase.Casting:
            {
                // 松手瞬间前冲挥竿，再回正
                if (_castK < 0.45f)
                    return new Vector2I(-2, 1);
                return Vector2I.Zero;
            }
            case FishingPhase.Bite:
                return new Vector2I(((int)(_time * 22f) & 1) == 0 ? 1 : 0, 0); // 鱼讯紧张抖动
            case FishingPhase.Fighting:
                return new Vector2I(-1, 0); // 遛鱼前倾
            case FishingPhase.Result:
                if (_resultSuccess)
                {
                    // 成功小跳：前 0.45 秒上跳 3px
                    float k = Mathf.Clamp(_phaseTime / 0.45f, 0f, 1f);
                    return new Vector2I(0, Mathf.RoundToInt(-Mathf.Sin(k * Mathf.Pi) * 3f));
                }
                return new Vector2I(0, 1); // 失败垂头
            default:
                return Vector2I.Zero;
        }
    }

    // ---------- 初始化与生成 ----------

    private void EnsureInit()
    {
        if (_initialized)
            return;
        _initialized = true;
        _fisherTexture = GD.Load<Texture2D>("res://assets/art/fisher_sprite.png");
        _fishTexture = GD.Load<Texture2D>("res://assets/placeholder/fish_marker.svg");
        BuildWaterMask();
        SpawnAmbient();
    }

    private void BuildWaterMask()
    {
        _waterMask = new bool[SceneW * SceneH];
        Texture2D? bg = GD.Load<Texture2D>("res://assets/art/pond_scene_bg.png");
        Image? img = bg?.GetImage();
        if (img == null)
            return;
        if (img.IsCompressed())
            img.Decompress();
        if (img.GetWidth() != SceneW || img.GetHeight() != SceneH)
            return;

        for (int y = (int)WaterMinY; y <= (int)WaterMaxY; y++)
        {
            for (int x = (int)WaterMinX; x <= (int)WaterMaxX; x++)
            {
                Color c = img.GetPixel(x, y);
                // 池水是青蓝色（蓝、绿明显高于红）；草地/土路红色分量高，会被排除
                _waterMask[y * SceneW + x] = c.B > 0.42f && c.B > c.R + 0.12f && c.G > c.R + 0.10f;
            }
        }
    }

    private void SpawnAmbient()
    {
        for (int i = 0; i < 16; i++)
        {
            _sparkles.Add(new Sparkle
            {
                Pos = RandomWaterPoint(WaterMinY, WaterMaxY),
                Phase = (float)(_rng.NextDouble() * 6.28),
                Speed = 0.7f + (float)_rng.NextDouble() * 1.1f,
                Size = 3f + (float)_rng.NextDouble() * 4f,
            });
        }

        for (int i = 0; i < 6; i++)
        {
            bool leaf = i % 3 == 2;
            _petals.Add(new Petal
            {
                Pos = new Vector2(150f + (float)_rng.NextDouble() * 130f, 10f + (float)_rng.NextDouble() * 90f),
                SpeedX = -7f - (float)_rng.NextDouble() * 9f,
                SpeedY = 5f + (float)_rng.NextDouble() * 7f,
                SwayAmp = 4f + (float)_rng.NextDouble() * 6f,
                SwayFreq = 0.8f + (float)_rng.NextDouble() * 1.2f,
                Phase = (float)(_rng.NextDouble() * 6.28),
                Size = leaf ? 3f : 2f,
                Tint = leaf ? new Color(0.76f, 0.84f, 0.3f, 0.9f) : new Color(1f, 0.72f, 0.8f, 0.9f),
            });
        }

        for (int i = 0; i < 2; i++)
        {
            _fishShadows.Add(new FishShadow
            {
                X = 30f + (float)_rng.NextDouble() * 60f,
                Y = 138f + i * 30f + (float)_rng.NextDouble() * 8f,
                Speed = 6f + (float)_rng.NextDouble() * 5f,
                Phase = (float)_rng.NextDouble() * 6f,
                Size = 6f + (float)_rng.NextDouble() * 3f,
                Dir = i == 0 ? 1 : -1,
            });
        }

        _butterflies.Add(new Butterfly { Pos = new Vector2(238, 116), Anchor = new Vector2(240, 120), Phase = 0.3f, Wing = new Color(1f, 0.92f, 0.6f, 0.95f) });
        _butterflies.Add(new Butterfly { Pos = new Vector2(252, 180), Anchor = new Vector2(250, 176), Phase = 2.1f, Wing = new Color(1f, 0.78f, 0.84f, 0.95f) });
        _ambientRippleTimer = 0.8f;
    }

    private Vector2 RandomWaterPoint(float yMin, float yMax)
    {
        for (int i = 0; i < 60; i++)
        {
            int x = (int)(WaterMinX + _rng.NextDouble() * (WaterMaxX - WaterMinX));
            int y = (int)(yMin + _rng.NextDouble() * (yMax - yMin));
            if (IsWater(x, y))
                return new Vector2(x, y);
        }
        return new Vector2(60f, 160f);
    }

    private bool IsWater(int x, int y)
    {
        if (_waterMask == null || x < 0 || y < 0 || x >= SceneW || y >= SceneH)
            return false;
        return _waterMask[y * SceneW + x];
    }

    private void SpawnRipple(Vector2 at, float maxRadius, float life, float alpha)
    {
        if (_ripples.Count > 24)
            _ripples.RemoveAt(0);
        _ripples.Add(new Ripple { Center = at, Age = 0f, Life = life, MaxRadius = maxRadius, Tint = new Color(0.85f, 0.97f, 1f, alpha) });
    }

    private void SpawnSplash(Vector2 at, int count, float strength)
    {
        for (int i = 0; i < count && _drops.Count < 60; i++)
        {
            double ang = -Math.PI * (0.15 + _rng.NextDouble() * 0.7); // 朝上的扇形
            float speed = (30f + (float)_rng.NextDouble() * 46f) * strength;
            _drops.Add(new SplashDrop
            {
                Pos = at + new Vector2(((float)_rng.NextDouble() - 0.5f) * 8f, -1f),
                Vel = new Vector2((float)Math.Cos(ang) * speed * 0.8f, (float)Math.Sin(ang) * speed),
                Age = 0f,
                Life = 0.4f + (float)_rng.NextDouble() * 0.15f,
            });
        }
    }

    // ---------- 数据结构 ----------

    private struct Ripple
    {
        public Vector2 Center;
        public float Age;
        public float Life;
        public float MaxRadius;
        public Color Tint;
    }

    private struct SplashDrop
    {
        public Vector2 Pos;
        public Vector2 Vel;
        public float Age;
        public float Life;
    }

    private struct Sparkle
    {
        public Vector2 Pos;
        public float Phase;
        public float Speed;
        public float Size;
    }

    private struct Petal
    {
        public Vector2 Pos;
        public float SpeedX;
        public float SpeedY;
        public float SwayAmp;
        public float SwayFreq;
        public float Phase;
        public float Size;
        public Color Tint;
    }

    private struct FishShadow
    {
        public float X;
        public float Y;
        public float Speed;
        public float Phase;
        public float Size;
        public int Dir;
    }

    private struct Butterfly
    {
        public Vector2 Pos;
        public Vector2 Anchor;
        public float Phase;
        public Color Wing;
    }

    private struct JumpFish
    {
        public bool Active;
        public float Age;
        public Vector2 From;
    }
}
