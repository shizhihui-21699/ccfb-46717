using TidalWindow.Core.Domain;
using TidalWindow.Core.Interpolation;
using TidalWindow.Core.Results;
using TidalWindow.Core.Squat;
using TidalWindow.Core.Ukc;

namespace TidalWindow.Core.Calculation;

/// <summary>
/// 乘潮窗口计算服务。线程安全、无状态，可在 DI 容器里注册为单例。
/// </summary>
public sealed class TidalWindowCalculator
{
    private readonly ISquatModel _squatModel;
    private readonly UkcTable _ukcTable;
    private readonly TideInterpolationMethod _interpolationMethod;

    public TidalWindowCalculator(
        ISquatModel? squatModel = null,
        UkcTable? ukcTable = null,
        TideInterpolationMethod interpolationMethod = TideInterpolationMethod.Pchip)
    {
        _squatModel = squatModel ?? new BarrassSquatModel();
        _ukcTable = ukcTable ?? new UkcTable();
        _interpolationMethod = interpolationMethod;
    }

    /// <summary>执行乘潮窗口计算。</summary>
    public TidalWindowResult Calculate(TidalWindowRequest request)
    {
        Validate(request);

        var orderedPoints = request.Points
            .OrderBy(p => p.DistanceFromEntranceNmi)
            .ToList();

        // 每个浅点挂一个插值器，整条计算链路复用
        var interpolators = BuildInterpolators(request, orderedPoints);

        return request.Speed switch
        {
            SpeedPlan.Fixed fixedPlan => EvaluateAtSpeed(
                fixedPlan.SpeedKnots, request, orderedPoints, interpolators, produceDiagnosis: true),
            SpeedPlan.Search searchPlan => SearchSpeed(
                searchPlan, request, orderedPoints, interpolators),
            _ => throw new InvalidOperationException("未知的航速方案类型。")
        };
    }

    private static void Validate(TidalWindowRequest request)
    {
        if (request.Points.Count == 0)
        {
            throw new ArgumentException("至少需要一个浅点。", nameof(request));
        }

        if (request.Vessel.StaticDraftM <= 0)
        {
            throw new ArgumentException("船舶吃水必须为正数。", nameof(request));
        }

        foreach (var point in request.Points)
        {
            if (!request.TideSeries.ContainsKey(point.TideSeriesId))
            {
                throw new ArgumentException(
                    $"浅点 {point.Id} 引用的潮位序列 {point.TideSeriesId} 不存在。", nameof(request));
            }

            if (point.Seabed == SeabedType.Custom && point.UkcbOverrideM is null)
            {
                throw new ArgumentException(
                    $"浅点 {point.Id} 底质为 Custom，必须提供 UkcbOverrideM 固定富余值。", nameof(request));
            }

            if (point.DistanceFromEntranceNmi < 0)
            {
                throw new ArgumentException($"浅点 {point.Id} 的口门距离不能为负。", nameof(request));
            }
        }

        if (request.Speed is SpeedPlan.Fixed { SpeedKnots: <= 0 })
        {
            throw new ArgumentException("航速必须为正数。", nameof(request));
        }

        if (request.Speed is SpeedPlan.Search s && (s.MinSpeedKnots <= 0 || s.MaxSpeedKnots <= s.MinSpeedKnots))
        {
            throw new ArgumentException("航速搜索区间必须满足 0 < Min < Max。", nameof(request));
        }
    }

    private Dictionary<string, ITideInterpolator> BuildInterpolators(
        TidalWindowRequest request,
        IReadOnlyList<ShallowPoint> points)
    {
        var result = new Dictionary<string, ITideInterpolator>();
        foreach (var seriesId in points.Select(p => p.TideSeriesId).Distinct())
        {
            result[seriesId] = TideInterpolatorFactory.Create(
                request.TideSeries[seriesId], _interpolationMethod);
        }

        return result;
    }

