using Wildfire.Core;

namespace Wildfire.Timberborn.Runtime;

public readonly record struct TimberbornImportedFieldTarget(
    int CellIndex,
    int X,
    int Y,
    int Z,
    WildfireMaterialClass MaterialClass,
    uint CompanionTargetId,
    ushort InitialCell,
    byte SoilContamination = 0);
