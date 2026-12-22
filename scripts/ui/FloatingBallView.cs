using FinTale.Fishing;
using Godot;

namespace FinTale.UI;

/// <summary>悬浮球状态。图案会把等鱼、鱼讯、遛鱼和结算分别表现出来。</summary>
public enum BallState
{
    Idle,
    Waiting,
    Bite,
    Fighting,
    Caught,
    Escaped,
}

/// <summary>48 像素春溪塘像素悬浮球，使用 8 帧状态图集并保持桌面窗口的交互边界。</summary>
public partial class FloatingBallView : Control
{
    public const int SizePx = 48;
    private const int FrameCount = 8;
    private const int FrameMs = 100;

    private Texture2D? _atlas;
    private Texture2D? _catchTexture;
    private BallState _state = BallState.Idle;
    private bool _isFemale;
    private double _time;
    private int _frame;

    public BallState State => _state;

    /// <summary>日志与人工验收用的状态名称。</summary>
    public static string Describe(BallState state) => state switch
    {
        BallState.Waiting => "等鱼",
        BallState.Bite => "鱼咬钩",
        BallState.Fighting => "遛鱼",
        BallState.Caught => "钓到鱼",
        BallState.Escaped => "鱼跑了",
        _ => "待机",
    };

    public override void _Ready()
    {
        TextureFilter = TextureFilterEnum.Nearest;
        LoadAtlas();
        QueueRedraw();
    }

    /// <summary>切换悬浮球图集中显示的角色。</summary>
    public void SetFemaleCharacter(bool isFemale)
    {
        if (_isFemale == isFemale)
            return;
        _isFemale = isFemale;
        if (IsNodeReady())
            LoadAtlas();
        QueueRedraw();
    }

    /// <summary>按当前角色加载悬浮球图集。</summary>
    private void LoadAtlas()
    {
        string path = _isFemale
            ? "res://assets/art/spring/floating-ball-female.png"
            : "res://assets/art/spring/floating-ball.png";
        _atlas = GD.Load<Texture2D>(path);
    }

    /// <summary>每帧读取会话状态，结算时保留渔获图，避免悬浮球只显示抽象颜色。</summary>
    public void Sync(double delta, FishingSession session)
    {
        _time += delta;
        BallState state = session.Phase switch
        {
            FishingPhase.Bite => BallState.Bite,
            FishingPhase.Fighting => BallState.Fighting,
            FishingPhase.Result when session.IsSuccess => BallState.Caught,
            FishingPhase.Result => BallState.Escaped,
            FishingPhase.Casting or FishingPhase.Waiting => BallState.Waiting,
            _ => BallState.Idle,
        };
        if (state != _state)
        {
            _state = state;
            _time = 0;
            _frame = 0;
        }

        if (state == BallState.Caught && session.Catch is { } fish)
            _catchTexture ??= GD.Load<Texture2D>(fish.SpritePath);
        else if (state != BallState.Caught)
            _catchTexture = null;

        _frame = (int)(_time * 1000 / FrameMs) % FrameCount;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_atlas == null)
            return;

        var source = new Rect2(_frame * SizePx, (int)_state * SizePx, SizePx, SizePx);
        DrawTextureRectRegion(_atlas, new Rect2(Vector2.Zero, SizePx * Vector2.One), source);

        // 结算时叠加本轮真实鱼种，保持图标和主界面渔获一致。
        if (_state == BallState.Caught && _catchTexture != null)
        {
            DrawTextureRect(_catchTexture, new Rect2(9, 14, 30, 19), false,
                new Color(1, 1, 1, 0.98f));
            DrawRect(new Rect2(8, 34, 32, 2), new Color("fff1bc"));
        }
    }
}
