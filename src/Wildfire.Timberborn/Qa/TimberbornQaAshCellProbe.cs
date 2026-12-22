namespace Wildfire.Timberborn.Qa;

public interface ITimberbornQaAshCellProbe
{
    TimberbornQaAshCellProbeResult InspectAshCell(int cellIndex);
}

public sealed record TimberbornQaAshCellProbeResult(
    int CellIndex,
    bool IsValid,
    int? X,
    int? Y,
    int? Z,
    uint? PackedTransport,
    byte? Steam,
    byte? Smoke,
    byte? SmokeContamination,
    byte? Ash,
    byte? AshContamination,
    bool Source,
    bool ReadModelPresent,
    int? ReadModelStrength,
    string? ReadModelQuality);

public sealed class NullTimberbornQaAshCellProbe : ITimberbornQaAshCellProbe
{
    public static readonly NullTimberbornQaAshCellProbe Instance = new();

    private NullTimberbornQaAshCellProbe()
    {
    }

    public TimberbornQaAshCellProbeResult InspectAshCell(int cellIndex)
    {
        return new TimberbornQaAshCellProbeResult(
            cellIndex,
            IsValid: false,
            X: null,
            Y: null,
            Z: null,
            PackedTransport: null,
            Steam: null,
            Smoke: null,
            SmokeContamination: null,
            Ash: null,
            AshContamination: null,
            Source: false,
            ReadModelPresent: false,
            ReadModelStrength: null,
            ReadModelQuality: null);
    }
}
