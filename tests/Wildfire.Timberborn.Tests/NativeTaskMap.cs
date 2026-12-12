using System.IO.Compression;
using static Wildfire.Timberborn.Tests.NativeSoilFixture;
using static Wildfire.Timberborn.Tests.NativeTaskConfiguration;

namespace Wildfire.Timberborn.Tests;

internal sealed class NativeTaskMap
{
    internal readonly int Stride, Top;
    internal readonly object Size, Indices, Specs, Time;
    internal readonly int[] Cells;

    internal NativeTaskMap(int width, int rows, string system, string name)
    {
        using var zip = ZipFile.OpenRead(Path.Combine(Native.ManagedPath, "../StreamingAssets/Modding/Blueprints.zip"));
        var spec = ReadSpec(zip, name, $"Timberborn.{system}.{name}Spec");
        var tick = ReadSpec(zip, "TickTime", "Timberborn.TickSystem.TickTimeSpec");
        var time = Proxy("TickSystem.ITickService", method => method.Name == "get_TickIntervalInSeconds"
            ? Get(tick, "TickIntervalInSeconds") : throw new NotSupportedException(method.Name));
        var specs = Proxy("BlueprintSystem.ISpecService", method => method.Name == "GetSingleSpec" && method.ReturnType.IsInstanceOfType(spec)
            ? spec : throw new NotSupportedException(method.Name));
        var size = New("MapStateSystem.MapSize", null, null);
        Set(size, "_mapSizeSpec", ReadSpec(zip, "MapSize", "Timberborn.MapStateSystem.MapSizeSpec"));
        Call(size, "Initialize", Vector(width, rows));
        var indices = New("MapIndexSystem.MapIndexService", size);
        Call(indices, "Load");
        Stride = (int)Get(indices, "VerticalStride");
        Top = (int)Get(Get(indices, "TotalSize"), "z");
        Cells = Enumerable.Range(0, width * rows).Select(i => (int)Call(indices, "CellToIndex", Vector(i % width, i / width))).ToArray();
        (Size, Indices, Specs, Time) = (size, indices, specs, time);
    }
}
