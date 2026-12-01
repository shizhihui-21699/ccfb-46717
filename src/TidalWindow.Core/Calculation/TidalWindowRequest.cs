using TidalWindow.Core.Domain;

namespace TidalWindow.Core.Calculation;

/// <summary>一次窗口计算的全部输入。</summary>
public sealed record TidalWindowRequest
{
    /// <summary>船舶。</summary>
    public required Vessel Vessel { get; init; }

    /// <summary>航道浅点，调用顺序无关，内部按距口门航程排序。</summary>
    public required IReadOnlyList<ShallowPoint> Points { get; init; }

    /// <summary>各浅点引用的潮位序列（编号 → 序列）。</summary>
    public required IReadOnlyDictionary<string, TideSeries> TideSeries { get; init; }

    /// <summary>航速方案：固定航速或区间搜索。</summary>
    public required SpeedPlan Speed { get; init; }

    /// <summary>可选的口门进入时刻搜索范围；为空时取全部潮位序列覆盖范围的包络。</summary>
    public DateTimeOffset? SearchFrom { get; init; }

    /// <summary>见 <see cref="SearchFrom"/>。</summary>
    public DateTimeOffset? SearchTo { get; init; }
}
