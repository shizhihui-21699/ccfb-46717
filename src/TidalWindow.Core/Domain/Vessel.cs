namespace TidalWindow.Core.Domain;

/// <summary>
/// 船舶静态参数。
/// </summary>
/// <param name="Name">船名。</param>
/// <param name="Type">船型。</param>
/// <param name="StaticDraftM">静态吃水（米，淡水密度修正由调用方在传入前完成）。</param>
/// <param name="BlockCoefficient">方形系数 Cb，Barrass 下坐公式使用，典型散货船 0.80~0.88。</param>
/// <param name="LengthM">船长（米），保留给后续经验公式使用。</param>
/// <param name="BreadthM">船宽（米）。</param>
public sealed record Vessel(
    string Name,
    VesselType Type,
    double StaticDraftM,
    double BlockCoefficient,
    double LengthM,
    double BreadthM);
