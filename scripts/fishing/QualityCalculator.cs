using System;

namespace FinTale.Fishing;

/// <summary>
/// 品质与售价计算（纯 C#）：先按鱼竿概率表抽基础品质，完美遛鱼再升一档（最高铱星），
/// 直收/固定普通类不参与升级。品质点数 0–99；概率按累计区间判定，四个上限来自配置草案。
/// </summary>
public static class QualityCalculator
{
    /// <summary>按鱼竿概率表抽取基础品质（0 普通、1 银星、2 金星、3 铱星）。</summary>
    public static int RollRank(string rod, int roll)
    {
        if (!FishingRules.QualityPercent.TryGetValue(rod, out int[]? percent))
            throw new ArgumentException($"未知鱼竿：{rod}", nameof(rod));
        if (roll < 0 || roll >= 100)
            throw new ArgumentOutOfRangeException(nameof(roll), roll, "随机点数必须在 0–99 范围内");

        int cumulative = 0;
        for (int rank = 0; rank < percent.Length; rank++)
        {
            cumulative += percent[rank];
            if (roll < cumulative)
                return rank;
        }
        // 配置表的四档之和为 100，循环必然命中；留作防御。
        throw new InvalidOperationException($"鱼竿 {rod} 的品质概率总和不足 100");
    }

    /// <summary>最终品质：普通品质规则固定 0；随竿规则按鱼竿抽基础品质，完美遛鱼升一档（铱星封顶）。</summary>
    public static int FinalRank(string qualityRule, string rod, int roll, bool perfect)
    {
        if (qualityRule == QualityRules.NormalOnly)
            return 0;
        if (qualityRule != QualityRules.Rod)
            throw new ArgumentException($"未知品质规则：{qualityRule}", nameof(qualityRule));

        int rank = RollRank(rod, roll);
        return perfect ? Math.Min(FishingRules.QualityOrder.Length - 1, rank + FishingRules.PerfectRankBonus) : rank;
    }

    public static int FinalRank(FishSpecies fish, string rod, int roll, bool perfect) =>
        FinalRank(fish.QualityRule, rod, roll, perfect);

    public static string QualityName(int rank)
    {
        if (rank < 0 || rank >= FishingRules.QualityNames.Length)
            throw new ArgumentOutOfRangeException(nameof(rank), rank, "品质等级超出 0–3");
        return FishingRules.QualityNames[rank];
    }

    /// <summary>按最终品质读取该鱼种对应售价；固定普通品质只取普通价。</summary>
    public static int PriceFor(FishSpecies fish, int rank) =>
        PriceFor(fish.QualityRule, fish.Price.Normal, fish.Price.Silver, fish.Price.Gold, fish.Price.Iridium, rank);

    /// <summary>按品质规则与四档价格取最终售价；固定普通品质始终取普通价。</summary>
    public static int PriceFor(string qualityRule, int normal, int silver, int gold, int iridium, int rank)
    {
        if (rank < 0 || rank >= FishingRules.QualityOrder.Length)
            throw new ArgumentOutOfRangeException(nameof(rank), rank, "品质等级超出 0–3");
        if (qualityRule == QualityRules.NormalOnly)
            return normal;
        if (qualityRule != QualityRules.Rod)
            throw new ArgumentException($"未知品质规则：{qualityRule}", nameof(qualityRule));
        return rank switch
        {
            <= 0 => normal,
            1 => silver,
            2 => gold,
            _ => iridium,
        };
    }

    /// <summary>一次得到品质名称与对应售价，供成功结算使用。</summary>
    public static (string Quality, int Price) Resolve(FishSpecies fish, string rod, int roll, bool perfect)
    {
        int rank = FinalRank(fish, rod, roll, perfect);
        return (QualityName(rank), PriceFor(fish, rank));
    }

    /// <summary>由钓鱼核心配置直接生成最终品质与售价（不依赖落点距离或 MAX）。</summary>
    public static (string Quality, int Price) Resolve(FishConfig fish, string rod, int roll, bool perfect)
    {
        int rank = FinalRank(fish.QualityRule, rod, roll, perfect);
        return (QualityName(rank),
            PriceFor(fish.QualityRule, fish.BasePrice, fish.SilverPrice, fish.GoldPrice, fish.IridiumPrice, rank));
    }
}
