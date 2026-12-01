using TidalWindow.Core.Domain;

namespace TidalWindow.Core.Ukc;

/// <summary>
/// 富余水深（UKC，Under Keel Clearance）基准表：船型 × 底质 → 最小富余（米）。
/// 默认值为沿海港口常用工程取值（仅缺省，站里应按本港规章覆盖）：
/// 泥底 0.30 / 沙底 0.40 / 黏土 0.50 / 岩石 0.60；
/// 油船在各底质上再上浮 0.10 m（污染风险等级更高）。
/// 浅点可通过 <see cref="ShallowPoint.UkcbOverrideM"/> 给固定值，绕过查表。
/// </summary>
public sealed class UkcTable
{
    private readonly Dictionary<(VesselType, SeabedType), double> _values;

    public UkcTable(IReadOnlyDictionary<(VesselType, SeabedType), double>? overrides = null)
    {
        _values = new Dictionary<(VesselType, SeabedType), double>
        {
            [(VesselType.BulkCarrier, SeabedType.Mud)] = 0.30,
            [(VesselType.BulkCarrier, SeabedType.Sand)] = 0.40,
            [(VesselType.BulkCarrier, SeabedType.Clay)] = 0.50,
            [(VesselType.BulkCarrier, SeabedType.Rock)] = 0.60,

            [(VesselType.Tanker, SeabedType.Mud)] = 0.40,
            [(VesselType.Tanker, SeabedType.Sand)] = 0.50,
            [(VesselType.Tanker, SeabedType.Clay)] = 0.60,
            [(VesselType.Tanker, SeabedType.Rock)] = 0.70,

            [(VesselType.Container, SeabedType.Mud)] = 0.30,
            [(VesselType.Container, SeabedType.Sand)] = 0.40,
            [(VesselType.Container, SeabedType.Clay)] = 0.50,
            [(VesselType.Container, SeabedType.Rock)] = 0.60,

            [(VesselType.GeneralCargo, SeabedType.Mud)] = 0.30,
            [(VesselType.GeneralCargo, SeabedType.Sand)] = 0.40,
            [(VesselType.GeneralCargo, SeabedType.Clay)] = 0.50,
            [(VesselType.GeneralCargo, SeabedType.Rock)] = 0.60
        };

        if (overrides is not null)
        {
            foreach (var pair in overrides)
            {
                if (pair.Value < 0)
                {
                    throw new ArgumentOutOfRangeException(nameof(overrides), "富余水深不能为负。");
                }

                _values[pair.Key] = pair.Value;
            }
        }
    }

    /// <summary>查某船型在某底质上的最小富余水深（米）。</summary>
    public double Get(VesselType vesselType, SeabedType seabed)
    {
        if (seabed == SeabedType.Custom)
        {
            throw new InvalidOperationException(
                "Custom 底质必须在浅点上通过 UkcbOverrideM 给固定富余值，不能查表。");
        }

        return _values[(vesselType, seabed)];
    }
}
