namespace TidalWindow.Core.Domain;

/// <summary>底质类型，决定富余水深查表的一行。</summary>
public enum SeabedType
{
    /// <summary>泥底。</summary>
    Mud,

    /// <summary>沙底。</summary>
    Sand,

    /// <summary>黏土底。</summary>
    Clay,

    /// <summary>岩石底。</summary>
    Rock,

    /// <summary>由站里在浅点上直接给固定值，不查表。</summary>
    Custom
}