    private TidalWindowResult SearchSpeed(
        SpeedPlan.Search plan,
        TidalWindowRequest request,
        IReadOnlyList<ShallowPoint> orderedPoints,
        Dictionary<string, ITideInterpolator> interpolators)
    {
        var sweep = new List<SpeedEvaluation>();
        var evaluated = new HashSet<double>();
        var speeds = new List<double>();

        for (var i = 0; i <= plan.GridSteps; i++)
        {
            speeds.Add(plan.MinSpeedKnots + (plan.GridStep * i));
        }

        TidalWindowResult? bestResult = null;

        void EvaluateSpeeds(IEnumerable<double> candidates)
        {
            foreach (var speed in candidates)
            {
                if (!evaluated.Add(Math.Round(speed, 9)))
                {
                    continue;
                }

                var evaluation = EvaluateAtSpeed(
                    speed, request, orderedPoints, interpolators, produceDiagnosis: false);
                sweep.Add(new SpeedEvaluation(
                    speed,
                    evaluation.IsFeasible,
                    evaluation.EntranceWindows.Sum(w => w.Duration.TotalHours)));

                if (evaluation.IsFeasible
                    && (bestResult is null
                        || TotalWindowHours(evaluation) > TotalWindowHours(bestResult)
                        || (Math.Abs(TotalWindowHours(evaluation) - TotalWindowHours(bestResult)) < 1e-9
                            && speed < bestResult.AppliedSpeedKnots)))
                {
                    bestResult = evaluation;
                }
            }
        }

        // 1) 网格初筛
        EvaluateSpeeds(speeds);

        // 2) 局部细化：每轮在当前最优可行航速两侧各插一个中点，逐步缩小步长
        var step = plan.GridStep;
        for (var pass = 0; pass < plan.RefinementPasses; pass++)
        {
            if (bestResult is null)
            {
                break;
            }

            step /= 2d;
            var center = bestResult.AppliedSpeedKnots;
            EvaluateSpeeds(new[] { center - step, center + step }
                .Where(v => v >= plan.MinSpeedKnots && v <= plan.MaxSpeedKnots));
        }

        if (bestResult is not null)
        {
            return bestResult with { SpeedSweep = sweep.OrderBy(e => e.SpeedKnots).ToList() };
        }

        // 全部航速都不可行：在网格中点上产出完整诊断，告诉站里卡点
        var midSpeed = (plan.MinSpeedKnots + plan.MaxSpeedKnots) / 2d;
        var diagnosed = EvaluateAtSpeed(
            midSpeed, request, orderedPoints, interpolators, produceDiagnosis: true);
        return diagnosed with { SpeedSweep = sweep.OrderBy(e => e.SpeedKnots).ToList() };
    }

    private static double TotalWindowHours(TidalWindowResult result) =>
        result.EntranceWindows.Sum(w => w.Duration.TotalHours);

    private TidalWindowResult EvaluateAtSpeed(
        double speedKnots,
        TidalWindowRequest request,
        IReadOnlyList<ShallowPoint> orderedPoints,
        Dictionary<string, ITideInterpolator> interpolators,
        bool produceDiagnosis)
    {
        var details = new List<PointConstraintDetail>();
        var entranceIntervalSets = new List<IReadOnlyList<Interval>>();
        var searchEnvelope = GetSearchEnvelope(request);
        var referenceAnchor = request.TideSeries[orderedPoints[0].TideSeriesId].StartAt;

        foreach (var point in orderedPoints)
        {
            var series = request.TideSeries[point.TideSeriesId];
            var interpolator = interpolators[point.TideSeriesId];
            var anchor = series.StartAt;
            var anchorOffset = (anchor - referenceAnchor).TotalHours;

            var travelHours = point.DistanceFromEntranceNmi / speedKnots;
            var squat = _squatModel.CalculateSquatM(speedKnots, request.Vessel);
            var ukc = point.UkcbOverrideM
                      ?? _ukcTable.Get(request.Vessel.Type, point.Seabed);

            var requiredTide = request.Vessel.StaticDraftM
                               + squat
                               + ukc
                               + point.WaveAllowanceM
                               - point.ChartedDepthM;

            // 本地通过时刻轴上的满足时段（相对该序列自身锚点的小时数）
            var localIntervals = ThresholdWindowSolver.Solve(interpolator, requiredTide);

            // 换算到公共锚点轴，再平移到口门进入时刻轴：
            // entrance = localPassage + 锚点偏移 − travelHours
            var entranceIntervals = IntervalOperations.Shift(localIntervals, anchorOffset - travelHours);

            // 与搜索范围（公共锚点轴）求交，过滤覆盖不到的部分
            entranceIntervals = ClipToEnvelope(entranceIntervals, searchEnvelope);

            entranceIntervalSets.Add(entranceIntervals);

            details.Add(new PointConstraintDetail
            {
                PointId = point.Id,
                PointName = point.Name,
                DistanceNmi = point.DistanceFromEntranceNmi,
                TravelHours = travelHours,
                SquatM = squat,
                UkcM = ukc,
                WaveAllowanceM = point.WaveAllowanceM,
                RequiredTideHeightM = requiredTide,
                AvailableMaxTideM = series.MaxHeight,
                AvailableMaxTideAt = series.MaxHeightAt,
                FeasibleLocalPassages = localIntervals
                    .Select(v => new TimeInterval(
                        anchor.AddHours(v.Start),
                        anchor.AddHours(v.End)))
                    .ToList()
            });
        }

        var feasibleEntrance = IntervalOperations.IntersectAll(entranceIntervalSets);

        // 区间内的小时数都以公共锚点（第一个浅点序列锚点）为原点，还原成绝对时刻
        var windows = feasibleEntrance
            .Select(v => new TimeInterval(
                referenceAnchor.AddHours(v.Start),
                referenceAnchor.AddHours(v.End)))
            .ToList();

        if (windows.Count > 0)
        {
            var recommended = PickRecommendedEntrance(
                windows, speedKnots, orderedPoints, request, interpolators);

            return new TidalWindowResult
            {
                IsFeasible = true,
                AppliedSpeedKnots = speedKnots,
                SquatModelName = _squatModel.Name,
                EntranceWindows = windows,
                RecommendedEntranceAt = recommended,
                PointDetails = details
            };
        }

        return new TidalWindowResult
        {
            IsFeasible = false,
            AppliedSpeedKnots = speedKnots,
            SquatModelName = _squatModel.Name,
            EntranceWindows = [],
            PointDetails = details,
            Diagnosis = produceDiagnosis
                ? BuildDiagnosis(request, orderedPoints, details, entranceIntervalSets, searchEnvelope)
                : null
        };
    }

