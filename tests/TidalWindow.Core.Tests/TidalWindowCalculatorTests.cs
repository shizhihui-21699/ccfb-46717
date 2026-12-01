using TidalWindow.Core.Calculation;
using TidalWindow.Core.Domain;
using TidalWindow.Core.Results;
using TidalWindow.Core.Squat;
using TidalWindow.Core.Ukc;
using Xunit;

namespace TidalWindow.Core.Tests;

public class TidalWindowCalculatorTests
{
    private static readonly DateTimeOffset T0 =
        new(2026, 12, 2, 0, 0, 0, TimeSpan.FromHours(8));

    private static readonly Vessel Bulker = new(
        "远洋散货船", VesselType.BulkCarrier,
        StaticDraftM: 17.5, BlockCoefficient: 0.85, LengthM: 289, BreadthM: 45);

    /// <summary>
    /// 造一条钟形潮：中点时刻潮峰为 peak，两端潮高 1.0 m。
    /// 每小时一个点，PCHIP 在其上插值。
    /// </summary>
    private static TideSeries BuildBellShapedSeries(
        string id, double peak = 4.0, int startHour = 0, int hours = 24)
    {
        var samples = Enumerable.Range(0, hours + 1).Select(h =>
        {
            var x = (h - (hours / 2.0)) / (hours / 2.0); // -1 → 0 → 1
            var height = 1.0 + ((peak - 1.0) * (1.0 - (x * x)));
            return new TideSample(T0.AddHours(h + startHour), Math.Round(height, 6));
        });

        return new TideSeries(id, samples);
    }

    private static TidalWindowRequest BuildRequest(
        IReadOnlyList<ShallowPoint> points,
        IReadOnlyDictionary<string, TideSeries> series,
        SpeedPlan speed) => new()
    {
        Vessel = Bulker,
        Points = points,
        TideSeries = series,
        Speed = speed
    };

    private static ShallowPoint Point(
        string id, double depth, double distance, SeabedType seabed, string seriesId,
        double wave = 0, double? ukcOverride = null) =>
        new(id, id + "名称", depth, distance, seabed, seriesId, wave, ukcOverride);

    [Fact]
    public void FeasibleScenario_ReturnsWindow_AndPhysicsHoldsAtEveryPoint()
    {
        // 两个浅点，海图水深 18.2 m，吃水 17.5，UKC 0.4（沙底），8 节 squat ≈ 0.86 m：
        // 要求潮高 ≈ 17.5+0.86+0.4-18.2 ≈ 0.56 m，钟形潮大部分时段都满足
        var series = BuildBellShapedSeries("T1");
        var points = new[]
        {
            Point("P1", 18.2, 2.0, SeabedType.Sand, "T1"),
            Point("P2", 18.2, 6.0, SeabedType.Sand, "T1")
        };
        var request = BuildRequest(points, new Dictionary<string, TideSeries> { ["T1"] = series },
            new SpeedPlan.Fixed(8.0));

        var result = new TidalWindowCalculator(new BarrassSquatModel(1.5), new UkcTable())
            .Calculate(request);

        Assert.True(result.IsFeasible);
        Assert.NotEmpty(result.EntranceWindows);
        Assert.NotNull(result.RecommendedEntranceAt);
        Assert.Equal(2, result.PointDetails.Count);

        // 物理复核：推荐入口时刻下，每个浅点通过瞬间可用水深 ≥ 需要水深
        var speed = result.AppliedSpeedKnots;
        foreach (var point in points)
        {
            var arrival = result.RecommendedEntranceAt!.Value
                .AddHours(point.DistanceFromEntranceNmi / speed);
            var x = (arrival - series.StartAt).TotalHours;
            var tideHeight = TidalWindow.Core.Interpolation.TideInterpolatorFactory
                .Create(series, Interpolation.TideInterpolationMethod.Pchip)
                .Evaluate(x);

            var detail = result.PointDetails.Single(d => d.PointId == point.Id);
            var available = point.ChartedDepthM + tideHeight;
            var required = Bulker.StaticDraftM + detail.SquatM + detail.UkcM + point.WaveAllowanceM;

            Assert.True(available >= required - 1e-9,
                $"浅点 {point.Id} 在推荐时刻水深不足：可用 {available:F3} m，需要 {required:F3} m");
        }
    }

