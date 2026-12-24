using System;

namespace FinTale.Fishing;

/// <summary>松手抽鱼请求：记录锁定后的原始力度与据此判定的力度分区。</summary>
public readonly record struct CastDrawRequest(double RawPower, FishZone Zone)
{
    public static CastDrawRequest ForPower(double rawPower)
    {
        double clamped = Math.Clamp(rawPower, 0, 1);
        return new CastDrawRequest(clamped, CastZones.ZoneFor(clamped));
    }
}

/// <summary>
/// 抽鱼结果：成功返回本竿鱼种配置；失败给出提示与是否属于配置错误。
/// UsedGuarantee 表示本竿触发了保底（只从可钓的未收集鱼中抽取）；
/// GuaranteeHint 表示保底机会已就绪但当前没有可钓新鱼时的下一可钓条件。
/// </summary>
public sealed record FishDrawResult(
    FishConfig? Fish,
    string? Error,
    bool IsConfigError,
    bool UsedGuarantee = false,
    string? GuaranteeHint = null,
    string BaitUsed = "")
{
    public bool Success => Fish != null;

    public static FishDrawResult Ok(FishConfig fish, bool usedGuarantee = false, string? guaranteeHint = null) =>
        new(fish, null, false, usedGuarantee, guaranteeHint);

    public static FishDrawResult Fail(string error, bool isConfigError = false) => new(null, error, isConfigError);
}
