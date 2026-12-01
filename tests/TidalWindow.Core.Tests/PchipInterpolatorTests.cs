using TidalWindow.Core.Interpolation;
using Xunit;

namespace TidalWindow.Core.Tests;

public class PchipInterpolatorTests
{
    private static readonly DateTimeOffset Anchor =
        new(2026, 12, 2, 0, 0, 0, TimeSpan.FromHours(8));

    private static PchipInterpolator Build(double[] xs, double[] ys) => new(xs, ys);

    [Fact]
    public void Evaluate_AtNodes_ReturnsNodeValues()
    {
        var xs = new double[] { 0, 1, 2, 3, 4 };
        var ys = new double[] { 1, 3, 2, 4, 1 };
        var pchip = Build(xs, ys);

        for (var i = 0; i < xs.Length; i++)
        {
            Assert.Equal(ys[i], pchip.Evaluate(xs[i]), 12);
        }
    }

    [Fact]
    public void Evaluate_OnMonotoneData_NeverOvershootsNodeEnvelope()
    {
        // 单调递增数据：PCHIP 必须保持单调，任何内插点不得越过两端节点值
        var xs = new double[] { 0, 1, 2, 3, 4, 5 };
        var ys = new double[] { 0, 0.5, 1.4, 2.6, 3.5, 4.0 };
        var pchip = Build(xs, ys);

        for (var x = 0.05; x < 5.0; x += 0.05)
        {
            var y = pchip.Evaluate(x);
            Assert.InRange(y, 0d, 4.0d);
        }
    }

    [Fact]
    public void Evaluate_AtTidePeak_DoesNotExceedMeasuredPeak()
    {
        // 模拟一段涨潮-平潮-落潮：普通三次样条会在峰值附近过冲，PCHIP 不允许
        var xs = new double[] { 0, 1, 2, 3, 4, 5, 6 };
        var ys = new double[] { 1.0, 2.2, 3.3, 3.8, 3.3, 2.2, 1.0 };
        var pchip = Build(xs, ys);

        var max = double.NegativeInfinity;
        for (var x = 0.0; x <= 6.0; x += 0.01)
        {
            max = Math.Max(max, pchip.Evaluate(x));
        }

        Assert.True(max <= 3.8 + 1e-9,
            $"PCHIP 在潮峰处过冲：插值最大值 {max:F4} m 超过实测峰值 3.8 m");
    }

    [Fact]
    public void Evaluate_OutsideCoverage_ThrowsNoExtrapolation()
    {
        var pchip = Build(new double[] { 0, 1, 2 }, new double[] { 0, 1, 0 });
        Assert.Throws<ArgumentOutOfRangeException>(() => pchip.Evaluate(-0.1));
        Assert.Throws<ArgumentOutOfRangeException>(() => pchip.Evaluate(2.1));
    }

    [Fact]
    public void FindThresholdCrossings_SineLikeShape_FindsTwoCrossingsPerCycle()
    {
        // 用对称潮形验证求根：level=2.0 与曲线有两个交点
        var xs = new double[] { 0, 1, 2, 3, 4 };
        var ys = new double[] { 1, 2.5, 3.5, 2.5, 1 };
        var pchip = Build(xs, ys);

        var crossings = pchip.FindThresholdCrossings(2.0);
        Assert.Equal(2, crossings.Count);
        Assert.All(crossings, x => Assert.InRange(x, 0d, 4d));

        // 交点处回代，潮高应等于阈值
        Assert.All(crossings, x => Assert.Equal(2.0, pchip.Evaluate(x), 6));
    }

    [Fact]
    public void FindThresholdCrossings_LevelAbovePeak_ReturnsEmpty()
    {
        var pchip = Build(new double[] { 0, 1, 2, 3 }, new double[] { 1, 3, 3, 1 });
        Assert.Empty(pchip.FindThresholdCrossings(4.0));
    }

    [Fact]
    public void FindThresholdCrossings_TangentAtPeak_ReturnsSinglePoint()
    {
        // 阈值恰好等于潮峰：应只返回一个相切点而不是炸出重复根
        var xs = new double[] { 0, 1, 2, 3, 4 };
        var ys = new double[] { 1, 2.5, 3.5, 2.5, 1 };
        var pchip = Build(xs, ys);

        var crossings = pchip.FindThresholdCrossings(3.5);
        Assert.Single(crossings);
        Assert.Equal(2.0, crossings[0], 6);
    }

    [Fact]
    public void Linear_AndPchip_AgreeAtNodes_ButDifferBetweenThem()
    {
        var xs = new double[] { 0, 1, 2, 3 };
        var ys = new double[] { 0, 2, 2, 0 };
        var pchip = new PchipInterpolator(xs, ys);
        var linear = new LinearInterpolator(xs, ys);

        Assert.Equal(linear.Evaluate(1.0), pchip.Evaluate(1.0), 12);
        Assert.NotEqual(linear.Evaluate(0.5), pchip.Evaluate(0.5));
    }
}
