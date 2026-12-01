namespace TidalWindow.Core.Domain;

/// <summary>
/// 航道上的一个浅点（瓶颈点）。船从口门驶入，按 <see cref="DistanceFromEntranceNmi"/> 从小到大依次经过。
/// </summary>
/// <param name="Id">浅点编号，诊断信息里直接引用。</param>
/// <param name="Name">浅点名称（如“#3 浮筒附近浅点”）。</param>
/// <param name="ChartedDepthM">海图基准面下的水深（米）。</param>
/// <param name="DistanceFromEntranceNmi">距口门的航程（海里）。</param>
/// <param name="Seabed">底质。</param>
/// <param name="TideSeriesId">该点对应的潮位序列编号，不同浅点可挂不同潮站/预报序列。</param>
/// <param name="WaveAllowanceM">波浪富余（米），默认 0。</param>
/// <param name="UkcbOverrideM">
/// 底质富余水深的固定覆盖值（米）。非空时跳过“船型×底质”查表；
/// 底质取 <see cref="SeabedType.Custom"/> 时必须提供。
/// </param>
public sealed record ShallowPoint(
    string Id,
    string Name,
    double ChartedDepthM,
    double DistanceFromEntranceNmi,
    SeabedType Seabed,
    string TideSeriesId,
    double WaveAllowanceM = 0d,
    double? UkcbOverrideM = null);
