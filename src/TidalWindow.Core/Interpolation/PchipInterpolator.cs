namespace TidalWindow.Core.Interpolation;

/// <summary>
/// PCHIP（Piecewise Cubic Hermite Interpolating Polynomial，保形分段三次 Hermite 插值）。
/// <para>
/// 选它而不是普通三次样条的原因：三次样条的二阶导数连续，会在高、低潮附近越过
/// 实测潮峰/潮谷产生过冲（overshoot）——对乘潮窗口这等于把不存在的水深算进去，
/// 是直接的搁浅风险。PCHIP 通过 Fritsch–Carlson 单调性保持条件构造节点导数，
/// 在单调潮段上插值曲线也单调，峰谷不会超出实测节点包络，且 C¹ 连续，
/// 比线性插值更贴近真实平滑潮形。实现与 SciPy 的 PCHIP 端点处理一致。
/// </para>
/// 参考：Fritsch, F.N. &amp; Carlson, R.E. (1980), Monotone Piecewise Cubic Interpolation.
/// </summary>
public sealed class PchipInterpolator : ITideInterpolator
{
    private const double Tolerance = 1e-12;
    private const int BisectionMaxIterations = 100;

    private readonly double[] _x;
    private readonly double[] _y;
    private readonly double[] _h;   // 段长
    private readonly double[] _d;   // 段间割线斜率
    private readonly double[] _m;   // 节点导数（PCHIP 构造结果）

