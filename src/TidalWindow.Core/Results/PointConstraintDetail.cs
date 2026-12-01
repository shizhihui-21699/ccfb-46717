using TidalWindow.Core.Domain;

namespace TidalWindow.Core.Results;

/// <summary>单个浅点在某次计算中的约束明细，算得出算不出窗口都返回，便于向船长解释。</summary>
public sealed record PointConstraintDetail
{
    /// <summary>浅点编号。</summary>
    public required string PointId { get; init; }

    /// <summary>浅点名称。</summary>
    public required string PointName { get; init; }

    /// <summary>距口门航程（海里）。</summary>
    public required double DistanceNmi { get; init; }

    /// <summary>该航速下到达该点的航行时间（小时）。</summary>
    public required double TravelHours { get; init; }

    /// <summary>船体下坐量（米）。</summary>
    public required double SquatM { get; init; }

    /// <summary>富余水深 UKC（米，含底质/船型查表值或固定覆盖值，不含波浪余量）。</summary>
    public required double UkcM { get; init; }

    /// <summary>波浪富余（米）。</summary>
    public required double WaveAllowanceM { get; init; }

    /// <summary>本点要求的最低潮高（米）：吃水 + 下坐 + UKC + 波浪 − 海图水深。</summary>
    public required double RequiredTideHeightM { get; init; }

    /// <summary>序列内最高潮位（米）。</summary>
    public required double AvailableMaxTideM { get; init; }

    /// <summary>最高潮位出现时刻。</summary>
    public required DateTimeOffset AvailableMaxTideAt { get; init; }

    /// <summary>潮峰相对要求潮高的余量（米）；负数说明潮峰都不够，是硬卡点。</summary>
    public double PeakMarginM => AvailableMaxTideM - RequiredTideHeightM;

    /// <summary>本点“潮高满足”的本地通过时段（绝对时刻）。</summary>
    public required IReadOnlyList<TimeInterval> FeasibleLocalPassages { get; init; }
}

/// <summary>绝对时刻表达的时间区间。</summary>
public readonly record struct TimeInterval(DateTimeOffset Start, DateTimeOffset End)
{
    public TimeSpan Duration => End - Start;
}
