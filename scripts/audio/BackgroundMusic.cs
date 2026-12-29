using System.Collections.Generic;
using System.IO;
using Godot;

namespace FinTale.Audio;

/// <summary>各钓场独立保留播放位置，缺专属配乐时优先用主题曲，主题曲也缺时播放任一已加载曲目。</summary>
public partial class BackgroundMusic : Node
{
    private const float NormalVolume = .14f;
    private readonly Dictionary<string, AudioStreamPlayer> _tracks = new();
    private bool _playing;

    public bool Available => _tracks.Count > 0;

    /// <summary>优先使用玩家放在发行版旁边的同名曲目，再找项目自带资源。</summary>
    public void LoadTracks(string folder)
    {
        foreach (string key in new[] { "theme", "river", "ocean", "underground" })
        {
            AudioStream? stream = FindTrack(folder, key);
            if (stream == null)
                continue;
            switch (stream)
            {
                case AudioStreamOggVorbis ogg:
                    ogg.Loop = true;
                    break;
                case AudioStreamMP3 mp3:
                    mp3.Loop = true;
                    break;
                case AudioStreamWav wav:
                    wav.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
                    wav.LoopEnd = Mathf.RoundToInt(wav.GetLength() * wav.MixRate);
                    break;
            }
            var player = new AudioStreamPlayer { Name = key, Stream = stream, VolumeDb = -80 };
            AddChild(player);
            _tracks.Add(key, player);
        }
    }

    /// <summary>只读取约定的文件名，发行版外置音乐无需 Godot 导入。</summary>
    private static AudioStream? FindTrack(string folder, string key)
    {
        string[] formats = { "ogg", "mp3", "wav" };
        foreach (string ext in formats)
        {
            string path = Path.Combine(folder, $"{key}.{ext}");
            if (!File.Exists(path))
                continue;
            AudioStream? stream = ext switch
            {
                "ogg" => AudioStreamOggVorbis.LoadFromFile(path),
                "mp3" => AudioStreamMP3.LoadFromFile(path),
                _ => AudioStreamWav.LoadFromFile(path)
            };
            if (stream != null && stream.GetLength() > 0)
                return stream;
            GD.PushWarning($"跳过无法播放的配乐：{path}");
        }
        foreach (string ext in formats)
        {
            string path = $"res://assets/music/{key}.{ext}";
            if (ResourceLoader.Exists(path) && GD.Load<AudioStream>(path) is { } track && track.GetLength() > 0)
                return track;
        }
        return null;
    }

    /// <summary>切到静音或仅鱼讯时立即暂停，不让切换前的音乐继续响。</summary>
    public void PauseAll()
    {
        foreach (var player in _tracks.Values)
            if (player.Playing)
                player.StreamPaused = true;
        _playing = false;
    }

    /// <summary>换场时交叉淡化。鱼讯优先，收起时淡出并暂停，避免频繁展开总听到前奏。</summary>
    public void Sync(float delta, string scene, bool expanded, bool panel, bool alert)
    {
        if (!Available || (!expanded && !_playing))
            return;
        string? selected = MusicTracks.SelectKey(_tracks.Keys, scene);
        if (selected == null)
            return;
        float level = NormalVolume * (alert ? .25f : panel ? .55f : 1f);
        _playing = false;
        foreach (var (key, player) in _tracks)
        {
            bool active = expanded && key == selected;
            bool running = player.Playing && !player.StreamPaused;
            if (!active && !running)
                continue;
            if (!running)
            {
                player.VolumeDb = -80;
                if (player.StreamPaused)
                    player.StreamPaused = false;
                else
                    player.Play();
            }

            float duration = !expanded ? .35f : alert ? .12f : 1.6f;
            float volume = Mathf.MoveToward(player.VolumeLinear, active ? level : 0, NormalVolume * delta / duration);
            if (volume <= 0)
            {
                player.StreamPaused = true;
                continue;
            }
            player.VolumeLinear = volume;
            _playing = true;
        }
    }
}