    [Fact]
    public void HardBlocked_PeakTideStillTooShallow_ReportsPointAndShortfall()
    {
        // 海图水深只给 16 m：需要潮高 ≈ 17.5+1+0.4-16 ≈ 2.9 m 以上还要加 squat，
        // 这里把潮峰压到 2.0 m，确保潮峰也不够
        var series = BuildBellShapedSeries("T1", peak: 2.0);
        var points = new[] { Point("P1", 16.0, 2.0, SeabedType.Sand, "T1") };
        var request = BuildRequest(points, new Dictionary<string, TideSeries> { ["T1"] = series },
            new SpeedPlan.Fixed(8.0));

        var result = new TidalWindowCalculator().Calculate(request);

        Assert.False(result.IsFeasible);
        Assert.NotNull(result.Diagnosis);
        Assert.Equal(DiagnosisKind.HardBlockedByTidePeak, result.Diagnosis!.Kind);
        Assert.Contains("P1", result.Diagnosis.PointIds);
        Assert.NotNull(result.Diagnosis.ShortfallM);
        Assert.True(result.Diagnosis.ShortfallM > 0);
        Assert.Contains("缺口", result.Diagnosis.Message);
    }

    [Fact]
    public void TimingConflict_EachPointFeasibleAlone_ButNoCommonEntranceWindow()
    {
        // 两个浅点挂两条对开 16 小时的潮序列（高潮对低潮），要求潮高 3.85 m，
        // 可行潮带只在各自高潮前后约 3 小时；船从 P1 到 P2 只要 0.005 小时，
        // 不可能同时踩中两个对开的高潮 → 时序冲突（而非硬卡，单点都可行）
        var s1 = BuildBellShapedSeries("T1", peak: 4.0, hours: 24);
        var s2 = BuildBellShapedSeries("T2", peak: 4.0, startHour: 16, hours: 24);
        var points = new[]
        {
            Point("P1", 14.55, 2.0, SeabedType.Mud, "T1"),
            Point("P2", 14.55, 2.05, SeabedType.Mud, "T2")
        };
        var request = BuildRequest(
            points,
            new Dictionary<string, TideSeries> { ["T1"] = s1, ["T2"] = s2 },
            new SpeedPlan.Fixed(10.0));

        var result = new TidalWindowCalculator().Calculate(request);

        Assert.False(result.IsFeasible);
        Assert.NotNull(result.Diagnosis);
        Assert.Equal(DiagnosisKind.TimingConflict, result.Diagnosis!.Kind);
        Assert.Contains("P2", result.Diagnosis.PointIds);
        Assert.Contains("时序冲突", result.Diagnosis.Message);

        // 单独看 P2，它自己的本地可行时段不应为空（证明不是硬卡）
        Assert.NotEmpty(result.PointDetails.Single(d => d.PointId == "P2").FeasibleLocalPassages);
    }

    [Fact]
    public void SpeedSearch_FindsFeasibleSpeed_AndSweepIsRecorded()
    {
        var series = BuildBellShapedSeries("T1", peak: 4.0);
        var points = new[]
        {
            Point("P1", 18.0, 2.0, SeabedType.Sand, "T1"),
            Point("P2", 18.0, 8.0, SeabedType.Clay, "T1")
        };
        var request = BuildRequest(
            points,
            new Dictionary<string, TideSeries> { ["T1"] = series },
            new SpeedPlan.Search(5.0, 12.0, GridSteps: 7, RefinementPasses: 2));

        var result = new TidalWindowCalculator().Calculate(request);

        Assert.True(result.IsFeasible);
        Assert.InRange(result.AppliedSpeedKnots, 5.0, 12.0);
        Assert.NotEmpty(result.SpeedSweep);
        // 细化后评估点数应多于纯网格的 8 个
        Assert.True(result.SpeedSweep.Count > 8);
    }

