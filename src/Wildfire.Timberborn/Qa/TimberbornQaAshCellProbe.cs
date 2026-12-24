using Wildfire.Core;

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

    public TimberbornQaAshCellProbeResult InspectAshCell(int cellIndex) =>
        TimberbornQaAshCellProbe.Invalid(cellIndex);
}

internal static class TimberbornQaAshCellProbe
{
    internal static TimberbornQaAshCellProbeResult Inspect(TimberbornFireSystem? system,
        IReadOnlyDictionary<int, TimberbornAshFieldEntry> entries, int cellIndex)
    {
        if (system is not { IsInitialized: true }) return Invalid(cellIndex);
        var grid = system.RequireInitializedGrid();
        if ((uint)cellIndex >= grid.CellCount || ReadTransport(system, cellIndex) is not { } packed)
            return Invalid(cellIndex);

        var (x, y, z) = grid.FromIndex(cellIndex);
        var transport = WildfireTransportFieldState.Unpack(packed);
        bool found = entries.TryGetValue(cellIndex, out var entry);
        return new(cellIndex, true, x, y, z, packed,
            transport.Steam, transport.Smoke, transport.SmokeContamination,
            transport.Ash, transport.AshContamination, transport.Source,
            found, found ? entry.Strength : null, found ? entry.Quality.ToString() : null);
    }

    private static uint? ReadTransport(TimberbornFireSystem system, int cellIndex)
    {
        if (system.Simulator is ITimberbornTransportCellInspector inspector)
            return inspector.InspectTransportCell(cellIndex);

        var fields = system.CapturePersistentFireSimState()?.TransportFields;
        return fields is not null && cellIndex < fields.Count ? fields[cellIndex] : null;
    }

    internal static TimberbornQaAshCellProbeResult Invalid(int cellIndex) =>
        new(cellIndex, IsValid: false, X: null, Y: null, Z: null, PackedTransport: null,
            Steam: null, Smoke: null, SmokeContamination: null, Ash: null, AshContamination: null,
            Source: false, ReadModelPresent: false, ReadModelStrength: null, ReadModelQuality: null);
}
