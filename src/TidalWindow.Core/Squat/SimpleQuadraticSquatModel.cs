using TidalWindow.Core.Domain;

namespace TidalWindow.Core.Squat;

/// <summary>
/// 简化经验下坐模型：<c>squat = Coefficient × V²</c>（V 单位节，结果米）。
/// 适用于站里已有本港实测标定系数、不需要 Barrass 全套参数的场景，
/// 也可用于与 Barrass 结果做交叉校核。
/// </summary>
public sealed class SimpleQuadraticSquatModel : ISquatModel
{
    public SimpleQuadraticSquatModel(double coefficient)
    {
        if (coefficient <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(coefficient), "下坐系数必须为正数。");
        }

        Coefficient = coefficient;
    }

    public string Name => $"SimpleKV2(k={Coefficient:0.####})";

    /// <summary>下坐系数（米/节²）。</summary>
    public double Coefficient { get; }

    public double CalculateSquatM(double speedKnots, Vessel vessel) =>
        speedKnots <= 0 ? 0d : Coefficient * speedKnots * speedKnots;
}
