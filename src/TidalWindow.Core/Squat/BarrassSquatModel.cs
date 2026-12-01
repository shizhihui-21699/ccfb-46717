using TidalWindow.Core.Domain;

namespace TidalWindow.Core.Squat;

/// <summary>
/// Barrass 受限航道下坐公式（PIANC 推荐形式的常用变体）：
/// <code>
/// squat[m] = BlockageFactor × Cb / (1.08 − Cb) × (V[kn] / 30)²
/// </code>
/// 即 Barrass 原始式 <c>squat = K × Cb/(1.08−Cb) × V²/100</c>（V 单位为 m/s 量级的工程写法）
/// 在航速以节给定时的标准换算形式：10 节、Cb 0.85、K=1.5 时约 1.2 m，与实船观测同量级。
/// <list type="bullet">
/// <item>阻塞系数（blockage factor）K：开阔水域约 1.0，受限航道 1.0~2.0，
/// 航道越窄越浅取值越大，由站里按航道条件标定；</item>
/// <item>历史文献中也常见 V^2.08 的指数形式，实现里保留指数参数供本站标定。</item>
/// </list>
/// 参考：Barrass, C.B. (1981), Ship squat for masters and mates；PIANC MarCom WG II/31。
/// </summary>
public sealed class BarrassSquatModel : ISquatModel
{
    private const double ReferenceSpeedKnots = 30d;

    /// <param name="blockageFactor">阻塞系数 K，默认 1.5（典型受限航道）。</param>
    /// <param name="exponent">航速指数，默认 2.0（平方律），Barrass 1981 常用 2.08。</param>
    public BarrassSquatModel(double blockageFactor = 1.5d, double exponent = 2.0d)
    {
        if (blockageFactor <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(blockageFactor), "阻塞系数必须为正数。");
        }

        if (exponent <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(exponent), "航速指数必须为正数。");
        }

        BlockageFactor = blockageFactor;
        Exponent = exponent;
    }

    public string Name => $"Barrass(blockage={BlockageFactor:0.##}, exp={Exponent:0.##})";

    public double BlockageFactor { get; }

    public double Exponent { get; }

    public double CalculateSquatM(double speedKnots, Vessel vessel)
    {
        if (speedKnots <= 0)
        {
            return 0d;
        }

        var denominator = 1.08d - vessel.BlockCoefficient;
        if (denominator <= 0.05d)
        {
            throw new InvalidOperationException(
                $"方形系数 Cb={vessel.BlockCoefficient} 过大，Barrass 公式分母接近零，请检查船舶数据。");
        }

        var speedRatio = speedKnots / ReferenceSpeedKnots;
        return BlockageFactor
               * vessel.BlockCoefficient
               / denominator
               * Math.Pow(speedRatio, Exponent);
    }
}
