using Timberborn.TickSystem;
using Timberborn.WaterSystem;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Timberborn.Ash;

/// <summary>Liquid contact at ash cells. Irrigation moisture and carried-water wetness are not flooding.</summary>
public sealed class TimberbornAshWaterContactProvider
{
    private readonly int _nativeThread = Environment.CurrentManagedThreadId;
    private readonly IThreadSafeWaterMap _water;
    private readonly ITickableSingletonService _ticks;

    public TimberbornAshWaterContactProvider(IThreadSafeWaterMap water, ITickableSingletonService ticks)
    {
        _water = water;
        _ticks = ticks;
    }

    internal IReadOnlyDictionary<int, TimberbornAshWaterContact> Read(FireGrid grid, IEnumerable<int> ashCells)
    {
        RequireSettled();
        var contacts = new Dictionary<int, TimberbornAshWaterContact>();
        foreach (int cell in ashCells.Distinct())
        {
            var (x, y, z) = grid.FromIndex(cell);
            var position = new Vector3Int(x, y, z);
            if (!_water.CellIsUnderwater(position)) continue;
            float contamination = _water.ColumnContamination(position);
            if (!float.IsFinite(contamination) || contamination is < 0 or > 1)
                throw new InvalidOperationException("Ash water contact requires a finite native contamination fraction.");
            // Washout currently needs contact presence, not a conversion from volume to simulator wetness bands.
            contacts.Add(cell, new(cell, WaterLevel: 1, contamination > 0
                ? TimberbornAshWaterContactKind.BadwaterOrContaminatedWater
                : TimberbornAshWaterContactKind.CleanWater));
        }
        RequireSettled();
        return contacts;
    }

    private void RequireSettled()
    {
        if (Environment.CurrentManagedThreadId != _nativeThread || _ticks.IsStartingParallelTick || !_ticks.ParalleTicklIsFinished)
            throw new InvalidOperationException("Ash water contact requires the settled native water map.");
    }
}
