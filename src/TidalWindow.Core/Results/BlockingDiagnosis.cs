namespace TidalWindow.Core.Results;

/// <summary>诊断结论类别。</summary>
public enum DiagnosisKind
{
    /// <summary>存在可行乘潮窗口。</summary>
    Feasible,

    /// <summary>硬卡点：某浅点即使遇到序列内最高潮位，水深仍然不足。</summary>
    HardBlockedByTidePeak,

    /// <summary>时序冲突：各浅点单独都能满足，但满足时段沿航程错开，口门时间轴上无交集。</summary>
    TimingConflict,

    /// <summary>数据问题：浅点引用的潮位序列缺失或覆盖不到航行时段。</summary>
    InsufficientTideData,

    /// <summary>输入数据本身不合法。</summary>
    InvalidInput
}

/// <summary>算不出窗口时的卡点诊断。</summary>
public sealed record BlockingDiagnosis
{
    public required DiagnosisKind Kind { get; init; }

    /// <summary>给调度员看的中文结论，一句话说清卡在哪个浅点、差多少。</summary>
    public required string Message { get; init; }

    /// <summary>涉及的浅点编号（硬卡点/时序冲突的对撞点；数据问题为覆盖不足的点）。</summary>
    public IReadOnlyList<string> PointIds { get; init; } = [];

    /// <summary>硬卡点时，潮峰相对要求潮高的缺口（米，正数表示还差多少）。</summary>
    public double? ShortfallM { get; init; }
}
