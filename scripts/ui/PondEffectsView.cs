using System;
using System.Collections.Generic;
using FinTale.Fishing;
using Godot;

namespace FinTale.UI;

/// <summary>各钓场的水面、角色和挥竿动画，只读取玩法状态。</summary>
public partial class PondEffectsView : Control
{
    public const int SceneW = 288;
    public const int SceneH = 236;

    private static readonly Vector2 FisherPosition = new(194, 98);
    private static readonly Vector2 Hand = FisherPosition + new Vector2(3, 20);
    private const int WaistY = 25;
    private const float RodLength = 45f;
    private const float RetrieveSeconds = 0.54f;
    private const float LineInFraction = 0.72f;
    private const float WaterMinX = 17f;
    private const float WaterMaxX = 174f;
    private const float WaterMinY = 18f;
    private const float WaterMaxY = 211f;

    private readonly PondAtmosphere _atmosphere = new();
    private readonly Random _rng = new(20261221);
    private readonly List<Ripple> _ripples = new();
    private readonly List<SplashDrop> _drops = new();
    private readonly List<Sparkle> _sparkles = new();
    private readonly List<Petal> _petals = new();
    private readonly List<FishShadow> _fishShadows = new();
    private readonly List<Butterfly> _butterflies = new();

    private Texture2D? _fisherTexture;
    private bool _femaleCharacter;
    private Texture2D? _fishTexture;
    private Texture2D? _bankTexture;
    private string _sceneId = "river";
    private static readonly Vector2 BasketOpening = new(229, 132);
    private const float TossStart = LandingSeconds + 0.36f;
    private const float TossSeconds = 0.52f;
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
    private const float LandingSeconds = 0.62f;

    private Vector2 _offset;
    private float _releaseAngle;
    private const float TrailSeconds = 0.16f;
    private readonly Queue<(Vector2 Tip, float Time)> _trail = new();
    private string _rod = FishingRods.Default;
    private float _rodAngle = 30f;
    private Vector2 _castOrigin;
    private Vector2 _retrieveOrigin;
    private float _retrieveAngle;
    private float _retrieveK = 1f;
    public Vector2 RodTip { get; private set; }
    public Vector2? BobberPosition { get; private set; }

    /// <summary>鱼完成抛入鱼篓的动作后，结算面板才允许出现。</summary>
    public bool IsCatchSettlementReady => _phase == FishingPhase.Result
        && _resultSuccess && _phaseTime >= TossStart + TossSeconds;

    /// <summary>仅将光照材质挂在场景底图上。</summary>
    public void AttachLighting(TextureRect bank)
    {
        _bankTexture = bank.Texture;
        _atmosphere.Attach(bank);
    }

    /// <summary>切换时丢弃旧岸线上的粒子，重建水面分布和鱼篓遮挡。</summary>
    public void SetScene(string id, Texture2D texture)
    {
        _sceneId = id;
        _bankTexture = texture;
        _atmosphere.SetScene(id);
        _ripples.Clear();
        _drops.Clear();
        _sparkles.Clear();
        _fishShadows.Clear();
        _butterflies.Clear();
        _petals.Clear();
        _trail.Clear();
        _retrieveK = 1;
        _initialized = false;
        EnsureInit();
        QueueRedraw();
    }

    /// <summary>按当前游戏时间更新环境，收起时不模拟雨滴。</summary>
    public void UpdateWeather(float hour, bool raining, float delta)
    {
        EnsureInit();
        _atmosphere.Update(hour, raining, delta);
        QueueRedraw();
    }

