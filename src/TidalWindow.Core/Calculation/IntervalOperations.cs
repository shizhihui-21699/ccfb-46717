namespace TidalWindow.Core.Calculation;

/// <summary>
/// 闭区间 [Start, End]。乘潮窗口边界取“潮高恰好等于要求值”的临界时刻，
/// 工程上调用方应另行预留操作余量，这里不擅自收紧。
/// </summary>
public readonly record struct Interval(double Start, double End)
{
    public double Length => End - Start;

    public bool IsEmpty => End < Start;
}

/// <summary>时间区间集合运算，全部针对升序、互不重叠的区间列表。</summary>
public static class IntervalOperations
{
    /// <summary>两个区间集合的交集。</summary>
    public static List<Interval> Intersect(IReadOnlyList<Interval> a, IReadOnlyList<Interval> b)
    {
        var result = new List<Interval>();
        int i = 0, j = 0;

        while (i < a.Count && j < b.Count)
        {
            var start = Math.Max(a[i].Start, b[j].Start);
            var end = Math.Min(a[i].End, b[j].End);
            if (end >= start)
            {
                result.Add(new Interval(start, end));
            }

            if (a[i].End < b[j].End)
            {
                i++;
            }
            else
            {
                j++;
            }
        }

        return result;
    }

    /// <summary>区间整体平移（用于把“浅点本地通过时刻”换算成“口门进入时刻”）。</summary>
    public static List<Interval> Shift(IReadOnlyList<Interval> intervals, double offset) =>
        intervals.Select(v => new Interval(v.Start + offset, v.End + offset)).ToList();

    /// <summary>多个升序区间集合依次求交。</summary>
    public static List<Interval> IntersectAll(IEnumerable<IReadOnlyList<Interval>> sets)
    {
        List<Interval>? acc = null;
        foreach (var set in sets)
        {
            acc = acc is null ? set.ToList() : Intersect(acc, set);
            if (acc.Count == 0)
            {
                return acc;
            }
        }

        return acc ?? [];
    }
}
