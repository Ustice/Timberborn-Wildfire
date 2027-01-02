#if WILDFIRE_OBSERVE_CHANGES
using System.Diagnostics;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Timberborn.Runtime;

public sealed partial class TimberbornInitialWorldProjectionProvider
{
    internal TimberbornInitialEnvironmentCaptureProvider WaterProbe => _environment;
}

public sealed partial class TimberbornInitialEnvironmentCaptureProvider
{
    private sealed record Samples(Dictionary<int, float> Soil, List<TimberbornInitialLiquidContact> Wet) : IFuelMoisture
    {
        public IEnumerable<TimberbornInitialLiquidContact> ReadContacts(uint[]? targetIds) => Wet;
        public float SoilMoistureAt(int cell) => Soil[cell];
    }

    private TimberbornMaterialBaseline? _lastBaseline;
    private List<uint>? _lastSolid;
    private int _lastLiquidCount;

    // Observe inside the settled dispatch, after the authoritative plan has joined.
    // Nothing from these reads is applied to the world or retained by the simulator.
    internal void Compare(TimberbornInitialEnvironmentCapture field, FireSimSnapshot simulation,
        FireSimMaterialHandoffBatch? handoff, TimberbornMaterialBaseline before,
        TimberbornMaterialBaseline after, List<FireSimChange> planned)
    {
        var domain = ReadSettledDomain(simulation.Grid);
        if (!_reviewedFields || domain is null || !_terrainVerified ||
            _lastTerrain is not { } terrain || !ReferenceEquals(field, terrain.Capture) || field.OwnedDomain != domain)
            throw new InvalidOperationException("Water observation requires verified stock fields.");

        bool comparable = ReusedSurfaceIndices && ReferenceEquals(_lastSolid, terrain.Solid) &&
            ReferenceEquals(before, _lastBaseline);
        long start = Stopwatch.GetTimestamp();
        var requests = handoff?.Requests.ToDictionary(r => r.CellIndex);
        var soil = ReadDueSoil(simulation, requests, domain.TerrainGrid, terrain.Solid);
        long middle = Stopwatch.GetTimestamp();
        var wet = new List<TimberbornInitialLiquidContact>();
        bool same = ReadWater(simulation, requests, before, wet);
        long end = Stopwatch.GetTimestamp();

        var sparse = new List<FireSimChange>();
        TimberbornFloodContact.Append(sparse, new Samples(soil, wet), simulation, handoff);
        long plannedAt = Stopwatch.GetTimestamp();
        if (!planned.SequenceEqual(sparse))
            throw new InvalidOperationException("Sparse moisture commands differ from the accepted plan.");

        // Verify input identity, even for saturated fuel or a queued bucket that
        // hides an incorrect sample by producing the same final command.
        foreach (var pair in soil)
            if (pair.Value != field.SoilMoistureAt(pair.Key))
                throw new InvalidOperationException($"Sparse soil differs at cell {pair.Key}.");
        bool Relevant(int index) => requests is not null && requests.TryGetValue(index, out var move)
            ? move.Incoming.IsOwned : simulation.TargetIds[index] != 0;
        if (!wet.SequenceEqual(field.ReadContacts().Where(c => Relevant(c.CellIndex))))
            throw new InvalidOperationException("Sparse water differs from ordered live contacts.");
        if (comparable && same != before.Codes.SequenceEqual(after.Codes))
            throw new InvalidOperationException("Water scan disagrees with the full material change.");
        var serial = new List<FireSimChange>();
        TimberbornFloodContact.Append(serial, field, simulation, handoff);
        if (!planned.SequenceEqual(serial))
            throw new InvalidOperationException("Concurrent exchange differs from the serial plan.");

        // Seed the next comparison from the authoritative result, never from a prediction.
        _lastBaseline = after;
        _lastSolid = terrain.Solid;
        _lastLiquidCount = field.ReadContacts().Count(c => after.GetCell(c.CellIndex) != FireSimBaselineDefinition.OpenSoil);
        int arrivals = wet.Count(c => requests?.ContainsKey(c.CellIndex) == true);
        static long Us(long duration) => duration * 1_000_000 / Stopwatch.Frequency;
        UnityEngine.Debug.Log($"wildfire_water_probe tick={simulation.Tick + 1} comparable={(comparable ? 1 : 0)} changed={(comparable && !same ? 1 : 0)} soil={soil.Count} liquid={_lastLiquidCount} wet={wet.Count} arrivals={arrivals} pending={simulation.PendingChanges.Length} commands={planned.Count} soil_us={Us(middle - start)} water_us={Us(end - middle)} plan_us={Us(plannedAt - end)}");
    }

