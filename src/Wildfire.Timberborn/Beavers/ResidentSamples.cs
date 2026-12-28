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
            {
                int index = cells[j];
                if (field.Available) exposure.Include(ReadSettled(field, index));
                else if (Samples.TryGetValue(index, out var sample)) exposure.Include(sample);
            }
            classifications[i] = exposure.Classify(resident.Beaver, cells);
        }
        return TimberbornBeaverFieldExposureSnapshot.FromOwnedClassifications(
            sampledBeavers: classifications.Length,
            skippedNoPositionApi: _skipped,
            skippedBoundedSampling: 0,
            classifications);
    }

    // Neighbors often share a plume. Project each active cell only once.
    // Clear cells still count, but need no lookup in a player build.
    internal VisualFieldReading ReadSettled(in SettledResidentField field, int index)
    {
        if (field.IsClear(index))
        {
#if WILDFIRE_VERIFY_PROJECTION
            Samples.TryAdd(index, default);
#endif
            return default;
        }
        if (Samples.TryGetValue(index, out var sample)) return sample;
        sample = field.Project(index);
        Samples.Add(index, sample);
        return sample;
    }

    internal void Clear()
    {
        _residents.Clear();
        _skipped = 0;
        _indices.Clear();
        Samples.Clear();
    }
}
