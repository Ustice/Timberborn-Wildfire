using System;
using Bindito.Core;
using Timberborn.GameSaveRuntimeSystem;
using Timberborn.MapIndexSystem;
using Timberborn.TickSystem;
using Timberborn.WaterSystem;
using Timberborn.WindSystem;
using UnityEngine;

namespace Wildfire.Research;

[Context("Game")]
public sealed class ChannelConfigurator : Configurator
{
    protected override void Configure() => Bind<ChannelProbe>().AsSingleton();
}

// Development-only mod for a disposable save. Obstacles exist only in water simulation.
// Keep normal saves and the Wildfire runtime outside this experiment.
public sealed class ChannelProbe(GameLoader loader, IThreadSafeWaterMap water, IWaterService service,
    MapIndexService map, WindService wind, ITickableSingletonService clock) : ITickableSingleton
{
    private readonly Vector3Int _low = new(15, 20, 4);
    private readonly Vector3Int _high = new(15, 20, 6);
    private int _tick;

    public void Tick()
    {
        if (_tick >= 65 || loader.LoadedSave?.SaveName != "QA-Wildfire85-Disposable") return;
        try
        {
            _tick++;
            Record();
            ApplyStimulus();
        }
        catch (Exception error)
        {
            _tick = 65;
            Debug.LogException(error);
        }
    }

    private void Record()
    {
        int count = 0, errors = 0;
        var columns = water.WaterColumns.AsSpan;
        foreach (int j in map.Indices2D)
        {
            for (int layer = 0; layer < water.ColumnCount(j); layer++)
            {
                var c = columns[j + layer * map.VerticalStride];
                if (c.Ceiling <= c.Floor) continue;
                count++;
                var pos = map.IndexToCoordinates(j, c.Floor);
                if (water.WaterDepth(pos) != c.WaterDepth || water.ColumnContamination(pos) != c.Contamination)
                    errors++;
            }
        }
        var w = wind.WindDirection;
        var header = $"W85 {_tick},{clock.ParalleTicklIsFinished},{clock.IsStartingParallelTick},{water.AnyColumnChanged},{count},{errors}";
        Debug.Log(FormattableString.Invariant($"{header},{Sample(_low)},{Sample(_high)},{w.x:R},{w.y:R},{wind.WindStrength:R}"));
    }

    private string Sample(Vector3Int v)
    {
        bool ok = water.TryGetColumnFloor(v, out int floor);
        return FormattableString.Invariant($"{floor},{water.ColumnCeiling(v)},{water.WaterDepth(v):R},{water.ColumnContamination(v):R},{water.CellIsUnderwater(v)},{ok}");
    }

    private void ApplyStimulus()
    {
        switch (_tick)
        {
            case 2:
                Enclose();
                service.AddHorizontalObstacle(_high);
                break;
            case 9: service.AddCleanWater(_high, .25f); break;
            case 17: service.RemoveHorizontalObstacle(_high); break;
            case 25: service.AddCleanWater(_low, 1.05f); break;
            case 33: service.RemoveCleanWater(_low, water.WaterDepth(_low)); break;
            case 41: service.AddHorizontalObstacle(_high); break;
            case 49: service.AddContaminatedWater(_high, .75f); break;
            case 57: service.RemoveHorizontalObstacle(_high); break;
        }
    }

    private void Enclose()
    {
        var sides = new[] { Vector3Int.left, Vector3Int.right, Vector3Int.up, Vector3Int.down };
        RequireDry(_low);
        foreach (var side in sides) RequireDry(_low + side);
        foreach (var side in sides)
            for (int z = 0; z < 5; z++)
                service.AddFullObstacle(_low + side + new Vector3Int(0, 0, z));
    }

    private void RequireDry(Vector3Int position)
    {
        var index = map.CellToIndex(new Vector2Int(position.x, position.y));
        if (!water.TryGetColumnFloor(position, out int floor) || floor != position.z ||
            water.ColumnCeiling(position) < position.z + 5 || water.WaterDepth(position) > 0 || water.ColumnCount(index) != 1)
            throw new InvalidOperationException("Expected a flat, dry five-cell cross at height 4.");
    }
}
