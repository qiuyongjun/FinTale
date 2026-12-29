using System;
using System.Collections.Generic;

namespace FinTale.Audio;

/// <summary>配乐选曲：本钓场专属曲 → 主题曲 → 任一已有曲目，保证有曲目时不因缺文件而全场静音。</summary>
public static class MusicTracks
{
    private static readonly string[] FallbackOrder = { "river", "ocean", "underground" };

    public static string? SelectKey(IEnumerable<string> availableKeys, string scene)
    {
        var keys = new HashSet<string>(availableKeys, StringComparer.Ordinal);
        if (keys.Count == 0)
            return null;
        if (keys.Contains(scene))
            return scene;
        if (keys.Contains("theme"))
            return "theme";
        foreach (string key in FallbackOrder)
            if (keys.Contains(key))
                return key;
        var sorted = new List<string>(keys);
        sorted.Sort(StringComparer.Ordinal);
        return sorted[0];
    }
}
