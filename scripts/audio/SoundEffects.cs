using System;
using System.Collections.Generic;
using Godot;

namespace FinTale.Audio;

/// <summary>短音效各自复用一个播放器，同一种音效快速连点时不会堆叠。</summary>
public partial class SoundEffects : Node
{
    private readonly Dictionary<SoundCue, AudioStreamPlayer> _players = new();
    private readonly Dictionary<string, AudioStreamPlayer> _ambience = new();
    private bool _ambientPlaying;
    public SoundMode Mode { get; private set; }

    /// <summary>启动时预载，避免第一次咬钩时读盘。</summary>
    public override void _Ready()
    {
        foreach (SoundCue cue in Enum.GetValues<SoundCue>())
        {
            if (LoadPlayer(cue.ToString().ToLowerInvariant(), Gain(cue)) is { } player)
                _players.Add(cue, player);
        }
        foreach (string name in new[] { "river", "ocean", "underground", "rain" })
        {
            if (LoadPlayer(name, -80) is { } player && player.Stream is AudioStreamWav wav)
            {
                wav.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
                wav.LoopEnd = Mathf.RoundToInt(wav.GetLength() * wav.MixRate);
                _ambience.Add(name, player);
            }
        }
    }

    /// <summary>单个素材缺失时保留其他声音和全部玩法。</summary>
    private AudioStreamPlayer? LoadPlayer(string name, float db)
    {
        string path = $"res://assets/audio/{name}.wav";
        if (!ResourceLoader.Exists(path) || GD.Load<AudioStreamWav>(path) is not { } stream)
        {
            GD.PushWarning($"音效未导入，跳过 {path}");
            return null;
        }
        var player = new AudioStreamPlayer { Name = name, Stream = stream, VolumeDb = db };
        AddChild(player);
        return player;
    }

    /// <summary>鱼讯最清晰，高频操作和菜单轻一些。</summary>
    private static float Gain(SoundCue cue) => cue switch
    {
        SoundCue.Bite => -5,
        SoundCue.Warning or SoundCue.Discovery => -8,
        SoundCue.Open or SoundCue.Close or SoundCue.Charge or SoundCue.Reel => -15,
        _ => -11
    };

    /// <summary>切换模式时立即停掉不再允许的尾音。</summary>
    public void SetMode(SoundMode mode)
    {
        Mode = mode;
        foreach (var (cue, player) in _players)
            if (!FishingCues.CanPlay(mode, cue, true))
                player.Stop();
        if (mode == SoundMode.All)
            return;
        foreach (var player in _ambience.Values)
            player.Stop();
        _ambientPlaying = false;
    }

    /// <summary>换场交叉淡化，面板打开时压低环境声，收起后停止混音。</summary>
    public void SyncAmbience(float delta, string scene, bool rain, bool expanded, bool panel)
    {
        if (Mode != SoundMode.All || (!expanded && !_ambientPlaying))
            return;

        _ambientPlaying = false;
        foreach (var (name, player) in _ambience)
        {
            bool active = expanded && (name == scene || (name == "rain" && rain && scene != "underground"));
            if (!active && !player.Playing)
                continue;
            float level = name switch
            {
                "rain" => .056f,
                "river" => .072f,
                _ => .105f
            };
            float target = active ? level * (panel ? .45f : 1f) : 0;
            if (!player.Playing)
            {
                player.VolumeDb = -80;
                player.Play();
            }
            float volume = Mathf.MoveToward(player.VolumeLinear, target, delta * (expanded ? .14f : .36f));
            if (volume <= 0)
                player.Stop();
            else
            {
                player.VolumeLinear = volume;
                _ambientPlaying = true;
            }
        }
    }

    /// <summary>抛竿力度改变挥竿和水花的音高，不消耗游戏随机数。</summary>
    public void Play(SoundCue cue, bool expanded = true, float power = 0.5f)
    {
        if (!FishingCues.CanPlay(Mode, cue, expanded) || !_players.TryGetValue(cue, out var player))
            return;
        player.PitchScale = cue switch
        {
            SoundCue.Cast => Mathf.Lerp(0.87f, 1.13f, power),
            SoundCue.Splash => Mathf.Lerp(1.13f, 0.87f, power),
            _ => 1f
        };
        player.Play();
    }
}