    private Dictionary<int, float> ReadDueSoil(FireSimSnapshot simulation,
        Dictionary<int, FireSimMaterialHandoffRequest>? requests, FireGrid terrain, List<uint> solid)
    {
        var soil = new Dictionary<int, float>();
        const int seconds = NativeFireClock.DryingSeconds;
        int first = PassiveDrying.FirstCell(simulation.Tick, seconds);
        for (int offset = 0; offset < seconds; offset++)
        for (int i = first + offset; i < simulation.Cells.Length; i += PassiveDrying.Interval)
        {
            if (simulation.TargetIds[i] == 0 || requests?.ContainsKey(i) == true) continue;
            var (x, y, z) = simulation.Grid.FromIndex(i);
            int horizontal = _indices.CellToIndex(new Vector2Int(x, y));
            float level = TerrainColumnBits.IsSurface(terrain, solid, x, y, z) &&
                _columns.TryGetIndexAtCeiling(horizontal, z, out int index) ? _moisture.SoilMoisture(index) : 0;
            soil.Add(i, level);
        }
        return soil;
    }

    private bool ReadWater(FireSimSnapshot simulation, Dictionary<int, FireSimMaterialHandoffRequest>? requests,
        TimberbornMaterialBaseline before, List<TimberbornInitialLiquidContact> wet)
    {
        var grid = simulation.Grid;
        int area = grid.Width * grid.Height;
        int stride = _indices.VerticalStride;
        var water = _water.WaterColumns.AsSpan;
        var counts = _water.ColumnCounts.AsSpan;
        int max = _water.MaxColumnCount;
        int remaining = _lastLiquidCount;
        bool matches = true;
        for (int y = 0; y < grid.Height; y++)
        {
            int row = _indices.CellToIndex(new Vector2Int(0, y));
            for (int x = 0; x < grid.Width; x++)
            {
                int h = row + x, count = counts[h], ceiling = 0;
                if ((uint)count > max) throw new InvalidOperationException("Invalid water column count.");
                for (int k = 0; k < count; k++)
                {
                    ref readonly var column = ref water[h + k * stride];
                    if (column.Floor == 0 && column.Ceiling == 0 && column.WaterDepth == 0 &&
                        column.Contamination == 0 && column.Overflow == 0) continue;
                    if (column.Floor < ceiling || column.Ceiling <= column.Floor || column.Ceiling > 255 ||
                        !Valid(column.WaterDepth) || !Valid(column.Contamination) || !Valid(column.Overflow))
                        throw new InvalidOperationException("Invalid water geometry or mixture.");
                    ceiling = column.Ceiling;
                    if (column.WaterDepth == 0) continue;
                    int end = Math.Min(ceiling, grid.Depth);
                    for (int z = column.Floor; z < end; z++)
                    {
                        double depth = (double)column.WaterDepth - (z - column.Floor);
                        if (depth <= 0) break;
                        int cell = x + y * grid.Width + z * area;
                        // Open soil wins over liquid. Count every other occupied
                        // layer, including trace films, to catch disappearing water.
                        var prior = before.GetCell(cell);
                        if (prior != FireSimBaselineDefinition.OpenSoil)
                        {
                            remaining--;
                            matches &= prior == (column.Contamination > 0
                                ? FireSimBaselineDefinition.Badwater : FireSimBaselineDefinition.Water);
                        }
                        bool owned = requests is not null && requests.TryGetValue(cell, out var move)
                            ? move.Incoming.IsOwned : simulation.TargetIds[cell] != 0;
                        if (owned) wet.Add(new(cell, column.Floor, ceiling, Math.Min(depth, 1d), column.Contamination));
                    }
                }
            }
        }
        return matches && remaining == 0;

        static bool Valid(float value) => value >= 0 && value < float.PositiveInfinity;
    }
}
#endif
