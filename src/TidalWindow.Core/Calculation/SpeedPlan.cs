namespace TidalWindow.Core.Calculation;

/// <summary>
/// 航速方案。
/// </summary>
public abstract record SpeedPlan
{
    /// <summary>固定航速（节）：全程一个速度，直接算窗口。</summary>
    public sealed record Fixed(double SpeedKnots) : SpeedPlan;

    /// <summary>
    /// 在 [MinSpeedKnots, MaxSpeedKnots] 之间搜索最优航速（节）。
    /// 网格初筛后在最优点附近做局部细化；<see cref="GridSteps"/> 为初筛格点数。
    /// </summary>
    public sealed record Search(
        double MinSpeedKnots,
        double MaxSpeedKnots,
        int GridSteps = 12,
        int RefinementPasses = 2) : SpeedPlan
    {
        public double GridStep => (MaxSpeedKnots - MinSpeedKnots) / GridSteps;
    }
}
