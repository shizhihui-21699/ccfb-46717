namespace TidalWindow.Core.Domain;

/// <summary>
/// 一条潮位序列（某个潮站或某个浅点的专属预报）。
/// 构造时自动按时间升序排序；不允许重复时刻。
/// </summary>
public sealed class TideSeries
{
    private readonly TideSample[] _samples;

    public TideSeries(string id, IEnumerable<TideSample> samples)
    {
        Id = id;
        _samples = samples.OrderBy(s => s.At).ToArray();
        if (_samples.Length < 2)
        {
            throw new ArgumentException($"潮位序列 {id} 至少需要 2 个潮位点。", nameof(samples));
        }

        for (var i = 1; i < _samples.Length; i++)
        {
            if (_samples[i].At <= _samples[i - 1].At)
            {
                throw new ArgumentException(
                    $"潮位序列 {id} 存在重复或乱序时刻：{_samples[i - 1].At:O} / {_samples[i].At:O}。",
                    nameof(samples));
            }
        }
    }

    /// <summary>序列编号，与 <see cref="ShallowPoint.TideSeriesId"/> 对应。</summary>
    public string Id { get; }

    /// <summary>升序潮位点。</summary>
    public IReadOnlyList<TideSample> Samples => _samples;

    /// <summary>序列覆盖的最早时刻（不外推，早于该时刻一律判为数据不足）。</summary>
    public DateTimeOffset StartAt => _samples[0].At;

    /// <summary>序列覆盖的最晚时刻。</summary>
    public DateTimeOffset EndAt => _samples[^1].At;

    /// <summary>序列内出现的最高潮位（米）。诊断硬卡点时使用。</summary>
    public double MaxHeight => _samples.Max(s => s.HeightM);

    /// <summary>最高潮位出现的时刻（取第一个达到最大值的点）。</summary>
    public DateTimeOffset MaxHeightAt =>
        _samples.First(s => s.HeightM == MaxHeight).At;
}
