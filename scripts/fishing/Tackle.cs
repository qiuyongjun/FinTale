using System;
using System.Collections.Generic;

namespace FinTale.Fishing;

public sealed record FloatTier(string Name, string Asset, int Cost, double Fraction);

public static class Tackle
{
    public const string Universal = "universal";
    public const int Pack = 10;
    public const int MaxStock = 999;
    public static readonly IReadOnlyList<FloatTier> Floats = new FloatTier[]
    {
        new("普通漂", "float", 0, 0),
        new("轻羽漂", "float-feather", 4500, 0.25),
        new("锦鲤漂", "float-koi", 9000, 0.58),
        new("星辉漂", "float-star", 15000, 1)
    };
    private static readonly double MaxRodFactor = 1 + FishingRods.Find(FishingRods.Iridium)!.BarBonusPercent / 100.0;

    /// <summary>浮漂只补足铱竿距离上限的差额，保留各档鱼竿之间的差距。</summary>
    public static double HalfHeight(FishingRods.Tier rod, int level)
    {
        const double basis = FishingRules.BarHalfHeight;
        const double limit = 1.0 / 6;
        double gap = Math.Max(0, limit - basis * MaxRodFactor);
        int floatIndex = Math.Clamp(level, 0, Floats.Count - 1);
        return Math.Min(limit, basis * (1 + rod.BarBonusPercent / 100.0) + gap * Floats[floatIndex].Fraction);
    }

    /// <summary>专用饵以目标鱼 ID 区分，随高难鱼清单更新。</summary>
    public static bool Supports(FishSpecies fish) =>
        !fish.IsDirect && fish.Profile is FishProfiles.Expert or FishProfiles.Master;

    /// <summary>按整包定价。</summary>
    public static int Price(string bait) => bait == Universal ? 150 : 600;
}
