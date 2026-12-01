using TidalWindow.Core.Squat;
using TidalWindow.Core.Domain;
using Xunit;

namespace TidalWindow.Core.Tests;

public class SquatModelTests
{
    private static readonly Vessel Bulker = new(
        "测试散货船", VesselType.BulkCarrier,
        StaticDraftM: 17.5, BlockCoefficient: 0.85, LengthM: 289, BreadthM: 45);

    [Fact]
    public void Barrass_ZeroSpeed_NoSquat()
    {
        var model = new BarrassSquatModel();
        Assert.Equal(0d, model.CalculateSquatM(0, Bulker), 12);
    }

    [Fact]
    public void Barrass_HigherSpeed_MonotonicallyMoreSquat()
    {
        var model = new BarrassSquatModel(blockageFactor: 1.5);
        var low = model.CalculateSquatM(6, Bulker);
        var high = model.CalculateSquatM(10, Bulker);

        Assert.True(high > low, $"航速 10 节下坐 {high:F3} m 应大于 6 节的 {low:F3} m");
        Assert.True(low > 0);
    }

    [Fact]
    public void Barrass_ReasonableMagnitude_ForTypicalBulker()
    {
        // 10 节、阻塞系数 1.5、Cb 0.85：结果应在工程经验区间 0.5~2.0 m
        var model = new BarrassSquatModel(blockageFactor: 1.5);
        var squat = model.CalculateSquatM(10, Bulker);
        Assert.InRange(squat, 0.5, 2.0);
    }

    [Fact]
    public void Barrass_BlockageFactorScalesLinearly()
    {
        var narrow = new BarrassSquatModel(blockageFactor: 2.0);
        var open = new BarrassSquatModel(blockageFactor: 1.0);

        Assert.Equal(
            2.0,
            narrow.CalculateSquatM(8, Bulker) / open.CalculateSquatM(8, Bulker),
            6);
    }

    [Fact]
    public void SimpleQuadratic_DoublingSpeed_QuadruplesSquat()
    {
        var model = new SimpleQuadraticSquatModel(coefficient: 0.01);
        var v6 = model.CalculateSquatM(6, Bulker);
        var v12 = model.CalculateSquatM(12, Bulker);
        Assert.Equal(4d, v12 / v6, 9);
    }

    [Fact]
    public void Barrass_InvalidParameters_Throw()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new BarrassSquatModel(blockageFactor: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new BarrassSquatModel(exponent: -1));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new SimpleQuadraticSquatModel(coefficient: 0));
    }
}
