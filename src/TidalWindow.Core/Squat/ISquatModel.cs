namespace TidalWindow.Core.Squat;

/// <summary>
/// 船体下坐量（squat）计算模型。实现类应保证纯函数、线程安全。
/// 输入航速单位为节（knot），输出下坐量单位为米。
/// </summary>
public interface ISquatModel
{
    /// <summary>模型名称，写入结果便于追溯采用了哪种算法。</summary>
    string Name { get; }

    /// <summary>
    /// 计算给定航速下的船体下坐量。
    /// </summary>
    /// <param name="speedKnots">对地航速（节）。</param>
    /// <param name="vessel">船舶参数。</param>
    double CalculateSquatM(double speedKnots, Domain.Vessel vessel);
}
