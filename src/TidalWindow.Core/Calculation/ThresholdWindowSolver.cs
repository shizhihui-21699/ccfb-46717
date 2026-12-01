using TidalWindow.Core.Interpolation;

namespace TidalWindow.Core.Calculation;

/// <summary>
/// 由插值后的潮位曲线求“潮高 ≥ 要求潮高”的连续时段（相对序列锚点的小时数轴）。
/// 不做任何外推：时段一律裁在潮位序列覆盖范围之内。
/// </summary>
public static class ThresholdWindowSolver
{
    public static List<Interval> Solve(ITideInterpolator tide, double requiredHeight)
    {
        var crossings = tide.FindThresholdCrossings(requiredHeight);
        var xMin = tide.XMin;
        var xMax = tide.XMax;
        var intervals = new List<Interval>();

        // 起点：覆盖边界处是否已满足
        var start = tide.Evaluate(xMin) >= requiredHeight ? xMin : double.NaN;

        foreach (var x in crossings)
        {
            if (double.IsNaN(start))
            {
                // 穿越进入满足区
                start = x;
            }
            else
            {
                // 穿越离开满足区
                intervals.Add(new Interval(start, x));
                start = double.NaN;
            }
        }

        if (!double.IsNaN(start))
        {
            // 覆盖末端仍处于满足区，封到覆盖边界
            intervals.Add(new Interval(start, xMax));
        }

        return intervals;
    }
}