    /// <summary>
    /// 推荐入口时刻：在可行窗口内取“全航段最小潮高余量”最大的时刻，
    /// 即让最紧张的浅点尽量宽裕，而不是单纯取窗口中点。
    /// </summary>
    private DateTimeOffset PickRecommendedEntrance(
        IReadOnlyList<TimeInterval> windows,
        double speedKnots,
        IReadOnlyList<ShallowPoint> orderedPoints,
        TidalWindowRequest request,
        Dictionary<string, ITideInterpolator> interpolators)
    {
        DateTimeOffset bestMoment = default;
        var bestMinMargin = double.NegativeInfinity;

        // 每个窗口取 5 个候选时刻评估，足够刻画余量曲线且成本低
        foreach (var window in windows)
        {
            for (var k = 0; k <= 4; k++)
            {
                var moment = window.Start + TimeSpan.FromTicks((window.End - window.Start).Ticks * k / 4);
                var minMargin = double.PositiveInfinity;

                foreach (var point in orderedPoints)
                {
                    var series = request.TideSeries[point.TideSeriesId];
                    var interpolator = interpolators[point.TideSeriesId];
                    var arrival = moment.AddHours(point.DistanceFromEntranceNmi / speedKnots);
                    var x = (arrival - series.StartAt).TotalHours;
                    var tideHeight = interpolator.Evaluate(x);

                    var detailRequired = request.Vessel.StaticDraftM
                                         + _squatModel.CalculateSquatM(speedKnots, request.Vessel)
                                         + (point.UkcbOverrideM ?? _ukcTable.Get(request.Vessel.Type, point.Seabed))
                                         + point.WaveAllowanceM
                                         - point.ChartedDepthM;

                    minMargin = Math.Min(minMargin, tideHeight - detailRequired);
                }

                if (minMargin > bestMinMargin)
                {
                    bestMinMargin = minMargin;
                    bestMoment = moment;
                }
            }
        }

        return bestMoment;
    }

    private (double StartHours, double EndHours) GetSearchEnvelope(TidalWindowRequest request)
    {
        // 以第一个浅点的潮位序列锚点为公共时间原点
        var firstSeries = request.TideSeries[request.Points
            .OrderBy(p => p.DistanceFromEntranceNmi)
            .First()
            .TideSeriesId];
        var anchor = firstSeries.StartAt;

        // 默认包络取全部潮位序列覆盖范围的并集，避免错位潮站被误判成数据不足；
        // 显式给定搜索范围时以输入为准
        DateTimeOffset start;
        DateTimeOffset end;
        if (request.SearchFrom is { } from && request.SearchTo is { } to)
        {
            start = from;
            end = to;
        }
        else
        {
            start = request.TideSeries.Values.Min(s => s.StartAt);
            end = request.TideSeries.Values.Max(s => s.EndAt);
        }

        return ((start - anchor).TotalHours, (end - anchor).TotalHours);
    }

    /// <summary>
    /// 入口区间与搜索包络此时都在公共锚点轴上，直接裁剪。
    /// </summary>
    private static List<Interval> ClipToEnvelope(
        List<Interval> intervals,
        (double StartHours, double EndHours) envelope)
    {
        var localStart = envelope.StartHours;
        var localEnd = envelope.EndHours;

        return intervals
            .Select(v => new Interval(
                Math.Max(v.Start, localStart),
                Math.Min(v.End, localEnd)))
            .Where(v => v.End >= v.Start)
            .ToList();
    }

