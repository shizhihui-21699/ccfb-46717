namespace TidalWindow.Core.Domain;

/// <summary>
/// 一个潮位点的潮位观测/预报值。时间用 <see cref="DateTimeOffset"/> 表达，
/// 各潮站序列时区可以不同，计算时只取相对时间差，不做时区假设。
/// </summary>
/// <param name="At">潮位时刻。</param>
/// <param name="HeightM">潮高（米，相对海图基准面，与浅点海图水深同一基准）。</param>
public readonly record struct TideSample(DateTimeOffset At, double HeightM);
