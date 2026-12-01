using TidalWindow.Core.Calculation;
using TidalWindow.Core.Domain;

namespace TidalWindow.Core.Results;

/// <summary>
/// 一次乘潮窗口计算的完整结果。无论是否算出窗口，各浅点的约束明细都返回，
/// 方便在调度界面上解释“为什么可以/为什么不行”。
/// </summary>
public sealed record TidalWindowResult
{
    /// <summary>是否存在可行窗口。</summary>
    public required bool IsFeasible { get; init; }

    /// <summary>实际采用的航速（节）；固定航速方案就是输入值，搜索方案是最优点。</summary>
    public required double AppliedSpeedKnots { get; init; }

    /// <summary>采用的下坐模型名称。</summary>
    public required string SquatModelName { get; init; }

    /// <summary>口门进入时刻的可行窗口（绝对时刻，升序）。</summary>
    public required IReadOnlyList<TimeInterval> EntranceWindows { get; init; }

    /// <summary>推荐的口门进入时刻（窗口内全航段余量最均衡的时刻），不可行为 null。</summary>
    public DateTimeOffset? RecommendedEntranceAt { get; init; }

    /// <summary>各浅点约束明细。</summary>
    public required IReadOnlyList<PointConstraintDetail> PointDetails { get; init; }

    /// <summary>不可行时的卡点诊断；可行时为 null。</summary>
    public BlockingDiagnosis? Diagnosis { get; init; }

    /// <summary>航速搜索方案下评估过的全部航速及其窗口总时长（小时），供画“速度—窗口”曲线。</summary>
    public IReadOnlyList<SpeedEvaluation> SpeedSweep { get; init; } = [];
}

/// <summary>航速搜索过程中的单点评估记录。</summary>
public readonly record struct SpeedEvaluation(double SpeedKnots, bool Feasible, double TotalWindowHours);
