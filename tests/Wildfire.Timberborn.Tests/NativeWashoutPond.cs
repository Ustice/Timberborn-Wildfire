using System.Reflection;
using System.Runtime.CompilerServices;
using static Wildfire.Timberborn.Tests.NativeSoilFixture;

namespace Wildfire.Timberborn.Tests;

// Publish through the real thread-safe map. We supply the settled columns
// and tick gate. The game owns column indexing, reads and publication.
internal sealed class NativeWashoutPond
{
    private readonly Array _columns;
    internal object Map { get; } = NativeUniformWaterMap.Create(Native, 64, 64, 0, 0, 0);
    internal object Index => Field(Map, "_mapIndexService");

    internal NativeWashoutPond()
    {
        var clock = DispatchProxy.Create(T("TickSystem.ITickableSingletonService"), typeof(WaterColumnTickProbe));
        var storage = New("TickSystem.TickOnlyArrayService", clock);
        var simulator = RuntimeHelpers.GetUninitializedObject(T("WaterSystem.WaterSimulator"));
        int count = (int)Field(Map, "_verticalStride");
        Array Install(string field, Type element)
        {
            var type = T("TickSystem.TickOnlyArray`1").MakeGenericType(element);
            var array = Activator.CreateInstance(type, count, storage)!;
            Set(simulator, field, array);
            return (Array)Field(array, "_array");
        }

        Array.Fill((byte[])Install("_columnCounts", typeof(byte)), (byte)1);
        _columns = Install("_waterColumns", T("WaterSystem.WaterColumn"));
        var dry = New("WaterSystem.WaterColumn", 0, 8);
        for (int i = 0; i < count; i++) _columns.SetValue(dry, i);
        Install("_outflows", T("WaterSystem.ColumnOutflows"));
        Set(simulator, "<MaxColumnCount>k__BackingField", 1);
        Set(simulator, "<AnyColumnChanged>k__BackingField", true);
        Set(Map, "_waterSimulator", simulator);
        var flow = New("WaterSystem.FlowVectorCalculator", Index);
        Call(flow, "Load");
        Set(Map, "_flowVectorCalculator", flow);
    }

    private int ColumnIndex(int cell) => (int)Call(Index, "CellToIndex", Vector(cell % 64, cell / 64));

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
