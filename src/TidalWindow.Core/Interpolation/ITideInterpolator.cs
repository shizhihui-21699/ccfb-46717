namespace TidalWindow.Core.Interpolation;

/// <summary>
/// 一元插值器，自变量为相对锚点的小时数。实现必须满足：
/// 只在 [XMin, XMax] 节点覆盖范围内求值，绝不外推（潮位预报外推没有安全意义）。
/// </summary>
public interface ITideInterpolator
{
    double XMin { get; }

    double XMax { get; }

    /// <summary>求 x 处的潮高（米），x 超出覆盖范围抛 <see cref="ArgumentOutOfRangeException"/>。</summary>
    double Evaluate(double x);

    /// <summary>
    /// 求潮高曲线与 <paramref name="level"/> 的所有交点横坐标（升序）。
    /// 交点是“潮高 ≥ level”连续时段的边界；相切点按一个交点处理。
    /// </summary>
    IReadOnlyList<double> FindThresholdCrossings(double level);
}