    /// <summary>每帧由 MainWindow 调用：传入会话状态与浮标落点（场景局部坐标），推进并排入重绘。</summary>
    public void Sync(double delta, FishingSession s, Vector2 landAnchorLocal, Texture2D? catchIcon)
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
                case FishingPhase.Idle when _prevPhase is FishingPhase.Casting or FishingPhase.Waiting:
                    // 会话已清空落点，从上一帧的实际位置收线，空中收杆不产生水花。
                    _retrieveK = 0f;
                    _retrieveOrigin = BobberPosition ?? RodTip;
                    _retrieveAngle = _rodAngle;
                    if (_prevPhase == FishingPhase.Waiting)
                    {
                        SpawnSplash(_retrieveOrigin, 6, 0.85f);
                        SpawnRipple(_retrieveOrigin, 12f, 0.55f, 0.7f);
                    }
                    break;
                case FishingPhase.Casting:
                    _releaseAngle = RaiseAngle((float)s.LastCastPower);
                    _castOrigin = _prevPhase == FishingPhase.Charging
                        ? RodTip
                        : TipAt(Hand + new Vector2(1, -1), _releaseAngle);
                    break;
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
                        _fishTexture = catchIcon;
                        SpawnSplash(_landAnchor, 6, 0.9f);
                    }
                    else if (s.Failure == FailureReason.HookOff)
                    {
                        SpawnRipple(_landAnchor, 13f, 0.9f, 0.6f);
                    }
                    break;
            }
            _prevPhase = _phase;
        }

        // 收杆只占用画面，下一次按下可立即打断并开始蓄力。
        if (_retrieveK < 1f)
            _retrieveK = _phase == FishingPhase.Idle ? Mathf.Min(_phaseTime / RetrieveSeconds, 1f) : 1f;

        // 等鱼期间升级时，旧竿完成收杆动画后再换装。
        bool useEquipped = _phase == FishingPhase.Charging || (_phase == FishingPhase.Idle && _retrieveK >= 1f);
        _rod = useEquipped ? s.Rod : s.CastRod;
        _offset = FisherOffset();
        _rodAngle = RodAngle();
        RodTip = TipAt(Hand + _offset, _rodAngle);
        UpdateRodTrail();
        BobberPosition = GetBobberPosition((float)s.CastDistanceT, (float)s.FishPosition);

        // 安静阶段的远处小涟漪（等待/蓄力/待机时水面不静止）
        if (_phase == FishingPhase.Idle || _phase == FishingPhase.Waiting || _phase == FishingPhase.Charging)
        {
            _ambientRippleTimer -= dt;
            if (_ambientRippleTimer <= 0f)
            {
                _ambientRippleTimer = 1.6f + (float)_rng.NextDouble() * 1.6f;
                SpawnRipple(RandomWaterPoint(65f, 181f), 8f + (float)_rng.NextDouble() * 6f, 1.3f, 0.4f);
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
        else if (_phase is FishingPhase.Bite or FishingPhase.Fighting)
        {
            _bobberRippleTimer -= dt;
            if (_bobberRippleTimer <= 0f)
            {
                _bobberRippleTimer = 0.32f;
                SpawnRipple(_phase == FishingPhase.Fighting ? BobberPosition ?? _landAnchor : _landAnchor,
                    11f, 0.5f, 0.7f);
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
            if (f.X < 40f)
            {
                f.X = 40f;
                f.Dir = 1;
            }
            else if (f.X > 148f)
            {
                f.X = 148f;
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

        QueueRedraw();
    }

    /// <summary>更换场景中的垂钓角色素材。</summary>
    public void SetFemaleCharacter(bool isFemale)
    {
        _femaleCharacter = isFemale;
        if (_initialized)
            _fisherTexture = GD.Load<Texture2D>(GetFisherTexturePath());
        QueueRedraw();
    }

    private string GetFisherTexturePath() => _femaleCharacter
        ? "res://assets/art/spring/angler-female.png"
        : "res://assets/art/spring/angler.png";

    /// <summary>按水下、水面、人物和空中粒子的层次绘制。</summary>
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
                new Vector2(-f.Size * 0.6f * f.Dir, 0),
                new Vector2(-f.Size * 1.5f * f.Dir, f.Size * 0.55f),
                new Vector2(-f.Size * 1.5f * f.Dir, -f.Size * 0.55f),
            }, shadowColor);
        }
        DrawSetTransform(Vector2.Zero, 0, Vector2.One);

        // ---- 水面：波光闪烁 ----
        foreach (Sparkle sp in _sparkles)
        {
            float tw = Mathf.Sin(_time * sp.Speed + sp.Phase);
            if (tw <= 0.2f)
                continue;
            float a = Mathf.Clamp((tw - 0.2f) / 0.8f, 0f, 1f) * 0.55f * _atmosphere.Sunshine;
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

        _atmosphere.DrawNight(this, _time);
        _atmosphere.DrawRain(this, IsWater);

        // ---- 人物精灵（像素级偏移动作） ----
        DrawAngler(_fisherTexture);
        DrawRodTrail();
        RodArt.Draw(this, _rod, Hand + _offset, RodTip, _time);
        if (_phase == FishingPhase.Bite)
        {
            Vector2 signal = _landAnchor + new Vector2(-2, -34 + Mathf.Round(Mathf.Sin(_time * 12f) * 2));
            DrawRect(new Rect2(signal - Vector2.One * 2, new Vector2(8, 14)), new Color("602536"));
            DrawRect(new Rect2(signal, new Vector2(4, 10)), new Color("ffdf56"));
            DrawRect(new Rect2(signal + new Vector2(-1, 13), new Vector2(6, 6)), new Color("602536"));
            DrawRect(new Rect2(signal + new Vector2(0, 14), new Vector2(4, 4)), new Color("ffdf56"));
        }

        if (_resultSuccess && _fishTexture != null)
            DrawLanding(_fishTexture);

        if (_atmosphere.Sunshine <= 0)
            return;

        // ---- 飘落花瓣与落叶 ----
        foreach (Petal pt in _petals)
            DrawRect(new Rect2(Mathf.Round(pt.Pos.X), Mathf.Round(pt.Pos.Y), pt.Size, 2f), new Color(pt.Tint, pt.Tint.A * _atmosphere.Sunshine));

        // ---- 蝴蝶（花丛边扇翅） ----
        foreach (Butterfly b in _butterflies)
        {
            var wingColor = new Color(b.Wing, b.Wing.A * _atmosphere.Sunshine);
            float flap = Mathf.Sin(_time * 16f + b.Phase);
            float wing = 2.2f + Mathf.Abs(flap) * 2.2f;
            Vector2 c = b.Pos;
            DrawColoredPolygon(new[] { c, c + new Vector2(-wing, -2.5f), c + new Vector2(-wing * 0.7f, 0.5f) }, wingColor);
            DrawColoredPolygon(new[] { c, c + new Vector2(wing, -2.5f), c + new Vector2(wing * 0.7f, 0.5f) }, wingColor);
            DrawRect(new Rect2(c.X - 0.5f, c.Y - 1.5f, 1.5f, 3.5f), new Color(0.2f, 0.16f, 0.1f, 0.9f * _atmosphere.Sunshine));
        }
    }

    /// <summary>先收线到手，短暂停留后把鱼抛入岸边的鱼篓。</summary>
    private void DrawLanding(Texture2D fish)
    {
        if (_phaseTime >= TossStart + TossSeconds)
            return;

        float t = Mathf.Clamp(_phaseTime / LandingSeconds, 0f, 1f);
        Vector2 grip = Hand + _offset;
        Vector2 mouth = _landAnchor.Lerp(grip, t) + Vector2.Up * (4f * t * (1f - t) * 48f);
        if (t < 1f)
            DrawLine(RodTip, mouth, new Color("fffbe5ec"), 1f, true);

        // 交接时沿用鱼嘴的握持点，再绕鱼身中心翻转入篓。
        float toss = Mathf.Max(0, (_phaseTime - TossStart) / TossSeconds);
        float tilt = Mathf.Lerp(0.45f, -0.55f, t);
        Vector2 center = mouth + new Vector2(-9, 9).Rotated(tilt);
        center = center.Lerp(BasketOpening + Vector2.Down * 7, toss)
            + Vector2.Up * (4f * toss * (1f - toss) * 43f);
        float scale = 1f - 0.6f * Mathf.SmoothStep(0.55f, 1f, toss);
        DrawSetTransform(center.Round(), tilt + toss * 2.9f, Vector2.One * scale);
        DrawTextureRect(fish, new Rect2(-12, -12, 24, 24), false);
        DrawSetTransform(Vector2.Zero, 0, Vector2.One);

        // 鱼篓画在背景上，鱼落下时重绘前沿，遮住已经入篓的部分。
        if (toss > 0.7f && _bankTexture != null)
        {
            Rect2 front = new(220, 132, 19, 14);
            DrawTextureRectRegion(_bankTexture, front, front, _atmosphere.ActorTint);
        }
    }

    /// <summary>只在抛出后显示浮标。收杆时从当前位置沿弧线回到上扬的竿尖。</summary>
    private Vector2? GetBobberPosition(float distance, float fishPosition)
    {
        switch (_phase)
        {
            case FishingPhase.Casting:
                return _castOrigin.Lerp(_landAnchor, _castK)
                    + Vector2.Up * Mathf.Sin(_castK * Mathf.Pi) * (24f + distance * 16f);
            case FishingPhase.Waiting:
                return _landAnchor + Vector2.Down * Mathf.Sin(_time * 2.4f) * 1.5f;
            case FishingPhase.Bite:
                return _landAnchor + new Vector2(Mathf.Sin(_time * 26f) * 2.5f, 5f + Mathf.Sin(_time * 18f) * 1.5f);
            case FishingPhase.Fighting:
                // 把鱼的活动范围映射到落点附近，保持鱼漂在水面上。
                float pull = (fishPosition - 0.5f) * 24f;
                return _landAnchor + new Vector2(pull, 2f + Mathf.Sin(_time * 12f) * 1.5f);
            case FishingPhase.Idle when _retrieveK < LineInFraction:
                float t = _retrieveK / LineInFraction;
                float lift = Mathf.Clamp((_retrieveOrigin.Y - RodTip.Y) * 0.35f, 0f, 22f);
                return _retrieveOrigin.Lerp(RodTip + Vector2.Down * 9f, t)
                    + Vector2.Up * Mathf.Sin(t * Mathf.Pi) * lift;
            default:
                return null;
        }
    }

    /// <summary>蓄力时从肩前抬起，竿尖始终留在画面内。</summary>
    private static float RaiseAngle(float power) => 43f + power * 31f;

    /// <summary>握把是旋转中心，竿尖同时供绘制鱼竿与连接鱼线使用。</summary>
    private static Vector2 TipAt(Vector2 grip, float degrees)
    {
        return (grip + Vector2.Left.Rotated(Mathf.DegToRad(degrees)) * RodLength).Round();
    }

    /// <summary>收杆时先向上提，等浮标收回再放下，抛竿时先下压再回弹。</summary>
    private float RodAngle() => _phase switch
    {
        FishingPhase.Idle when _retrieveK < 0.55f =>
            Mathf.Lerp(_retrieveAngle, 76f, Mathf.SmoothStep(0f, 0.55f, _retrieveK)),
        FishingPhase.Idle when _retrieveK < 1f =>
            Mathf.Lerp(76f, 30f, Mathf.SmoothStep(LineInFraction, 1f, _retrieveK)),
        FishingPhase.Charging => RaiseAngle((float)_chargePower),
        FishingPhase.Casting when _castK < 0.4f => Mathf.Lerp(_releaseAngle, 12f, _castK / 0.4f),
        FishingPhase.Casting => Mathf.Lerp(12f, 30f, (_castK - 0.4f) / 0.6f),
        FishingPhase.Bite => 26f + Mathf.Sin(_time * 18f) * 3f,
        FishingPhase.Fighting => 47f + Mathf.Sin(_time * 6f) * 4f,
        FishingPhase.Result when _resultSuccess =>
            47f + 27f * Mathf.Sin(Mathf.Pi * Mathf.Clamp(_phaseTime / LandingSeconds, 0f, 1f)),
        _ => 30f,
    };

    /// <summary>腰部重叠一行，呼吸和挥竿时只动上身，起鱼小跳时双脚才离地。</summary>
    private void DrawAngler(Texture2D sprite)
    {
        Vector2 size = sprite.GetSize();
        Vector2 feet = FisherPosition + new Vector2(11, size.Y - 1);
        DrawRect(new Rect2(feet - new Vector2(9, 1), new Vector2(18, 3)), new Color("a4502b99"));
        DrawRect(new Rect2(feet - new Vector2(7, 0), new Vector2(14, 2)), new Color("803a2399"));

        Vector2 legs = new(0, WaistY);
        Vector2 jump = _phase == FishingPhase.Result && _resultSuccess ? _offset : Vector2.Zero;
        Vector2 upper = new(size.X, WaistY + 1);
        DrawTextureRectRegion(sprite, new Rect2(FisherPosition + legs + jump, size - legs),
            new Rect2(legs, size - legs), _atmosphere.ActorTint);
        DrawTextureRectRegion(sprite, new Rect2(FisherPosition + _offset, upper),
            new Rect2(Vector2.Zero, upper), _atmosphere.ActorTint);
    }

    /// <summary>只记录挥竿的短时轨迹，按时间淘汰，避免不同刷新率下残影长短不一。</summary>
    private void UpdateRodTrail()
    {
        if (_rod != FishingRods.Iridium)
        {
            _trail.Clear();
            return;
        }
        while (_trail.TryPeek(out var first) && _time - first.Time >= TrailSeconds)
            _trail.Dequeue();
        if (_phase is FishingPhase.Casting or FishingPhase.Charging or FishingPhase.Result || _retrieveK < 1)
            _trail.Enqueue((RodTip, _time));
    }

    /// <summary>在真实竿尖后方画渐隐紫光，静止和轻微呼吸时不留亮斑。</summary>
    private void DrawRodTrail()
    {
        if (!_trail.TryPeek(out var last))
            return;
        foreach (var point in _trail)
        {
            if (point.Tip.DistanceSquaredTo(last.Tip) < 4)
                continue;
            float alpha = 1 - (_time - point.Time) / TrailSeconds;
            DrawLine(last.Tip, point.Tip, new Color(0.75f, 0.42f, 1, alpha * 0.8f), 2);
            last = point;
        }
    }

    /// <summary>动作使用整数像素，避免小尺寸精灵产生采样抖动。</summary>
    private Vector2I FisherOffset()
    {
        switch (_phase)
        {
            case FishingPhase.Idle when _retrieveK < 1f:
            {
                // 向后收肩带动握柄，双脚仍固定在岸边。
                float pull = Mathf.Sin(_retrieveK * Mathf.Pi);
                return new Vector2I(Mathf.RoundToInt(3f * pull), -Mathf.RoundToInt(pull));
            }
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

    /// <summary>首次绘制前加载精灵。</summary>
    private void EnsureInit()
    {
        if (_initialized)
            return;
        _initialized = true;
        _fisherTexture = GD.Load<Texture2D>(GetFisherTexturePath());

        BuildWaterMask();
        SpawnAmbient();
    }

    /// <summary>缓存青蓝色水面，避开睡莲和岸边。</summary>
    private void BuildWaterMask()
    {
        _waterMask = new bool[SceneW * SceneH];
        Image? img = _bankTexture?.GetImage();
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
                // 地下河的深色水面与岩壁接近，避开洞顶、浅滩和水晶。
                _waterMask[y * SceneW + x] = _sceneId switch
                {
                    "underground" => y > 58 && y < 182 && c.B > c.R + 0.13f && c.G > c.R,
                    "ocean" => c.B > c.R + 0.3f && c.G > c.R + 0.18f,
                    _ => c.B > 0.55f && c.B > c.R + 0.24f && c.B > c.G + 0.08f,
                };
            }
        }
    }

    /// <summary>在水面和花木旁分布常驻动效。</summary>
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

        for (int i = 0; _sceneId == "river" && i < 6; i++)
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
                X = 40f + (float)_rng.NextDouble() * 60f,
                Y = 118f + i * 34f + (float)_rng.NextDouble() * 8f,
                Speed = 6f + (float)_rng.NextDouble() * 5f,
                Phase = (float)_rng.NextDouble() * 6f,
                Size = 6f + (float)_rng.NextDouble() * 3f,
                Dir = i == 0 ? 1 : -1,
            });
        }

        _ambientRippleTimer = 0.8f;
        if (_sceneId != "river")
            return;
        _butterflies.Add(new Butterfly { Pos = new Vector2(256, 102), Anchor = new Vector2(256, 102), Phase = 0.3f, Wing = new Color(1f, 0.92f, 0.6f, 0.95f) });
        _butterflies.Add(new Butterfly { Pos = new Vector2(220, 202), Anchor = new Vector2(220, 202), Phase = 2.1f, Wing = new Color(1f, 0.78f, 0.84f, 0.95f) });
    }

    /// <summary>限制采样次数，换图后仍能回退到池心。</summary>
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

    /// <summary>拒绝越界的采样点。</summary>
    private bool IsWater(int x, int y)
    {
        if (_waterMask == null || x < 0 || y < 0 || x >= SceneW || y >= SceneH)
            return false;
        return _waterMask[y * SceneW + x];
    }

    /// <summary>限制同时存在的波纹数。</summary>
    private void SpawnRipple(Vector2 at, float maxRadius, float life, float alpha)
    {
        if (_ripples.Count > 24)
            _ripples.RemoveAt(0);
        _ripples.Add(new Ripple { Center = at, Age = 0f, Life = life, MaxRadius = maxRadius, Tint = new Color(0.85f, 0.97f, 1f, alpha) });
    }

    /// <summary>按入水力度分散水滴。</summary>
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
}
