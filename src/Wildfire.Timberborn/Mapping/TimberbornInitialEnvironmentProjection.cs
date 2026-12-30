using Wildfire.Core;

namespace Wildfire.Timberborn.Mapping;

public readonly record struct TimberbornInitialEnvironmentFields(byte Wetness, byte SoilContamination);
public readonly record struct TimberbornInitialLiquidContact(int CellIndex, int ColumnFloor, int ColumnCeiling,
    double OverlapDepth, float Contamination);

/// <summary>
/// Fixed initial mapping of copied native facts. Baseline material survives contributor changes;
/// initial fields are applied once at formation, never replayed when a contributor is removed.
/// </summary>
public sealed class TimberbornInitialEnvironmentProjection
{
    private const uint SoilMask = 7u << 25;

    private readonly PublishedRows<TimberbornInitialEnvironmentFields> _fields;
    private readonly Lazy<IReadOnlyList<TimberbornInitialLiquidContact>> _contacts;

    private TimberbornInitialEnvironmentProjection(TimberbornInitialEnvironmentCapture capture,
        TimberbornMaterialBaseline baseline, TimberbornInitialEnvironmentFields[] fields)
    {
        SourceCapture = capture;
        MaterialBaseline = baseline;
        _fields = new(fields);
        // Formation consumes wetness in column order. Only callers asking for
        // individual contacts need a second view in grid order.
        _contacts = new(() => new PublishedRows<TimberbornInitialLiquidContact>(
            capture.ReadContacts().OrderBy(contact => contact.CellIndex).ToArray()));
    }

    public TimberbornInitialEnvironmentCapture SourceCapture { get; }
    public TimberbornMaterialBaseline MaterialBaseline { get; }
    public IReadOnlyList<TimberbornInitialEnvironmentFields> InitialFields => _fields;
    public IReadOnlyList<TimberbornInitialLiquidContact> LiquidContacts => _contacts.Value;

    public static TimberbornInitialEnvironmentProjection Project(TimberbornInitialEnvironmentCapture capture)
    {
        if (capture is null) throw new ArgumentNullException(nameof(capture));
        var grid = capture.Grid;
        var baseline = TimberbornMaterialBaseline.FromEnvironment(capture);
        var fields = new TimberbornInitialEnvironmentFields[grid.CellCount];

        foreach (var sample in capture.SoilSurfaces)
        {
            fields[sample.CellIndex] = new(TimberbornTerrainAdapter.QuantizeSoilMoisture(sample.Moisture),
                TimberbornTerrainAdapter.QuantizeSoilContamination(sample.Contamination, sample.IsContaminated));
        }

        foreach (var contact in capture.ReadContacts())
        {
            int cell = contact.CellIndex;
            byte uptake = FloodContact.Uptake(contact.OverlapDepth);
            if (uptake > fields[cell].Wetness) fields[cell] = fields[cell] with { Wetness = uptake };
        }

        return new(capture, baseline, fields);
    }

    /// <summary>Copy initial ambient fields onto resolved material without changing material or ownership.</summary>
    public (ushort[] Cells, uint[] CompanionFields) OverlayInitialFields(FireGrid grid,
        ReadOnlySpan<ushort> materialCells, ReadOnlySpan<uint> companionFields)
    {
        if (grid != MaterialBaseline.Grid || materialCells.Length != grid.CellCount || companionFields.Length != grid.CellCount)
            throw new ArgumentException("Initial environment and both material arrays must describe the exact same grid.");
        var cells = materialCells.ToArray();
        var companions = companionFields.ToArray();
        ApplyInitialFields(cells, companions);
        return (cells, companions);
    }

    // Only newly allocated planes belong to formation. The public overlay
    // above keeps the caller's buffers independent.
    internal void ApplyInitialFields(Span<ushort> cells, Span<uint> companions)
    {
        var fields = _fields.Rows;
        for (int cell = 0; cell < fields.Length; cell++)
        {
            cells[cell] = PackedCell.SetWater(cells[cell], fields[cell].Wetness);
            companions[cell] = (companions[cell] & ~SoilMask) | ((uint)fields[cell].SoilContamination << 25);
        }
    }
}