    public PchipInterpolator(IReadOnlyList<double> x, IReadOnlyList<double> y)
    {
        if (x.Count != y.Count || x.Count < 2)
        {
            throw new ArgumentException("PCHIP 插值至少需要两个等长节点序列。");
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
        var n = _x.Length;

        _h = new double[n - 1];
        _d = new double[n - 1];
        for (var i = 0; i < n - 1; i++)
        {
            _h[i] = _x[i + 1] - _x[i];
            _d[i] = (_y[i + 1] - _y[i]) / _h[i];
        }

        _m = new double[n];
        BuildInteriorDerivatives();
        BuildEndpointDerivatives();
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
        var t = (xValue - _x[i]) / _h[i];
        return EvaluateSegment(i, t);
    }

    public IReadOnlyList<double> FindThresholdCrossings(double level)
    {
        var roots = new List<double>();

        for (var i = 0; i < _h.Length; i++)
        {
            // 段内以局部参数 t∈[0,1] 表示：g(t) = p(t) − level
            // 先用 p'(t)=0 的驻点把区间切成单调子区间，再逐段二分求根，
            // 这样不依赖整段单调性也能找到多次穿越的全部根。
            var critical = FindCriticalPointsInUnitInterval(i);
            var bounds = new List<double> { 0d };
            bounds.AddRange(critical);
            bounds.Add(1d);

            for (var k = 0; k < bounds.Count - 1; k++)
            {
                var tA = bounds[k];
                var tB = bounds[k + 1];
                var gA = EvaluateSegment(i, tA) - level;
                var gB = EvaluateSegment(i, tB) - level;

                if (Math.Abs(gA) <= Tolerance)
                {
                    roots.Add(ToGlobalX(i, tA));
                    continue;
                }

                if (gA * gB > 0d)
                {
                    continue;
                }

                if (Math.Abs(gB) <= Tolerance)
                {
                    // 段末/驻点相切：记录一次；相邻段段首是同一个点，最后统一去重
                    roots.Add(ToGlobalX(i, tB));
                    continue;
                }

                // 二分求根（子区间内单调）
                var lo = tA;
                var hi = tB;
                var gLo = gA;
                for (var iter = 0; iter < BisectionMaxIterations; iter++)
                {
                    var mid = (lo + hi) / 2d;
                    var gMid = EvaluateSegment(i, mid) - level;
                    if (Math.Abs(gMid) <= Tolerance || (hi - lo) < 1e-12)
                    {
                        lo = mid;
                        break;
                    }

                    if (gLo * gMid <= 0d)
                    {
                        hi = mid;
                    }
                    else
                    {
                        lo = mid;
                        gLo = gMid;
                    }
                }

                roots.Add(ToGlobalX(i, lo));
            }
        }

        return Dedupe(roots);
    }

    private void BuildInteriorDerivatives()
    {
        for (var k = 1; k < _m.Length - 1; k++)
        {
            var dPrev = _d[k - 1];
            var dNext = _d[k];

            if (dPrev * dNext <= 0d)
            {
                // 局部极值点：导数置零，保证不越过实测峰谷
                _m[k] = 0d;
                continue;
            }

            // 加权调和平均（Fritsch–Carlson 权重）
            var hPrev = _h[k - 1];
            var hNext = _h[k];
            var w1 = 2d * hNext + hPrev;
            var w2 = hNext + 2d * hPrev;
            _m[k] = (w1 + w2) / (w1 / dPrev + w2 / dNext);
        }
    }

    private void BuildEndpointDerivatives()
    {
        // 非中心三点公式（与 SciPy PCHIP 一致）
        var h0 = _h[0];
        var h1 = _h[1];
        _m[0] = ((2d * h0 + h1) * _d[0] - h0 * _d[1]) / (h0 + h1);

        var hLast = _h[^1];
        var hPrev = _h[^2];
        _m[^1] = ((2d * hLast + hPrev) * _d[^1] - hLast * _d[^2]) / (hLast + hPrev);

        // 端点单调性守卫：导数方向与首段割线不一致则置零；
        // 相邻段反向且端点导数过大时，限制到 3 倍割线斜率
        GuardEndpoint(0, _d[0], _d[1]);
        GuardEndpoint(_m.Length - 1, _d[^1], _d[^2]);
    }

    private void GuardEndpoint(int index, double dEdge, double dNeighbor)
    {
        if (Math.Sign(_m[index]) != Math.Sign(dEdge))
        {
            _m[index] = 0d;
        }
        else if (dEdge * dNeighbor < 0d && Math.Abs(_m[index]) > 3d * Math.Abs(dEdge))
        {
            _m[index] = 3d * dEdge;
        }
    }

    /// <summary>段 i 内局部三次多项式 p(t)，t∈[0,1]。</summary>
    private double EvaluateSegment(int i, double t)
    {
        var m0 = _m[i];
        var m1 = _m[i + 1];
        var delta = _d[i];
        var h = _h[i];

        var a = h * m0;
        var b = h * (3d * delta - 2d * m0 - m1);
        var c = h * (m0 + m1 - 2d * delta);

        return _y[i] + (a * t) + (b * t * t) + (c * t * t * t);
    }

    /// <summary>求 p'(t)=0 在 (0,1) 内的全部根（升序）。</summary>
    private List<double> FindCriticalPointsInUnitInterval(int i)
    {
        var m0 = _m[i];
        var m1 = _m[i + 1];
        var delta = _d[i];
        var h = _h[i];

        var a = h * m0;                                  // p'(t) = a + 2bt + 3ct²
        var b = h * (3d * delta - 2d * m0 - m1);
        var c = h * (m0 + m1 - 2d * delta);

        var result = new List<double>();
        const double eps = 1e-14;

        if (Math.Abs(c) <= eps)
        {
            if (Math.Abs(b) > eps)
            {
                var t = -a / (2d * b);
                if (t is > 0d and < 1d)
                {
                    result.Add(t);
                }
            }

            return result;
        }

        var discriminant = (2d * b) * (2d * b) - 4d * (3d * c) * a;
        if (discriminant < 0d)
        {
            return result;
        }

        var sqrtQ = Math.Sqrt(Math.Max(0d, discriminant));
        var t1 = (-2d * b - sqrtQ) / (6d * c);
        var t2 = (-2d * b + sqrtQ) / (6d * c);

        if (t1 is > 0d and < 1d)
        {
            result.Add(t1);
        }

        if (t2 is > 0d and < 1d && Math.Abs(t2 - t1) > 1e-10)
        {
            result.Add(t2);
        }

        result.Sort();
        return result;
    }

    private double ToGlobalX(int segment, double t) => _x[segment] + t * _h[segment];

    private static IReadOnlyList<double> Dedupe(List<double> roots)
    {
        if (roots.Count <= 1)
        {
            return roots;
        }

        roots.Sort();
        var result = new List<double> { roots[0] };
        foreach (var r in roots.Skip(1))
        {
            if (Math.Abs(r - result[^1]) > 1e-9)
            {
                result.Add(r);
            }
        }

        return result;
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
