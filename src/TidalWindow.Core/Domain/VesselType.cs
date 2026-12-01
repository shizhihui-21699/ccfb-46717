namespace TidalWindow.Core.Domain;

/// <summary>船型，与底质共同决定富余水深基准值。</summary>
public enum VesselType
{
    /// <summary>散货船。</summary>
    BulkCarrier,

    /// <summary>油船。</summary>
    Tanker,

    /// <summary>集装箱船。</summary>
    Container,

    /// <summary>杂货船。</summary>
    GeneralCargo
}