    private BlockingDiagnosis BuildDiagnosis(
        TidalWindowRequest request,
        IReadOnlyList<ShallowPoint> orderedPoints,
        IReadOnlyList<PointConstraintDetail> details,
        IReadOnlyList<IReadOnlyList<Interval>> entranceIntervalSets,
        (double StartHours, double EndHours) envelope)
    {
        // 1) 数据覆盖问题：某浅点在搜索范围内完全没有满足时段，先区分是“没数据”还是“潮不够”
        foreach (var point in orderedPoints)
        {
            var series = request.TideSeries[point.TideSeriesId];
            var travelHours = point.DistanceFromEntranceNmi / (request.Speed switch
            {
                SpeedPlan.Fixed f => f.SpeedKnots,
                SpeedPlan.Search s => (s.MinSpeedKnots + s.MaxSpeedKnots) / 2d,
                _ => 0d
            });

            var earliestPassage = envelope.StartHours + travelHours;
            var latestPassage = envelope.EndHours + travelHours;
            var anchorOffset = (series.StartAt - request.TideSeries[orderedPoints[0].TideSeriesId].StartAt)
                .TotalHours;

            if (latestPassage < anchorOffset
                || earliestPassage > anchorOffset + (series.EndAt - series.StartAt).TotalHours)
            {
                return new BlockingDiagnosis
                {
                    Kind = DiagnosisKind.InsufficientTideData,
                    PointIds = [point.Id],
                    Message = $"浅点“{point.Name}”（{point.Id}）的预计通过时刻超出潮位序列 " +
                              $"{series.Id} 的覆盖范围（{series.StartAt:yyyy-MM-dd HH:mm} ~ " +
                              $"{series.EndAt:yyyy-MM-dd HH:mm}），无法判定水深，请延长潮位预报数据。"
                };
            }
        }

        // 2) 硬卡点：潮峰都达不到要求潮高
        var hardBlocked = details
            .Where(d => d.PeakMarginM < 0d)
            .OrderBy(d => d.PeakMarginM)
            .ToList();

        if (hardBlocked.Count > 0)
        {
            var worst = hardBlocked[0];
            return new BlockingDiagnosis
            {
                Kind = DiagnosisKind.HardBlockedByTidePeak,
                PointIds = hardBlocked.Select(d => d.PointId).ToList(),
                ShortfallM = -worst.PeakMarginM,
                Message = $"硬卡点：浅点“{worst.PointName}”（{worst.PointId}）要求潮高 " +
                          $"{worst.RequiredTideHeightM:0.00} m，但该点序列内最高潮位仅 " +
                          $"{worst.AvailableMaxTideM:0.00} m（潮峰时刻 {worst.AvailableMaxTideAt:HH:mm}），" +
                          $"缺口 {-worst.PeakMarginM:0.00} m。" +
                          (hardBlocked.Count > 1
                              ? $"另有 {hardBlocked.Count - 1} 个浅点同样潮峰不足：" +
                                string.Join("、", hardBlocked.Skip(1).Select(d => d.PointId)) + "。"
                              : string.Empty) +
                          "可考虑减载、等更大潮汛或调整下坐参数后重算。"
            };
        }

        // 3) 时序冲突：逐点求交，定位第一个把交集压没的浅点
        List<Interval>? acc = null;
        for (var i = 0; i < entranceIntervalSets.Count; i++)
        {
            acc = acc is null
                ? entranceIntervalSets[i].ToList()
                : IntervalOperations.Intersect(acc, entranceIntervalSets[i]);

            if (acc.Count == 0)
            {
                var point = orderedPoints[i];
                var detail = details[i];
                var conflictPointIds = i == 0
                    ? new List<string> { point.Id }
                    : orderedPoints.Take(i + 1).Select(p => p.Id).ToList();
                return new BlockingDiagnosis
                {
                    Kind = DiagnosisKind.TimingConflict,
                    PointIds = conflictPointIds,
                    Message = $"时序冲突：浅点“{point.Name}”（{point.Id}）单独看潮高足够" +
                              $"（要求 {detail.RequiredTideHeightM:0.00} m，本地可行时段 " +
                              $"{string.Join("、", detail.FeasibleLocalPassages.Select(p => $"{p.Start:HH:mm}–{p.End:HH:mm}"))}），" +
                              "但船从口门以给定航速抵达该点时，已错过它的满足时段；" +
                              "与前序浅点的窗口在口门时间轴上没有交集。" +
                              "可尝试降低航速（减小下坐且推迟抵达）或更换潮汛重算。"
                };
            }
        }

        // 4) 兜底：窗口被搜索范围整体裁掉
        return new BlockingDiagnosis
        {
            Kind = DiagnosisKind.InsufficientTideData,
            PointIds = orderedPoints.Select(p => p.Id).ToList(),
            Message = "在给定的口门搜索时间范围内没有形成乘潮窗口，请放宽搜索范围或检查潮位预报长度。"
        };
    }
}