    [Fact]
    public void HigherSpeed_MeansMoreSquat_AndSmallerOrEqualWindow()
    {
        var series = BuildBellShapedSeries("T1", peak: 3.0);
        var points = new[] { Point("P1", 18.1, 3.0, SeabedType.Sand, "T1") };
        var dict = new Dictionary<string, TideSeries> { ["T1"] = series };
        var calculator = new TidalWindowCalculator();

        TidalWindowRequest RequestAt(double speed) => new()
        {
            Vessel = Bulker,
            Points = points,
            TideSeries = dict,
            Speed = new SpeedPlan.Fixed(speed),
            // 搜索范围收在覆盖区中部，避免序列两端裁剪干扰窗口时长对比
            SearchFrom = T0.AddHours(2),
            SearchTo = T0.AddHours(22)
        };

        var slow = calculator.Calculate(RequestAt(5.0));
        var fast = calculator.Calculate(RequestAt(11.0));

        // 两者都可行的前提下，低速下坐小、要求潮高低，可行窗口不短于高速；
        // 若高速不可行，则只验证下坐量单调性这条硬物理关系
        if (slow.IsFeasible && fast.IsFeasible)
        {
            var slowHours = slow.EntranceWindows.Sum(w => w.Duration.TotalHours);
            var fastHours = fast.EntranceWindows.Sum(w => w.Duration.TotalHours);
            Assert.True(slowHours >= fastHours - 1e-9,
                $"低速窗口 {slowHours:F2}h 不应短于高速窗口 {fastHours:F2}h");
        }

        Assert.True(
            fast.PointDetails[0].SquatM > slow.PointDetails[0].SquatM,
            "高速下坐量必须大于低速下坐量");
    }

    [Fact]
    public void InsufficientTideData_PassageOutsideCoverage_IsDiagnosed()
    {
        var series = BuildBellShapedSeries("T1");
        var points = new[] { Point("P1", 19.0, 2.0, SeabedType.Sand, "T1") };
        var request = new TidalWindowRequest
        {
            Vessel = Bulker,
            Points = points,
            TideSeries = new Dictionary<string, TideSeries> { ["T1"] = series },
            Speed = new SpeedPlan.Fixed(8.0),
            // 搜索范围设在潮位序列结束之后
            SearchFrom = T0.AddHours(30),
            SearchTo = T0.AddHours(36)
        };

        var result = new TidalWindowCalculator().Calculate(request);

        Assert.False(result.IsFeasible);
        Assert.Equal(DiagnosisKind.InsufficientTideData, result.Diagnosis!.Kind);
        Assert.Contains("覆盖范围", result.Diagnosis.Message);
    }

    [Fact]
    public void CustomUkcOverride_ReplacesTableLookup()
    {
        var series = BuildBellShapedSeries("T1");
        var points = new[]
        {
            Point("P1", 18.2, 2.0, SeabedType.Custom, "T1", ukcOverride: 0.77)
        };
        var request = BuildRequest(
            points, new Dictionary<string, TideSeries> { ["T1"] = series },
            new SpeedPlan.Fixed(8.0));

        var result = new TidalWindowCalculator().Calculate(request);
        Assert.Equal(0.77, result.PointDetails[0].UkcM, 9);
    }

    [Fact]
    public void MissingTideSeries_ThrowsValidationError()
    {
        var points = new[] { Point("P1", 19.0, 2.0, SeabedType.Sand, "GHOST") };
        var request = BuildRequest(
            points, new Dictionary<string, TideSeries>(), new SpeedPlan.Fixed(8.0));

        Assert.Throws<ArgumentException>(() => new TidalWindowCalculator().Calculate(request));
    }

    [Fact]
    public void LinearInterpolationMode_RunsEndToEnd()
    {
        var series = BuildBellShapedSeries("T1");
        var points = new[] { Point("P1", 18.2, 2.0, SeabedType.Sand, "T1") };
        var request = BuildRequest(
            points, new Dictionary<string, TideSeries> { ["T1"] = series },
            new SpeedPlan.Fixed(8.0));

        var result = new TidalWindowCalculator(
                interpolationMethod: Interpolation.TideInterpolationMethod.Linear)
            .Calculate(request);

        Assert.True(result.IsFeasible);
    }
}
