using Wildfire.Core;

namespace Wildfire.Timberborn.Beavers;

// The list can be reused. Each resident's cell indices belong to the
// published classification and must stay valid after this workspace clears.
internal sealed class ResidentSamples
{
    private readonly List<BeaverNeighborhood> _residents = new();
    private readonly HashSet<int> _indices = new();
    internal readonly Dictionary<int, VisualFieldReading> Samples = new();
    private int _skipped;

    internal void Collect(FireGrid grid, TimberbornBeaverPositionSnapshot positions)
    {
        _skipped = positions.SkippedNoPositionApiCount;
        BeaverNeighborhood.Collect(grid, positions, _residents);
    }

    // Only GPU inspection needs distinct, sorted requests.
    internal HashSet<int> DistinctCells()
    {
        foreach (var resident in _residents)
        {
            var cells = resident.CellIndices;
            for (int i = 0; i < cells.Count; i++) _indices.Add(cells[i]);
        }
        return _indices;
    }

    internal TimberbornBeaverFieldExposureSnapshot Snapshot(in SettledResidentField field = default)
    {
        var classifications = new TimberbornBeaverFieldExposureClassification[_residents.Count];
        for (int i = 0; i < classifications.Length; i++)
        {
            var resident = _residents[i];
            var cells = resident.CellIndices;
            var exposure = new NeighborhoodExposure();
            for (int j = 0; j < cells.Count; j++)
                if (TryRead(field, cells[j], out var sample))
                    exposure.Include(sample);
            classifications[i] = exposure.Classify(resident.Beaver, cells);
        }
        return TimberbornBeaverFieldExposureSnapshot.FromOwnedClassifications(
            sampledBeavers: classifications.Length,
            skippedNoPositionApi: _skipped,
            skippedBoundedSampling: 0,
            classifications);
    }

    private bool TryRead(in SettledResidentField field, int index, out VisualFieldReading sample)
    {
        if (!field.Available) return Samples.TryGetValue(index, out sample);
        sample = field.Read(index);
#if WILDFIRE_VERIFY_PROJECTION
        Samples.TryAdd(index, sample);
#endif
        return true;
    }

    internal void Clear()
    {
        _residents.Clear();
        _skipped = 0;
        _indices.Clear();
        Samples.Clear();
    }
}
