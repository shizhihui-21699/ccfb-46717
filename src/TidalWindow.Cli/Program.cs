using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using TidalWindow.Core.Calculation;
using TidalWindow.Core.Domain;
using TidalWindow.Core.Interpolation;
using TidalWindow.Core.Results;
using TidalWindow.Core.Squat;
using TidalWindow.Core.Ukc;

namespace TidalWindow.Cli;

internal static class Program
{
    private static int Main(string[] args)
    {
        try
        {
            return args.Length switch
            {
                0 => RunDemo(),
                >= 1 when args[0] == "demo" => RunDemo(),
                >= 2 when args[0] == "json" => RunJsonFile(args[1]),
                _ => PrintUsage()
            };
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"计算失败：{ex.Message}");
            return 1;
        }
    }

    private static int PrintUsage()
    {
        Console.WriteLine("""
            乘潮窗口计算服务 - 命令行工具

            用法：
              TidalWindow.Cli            运行内置演示场景
              TidalWindow.Cli demo       同上
              TidalWindow.Cli json <文件> 从 JSON 文件读取计算请求
            """);
        return 0;
    }

    // ---------- 内置演示 ----------

    private static int RunDemo()
    {
        var tz = TimeSpan.FromHours(8);
        var day = new DateTimeOffset(2026, 12, 3, 0, 0, 0, tz);

        var vessel = new Vessel(
            Name: "远洋 18 号散货船",
            Type: VesselType.BulkCarrier,
            StaticDraftM: 17.5,
            BlockCoefficient: 0.85,
            LengthM: 289,
            BreadthM: 45);

        // 三个浅点：口门 #1、中段 #2、内段 #3，挂两个不同潮站（内段潮时滞后约 40 分钟）
        var stationGate = BuildSemiDiurnalSeries("STATION-GATE", day, peakHeights: new[] { 4.2, 3.9 });
        var stationInner = BuildSemiDiurnalSeries(
            "STATION-INNER", day.AddMinutes(40), peakHeights: new[] { 4.0, 3.7 });

        var points = new List<ShallowPoint>
        {
            new("SP1", "口门外浅点", ChartedDepthM: 18.0, DistanceFromEntranceNmi: 1.5,
                Seabed: SeabedType.Sand, TideSeriesId: "STATION-GATE", WaveAllowanceM: 0.20),
            new("SP2", "航道中段浅点", ChartedDepthM: 17.6, DistanceFromEntranceNmi: 5.0,
                Seabed: SeabedType.Clay, TideSeriesId: "STATION-GATE"),
            new("SP3", "内港池口浅点", ChartedDepthM: 17.4, DistanceFromEntranceNmi: 8.5,
                Seabed: SeabedType.Mud, TideSeriesId: "STATION-INNER",
                UkcbOverrideM: 0.35)
        };

        var calculator = new TidalWindowCalculator(
            new BarrassSquatModel(blockageFactor: 1.5),
            new UkcTable(),
            TideInterpolationMethod.Pchip);

        Console.WriteLine("========== 场景一：固定航速 8 节 ==========");
        var fixedResult = calculator.Calculate(new TidalWindowRequest
        {
            Vessel = vessel,
            Points = points,
            TideSeries = new Dictionary<string, TideSeries>
            {
                ["STATION-GATE"] = stationGate,
                ["STATION-INNER"] = stationInner
            },
            Speed = new SpeedPlan.Fixed(8.0)
        });
        PrintResult(fixedResult);

        Console.WriteLine();
        Console.WriteLine("========== 场景二：航速搜索 5~12 节 ==========");
        var searchResult = calculator.Calculate(new TidalWindowRequest
        {
            Vessel = vessel,
            Points = points,
            TideSeries = new Dictionary<string, TideSeries>
            {
                ["STATION-GATE"] = stationGate,
                ["STATION-INNER"] = stationInner
            },
            Speed = new SpeedPlan.Search(5.0, 12.0, GridSteps: 14, RefinementPasses: 3)
        });
        PrintResult(searchResult);

        Console.WriteLine();
        Console.WriteLine("========== 场景三：吃水加深到 21.5 m（演示硬卡点诊断） ==========");
        var deepVessel = vessel with { Name = "超载散货船", StaticDraftM = 21.5 };
        var blockedResult = calculator.Calculate(new TidalWindowRequest
        {
            Vessel = deepVessel,
            Points = points,
            TideSeries = new Dictionary<string, TideSeries>
            {
                ["STATION-GATE"] = stationGate,
                ["STATION-INNER"] = stationInner
            },
            Speed = new SpeedPlan.Fixed(8.0)
        });
        PrintResult(blockedResult);

        return 0;
    }

    /// <summary>
    /// 造一条 26 小时的半日潮序列（6 分钟一个潮位点，接近预报发布精度）：
    /// 两次高潮，峰高可分别指定，潮谷 0.8 m。
    /// </summary>
    private static TideSeries BuildSemiDiurnalSeries(
        string id, DateTimeOffset start, double[] peakHeights)
    {
        const double periodHours = 12.4; // 半日潮周期
        var samples = new List<TideSample>();
        for (var minute = 0; minute <= 26 * 60; minute += 6)
        {
            var t = minute / 60.0;
            var phase = 2 * Math.PI * t / periodHours;
            // 两段余弦波拼接，第二高潮在 t=periodHours 处
            double height;
            if (t <= periodHours)
            {
                height = 0.8 + (peakHeights[0] - 0.8) * (1 - Math.Cos(phase)) / 2;
            }
            else
            {
                var phase2 = 2 * Math.PI * (t - periodHours) / periodHours;
                height = 0.8 + (peakHeights[1] - 0.8) * (1 - Math.Cos(phase2)) / 2;
            }

            samples.Add(new TideSample(start.AddMinutes(minute), Math.Round(height, 3)));
        }

        return new TideSeries(id, samples);
    }

    private static void PrintResult(TidalWindowResult result)
    {
        Console.WriteLine($"下坐模型：{result.SquatModelName}，采用航速：{result.AppliedSpeedKnots:0.0} 节");

        Console.WriteLine("各浅点约束：");
        foreach (var d in result.PointDetails)
        {
            Console.WriteLine(
                $"  {d.PointId} {d.PointName,-8} 航程 {d.DistanceNmi:0.0} nmi | " +
                $"航行 {d.TravelHours:0.00} h | 下坐 {d.SquatM:0.00} m | UKC {d.UkcM:0.00} m | " +
                $"波浪 {d.WaveAllowanceM:0.00} m | 要求潮高 {d.RequiredTideHeightM:0.00} m | " +
                $"潮峰余量 {d.PeakMarginM:0.00} m");
            Console.WriteLine(
                $"         本地可行时段：{FormatIntervals(d.FeasibleLocalPassages)}");
        }

        if (result.IsFeasible)
        {
            Console.WriteLine($"可行口门窗口（共 {result.EntranceWindows.Count} 段）：");
            foreach (var w in result.EntranceWindows)
            {
                var endText = w.End.Date == w.Start.Date
                    ? w.End.ToString("HH:mm")
                    : w.End.ToString("MM-dd HH:mm");
                Console.WriteLine(
                    $"  {w.Start:yyyy-MM-dd HH:mm} ~ {endText}（时长 {w.Duration.TotalHours:0.00} h）");
            }

            Console.WriteLine($"★ 推荐口门进入时刻：{result.RecommendedEntranceAt:yyyy-MM-dd HH:mm}");

            if (result.SpeedSweep.Count > 0)
            {
                Console.WriteLine("航速搜索曲线（航速 → 窗口总时长）：");
                foreach (var e in result.SpeedSweep)
                {
                    var bar = new string('█', (int)Math.Round(e.TotalWindowHours * 2));
                    Console.WriteLine(
                        $"  {e.SpeedKnots:0.00} kn | {(e.Feasible ? e.TotalWindowHours.ToString("0.00") + " h" : "不可行"),6} {bar}");
                }
            }
        }
        else
        {
            Console.WriteLine("结论：算不出乘潮窗口。");
            Console.WriteLine($"  诊断类型：{result.Diagnosis!.Kind}");
            Console.WriteLine($"  涉及浅点：{string.Join("、", result.Diagnosis.PointIds)}");
            if (result.Diagnosis.ShortfallM is { } gap)
            {
                Console.WriteLine($"  潮高缺口：{gap:0.00} m");
            }

            Console.WriteLine($"  说明：{result.Diagnosis.Message}");
        }
    }

    private static string FormatIntervals(IReadOnlyList<TimeInterval> intervals)
    {
        if (intervals.Count == 0)
        {
            return "无";
        }

        return string.Join("、", intervals.Select(p =>
            p.Start.Date == p.End.Date
                ? $"{p.Start:MM-dd HH:mm}~{p.End:HH:mm}"
                : $"{p.Start:MM-dd HH:mm}~{p.End:MM-dd HH:mm}"));
    }

    // ---------- JSON 文件输入 ----------

    private static int RunJsonFile(string path)
    {
        var json = File.ReadAllText(path);
        var dto = JsonSerializer.Deserialize<RequestDto>(json, JsonOptions)
                  ?? throw new InvalidOperationException("JSON 文件内容无法解析为计算请求。");

        var request = dto.ToDomain();
        var calculator = new TidalWindowCalculator(
            new BarrassSquatModel(),
            new UkcTable(),
            dto.Interpolation == "linear"
                ? TideInterpolationMethod.Linear
                : TideInterpolationMethod.Pchip);

        var result = calculator.Calculate(request);
        Console.WriteLine(JsonSerializer.Serialize(new ResultDto(result), JsonOptions));
        return 0;
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() }
    };

    private sealed record RequestDto(
        VesselDto Vessel,
        List<ShallowPointDto> Points,
        List<TideSeriesDto> TideSeries,
        SpeedPlanDto Speed,
        string? Interpolation,
        DateTimeOffset? SearchFrom,
        DateTimeOffset? SearchTo)
    {
        public TidalWindowRequest ToDomain()
        {
            var series = TideSeries.ToDictionary(
                s => s.Id,
                s => new TideSeries(s.Id, s.Samples.Select(x =>
                    new TideSample(x.At, x.HeightM))));

            return new TidalWindowRequest
            {
                Vessel = new Vessel(
                    Vessel.Name,
                    Enum.Parse<VesselType>(Vessel.Type, ignoreCase: true),
                    Vessel.StaticDraftM,
                    Vessel.BlockCoefficient,
                    Vessel.LengthM,
                    Vessel.BreadthM),
                Points = Points.Select(p => new ShallowPoint(
                    p.Id, p.Name, p.ChartedDepthM, p.DistanceFromEntranceNmi,
                    Enum.Parse<SeabedType>(p.Seabed, ignoreCase: true),
                    p.TideSeriesId, p.WaveAllowanceM, p.UkcOverrideM)).ToList(),
                TideSeries = series,
                Speed = Speed.Fixed is { } fixedSpeed
                    ? new SpeedPlan.Fixed(fixedSpeed)
                    : new SpeedPlan.Search(
                        Speed.Search!.MinSpeedKnots,
                        Speed.Search.MaxSpeedKnots,
                        Speed.Search.GridSteps,
                        Speed.Search.RefinementPasses),
                SearchFrom = SearchFrom,
                SearchTo = SearchTo
            };
        }
    }

    private sealed record VesselDto(
        string Name, string Type, double StaticDraftM,
        double BlockCoefficient, double LengthM, double BreadthM);

    private sealed record ShallowPointDto(
        string Id, string Name, double ChartedDepthM, double DistanceFromEntranceNmi,
        string Seabed, string TideSeriesId, double WaveAllowanceM, double? UkcOverrideM);

    private sealed record TideSeriesDto(string Id, List<TideSampleDto> Samples);

    private sealed record TideSampleDto(DateTimeOffset At, double HeightM);

    private sealed record SpeedPlanDto(
        double? Fixed, SearchSpeedDto? Search);

    private sealed record SearchSpeedDto(
        double MinSpeedKnots, double MaxSpeedKnots, int GridSteps, int RefinementPasses);

    private sealed record ResultDto(TidalWindowResult Result);
}
