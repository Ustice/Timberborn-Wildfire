using System.Reflection;
using System.Runtime.CompilerServices;
using Wildfire.Core;
using static Wildfire.Timberborn.Tests.NativeSoilFixture;

namespace Wildfire.Timberborn.Tests;

// Publish through the real thread-safe map. We supply the settled columns
// and tick gate. The game owns column indexing, reads and publication.
internal sealed class NativeWashoutPond
{
    internal static readonly FireGrid Grid = new(64, 64, 8);
    private const int UpperFloor = 4;
    internal static readonly int River = Grid.ToIndex(17, 21, 0);
    internal static readonly int DryLedge = Grid.ToIndex(17, 21, 2);
    internal static readonly int UpperPool = Grid.ToIndex(17, 21, UpperFloor);

    private readonly Array _columns;
    private readonly int _stride;
    internal object Map { get; } = NativeUniformWaterMap.Create(Native, Grid.Width, Grid.Height, 0, 0, 0);
    internal object Index => Field(Map, "_mapIndexService");

    internal static NativeWashoutPond Stacked()
    {
        var pond = new NativeWashoutPond(stacked: true);
        pond.SetDepth(River, 1.5f);
        pond.SetDepth(UpperPool, .5f);
        return pond;
    }

    internal NativeWashoutPond() : this(stacked: false) { }

    private NativeWashoutPond(bool stacked)
    {
        var clock = DispatchProxy.Create(T("TickSystem.ITickableSingletonService"), typeof(WaterColumnTickProbe));
        var storage = New("TickSystem.TickOnlyArrayService", clock);
        var simulator = RuntimeHelpers.GetUninitializedObject(T("WaterSystem.WaterSimulator"));
        _stride = (int)Field(Map, "_verticalStride");
        int layers = stacked ? 2 : 1;
        Array Install(string field, Type element, int count)
        {
            var type = T("TickSystem.TickOnlyArray`1").MakeGenericType(element);
            var array = Activator.CreateInstance(type, count, storage)!;
            Set(simulator, field, array);
            return (Array)Field(array, "_array");
        }

        Array.Fill((byte[])Install("_columnCounts", typeof(byte), _stride), (byte)layers);
        _columns = Install("_waterColumns", T("WaterSystem.WaterColumn"), layers * _stride);
        var lower = New("WaterSystem.WaterColumn", 0, stacked ? UpperFloor - 1 : Grid.Depth);
        var upper = New("WaterSystem.WaterColumn", UpperFloor, Grid.Depth);
        for (int i = 0; i < _stride; i++)
        {
            _columns.SetValue(lower, i);
            if (stacked) _columns.SetValue(upper, i + _stride);
        }
        Install("_outflows", T("WaterSystem.ColumnOutflows"), layers * _stride);
        Set(simulator, "<MaxColumnCount>k__BackingField", layers);
        Set(simulator, "<AnyColumnChanged>k__BackingField", true);
        Set(Map, "_waterSimulator", simulator);
        var flow = New("WaterSystem.FlowVectorCalculator", Index);
        Call(flow, "Load");
        Set(Map, "_flowVectorCalculator", flow);
    }

    private int ColumnIndex(int cell)
    {
        var (x, y, z) = Grid.FromIndex(cell);
        int offset = _columns.Length > _stride && z >= UpperFloor ? _stride : 0;
        return (int)Call(Index, "CellToIndex", Vector(x, y)) + offset;
    }

    internal void SetDepth(int cell, float depth)
    {
        int index = ColumnIndex(cell);
        var column = _columns.GetValue(index)!;
        Set(column, "WaterDepth", depth);
        _columns.SetValue(column, index);
        Call(Map, "Tick");
    }

    internal float Read(int cell, string field) => (float)Field(_columns.GetValue(ColumnIndex(cell))!, field);
}
