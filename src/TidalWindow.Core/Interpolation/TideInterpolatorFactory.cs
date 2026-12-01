using TidalWindow.Core.Domain;

namespace TidalWindow.Core.Interpolation;

/// <summary>插值方法选项。</summary>
public enum TideInterpolationMethod
{
    /// <summary>保形分段三次 Hermite 插值，默认，不产生过冲。</summary>
    Pchip,

    /// <summary>分段线性插值，供校核对比。</summary>
    Linear
}

/// <summary>
/// 把一条 <see cref="TideSeries"/> 包成可求值、可求阈值穿越点的插值器。
/// 内部统一把绝对时刻换算成“相对序列首点的小时数”，避开时区与 DateTime 精度问题。
/// </summary>
public static class TideInterpolatorFactory
{
    public static ITideInterpolator Create(TideSeries series, TideInterpolationMethod method)
    {
        var anchor = series.StartAt;
        var xs = series.Samples
            .Select(s => (s.At - anchor).TotalHours)
            .ToArray();
        var ys = series.Samples.Select(s => s.HeightM).ToArray();

        return method switch
        {
            TideInterpolationMethod.Pchip => new PchipInterpolator(xs, ys),
            TideInterpolationMethod.Linear => new LinearInterpolator(xs, ys),
            _ => throw new ArgumentOutOfRangeException(nameof(method), method, "未知的插值方法。")
        };
    }
}
