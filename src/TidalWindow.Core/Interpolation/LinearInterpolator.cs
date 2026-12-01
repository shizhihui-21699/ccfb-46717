namespace TidalWindow.Core.Interpolation;

/// <summary>
/// 分段线性插值。优点是简单、不会产生任何超实测范围的值；
/// 缺点是涨落潮转折点处导数不连续，且在节点稀疏时会低估平滑潮峰，
/// 因此只作为校核选项，默认使用 <see cref="PchipInterpolator"/>。
/// </summary>
public sealed class LinearInterpolator : ITideInterpolator
{
    private readonly double[] _x;
    private readonly double[] _y;

    public LinearInterpolator(IReadOnlyList<double> x, IReadOnlyList<double> y)
    {
        if (x.Count != y.Count || x.Count < 2)
        {
            throw new ArgumentException("线性插值至少需要两个等长节点序列。");
        }

        for (var i = 1; i < x.Count; i++)
        {
            if (x[i] <= x[i - 1])
            {
                throw new ArgumentException("插值节点横坐标必须严格升序。");
            }
        }

        _x = x.ToArray();
        _y = y.ToArray();
    }

    public double XMin => _x[0];

    public double XMax => _x[^1];

    public double Evaluate(double xValue)
    {
        if (xValue < XMin || xValue > XMax)
        {
            throw new ArgumentOutOfRangeException(
                nameof(xValue), xValue, "潮位节点覆盖范围之外不做外推。");
        }

        var i = FindSegment(xValue);
        var t = (xValue - _x[i]) / (_x[i + 1] - _x[i]);
        return _y[i] + t * (_y[i + 1] - _y[i]);
    }

    public IReadOnlyList<double> FindThresholdCrossings(double level)
    {
        var roots = new List<double>();
        for (var i = 0; i < _x.Length - 1; i++)
        {
            var y0 = _y[i] - level;
            var y1 = _y[i + 1] - level;

            if (Math.Abs(y0) < 1e-12)
            {
                roots.Add(_x[i]);
            }

            if (y0 == 0d || y0 * y1 >= 0d || Math.Abs(y1) < 1e-12)
            {
                // 同号、相切于段末（由下一段的段首分支处理）或段首已处理时跳过
                continue;
            }

            var t = y0 / (y0 - y1);
            roots.Add(_x[i] + t * (_x[i + 1] - _x[i]));
        }

        if (Math.Abs(_y[^1] - level) < 1e-12)
        {
            roots.Add(_x[^1]);
        }

        return roots;
    }

    private int FindSegment(double xValue)
    {
        if (xValue == XMax)
        {
            return _x.Length - 2;
        }

        var lo = 0;
        var hi = _x.Length - 2;
        while (lo < hi)
        {
            var mid = lo + ((hi - lo) >> 1);
            if (xValue <= _x[mid + 1])
            {
                hi = mid;
            }
            else
            {
                lo = mid + 1;
            }
        }

        return lo;
    }
}
