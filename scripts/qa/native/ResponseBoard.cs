using System.Runtime.Serialization;
using Timberborn.Navigation;
using Wildfire.Core;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.Resources;
using Wildfire.Timberborn.Runtime;
using Wildfire.Timberborn.Settings;
using Wildfire.Timberborn.Simulation;
using static Wildfire.Research.NativeBench;

namespace Wildfire.Research;

internal sealed class ResponseBoard : IGpuFireSimulator, ITimberbornCellFieldReader, ITimberbornTransportFieldReader, IWildfireReleaseSettingsStore
{
    internal static readonly FireGrid Grid = new(9, 9, 5);
    internal readonly ushort[] Cells = new ushort[Grid.CellCount];
    // The near fire is three levels above the road, just beyond reach.
    internal void LightHighShelf(bool eastbound)
    {
        for (int i = 0; i < 32; i++)
        {
            int x = eastbound ? i / 8 : i % 8;
            int y = eastbound ? i % 8 : i / 8;
            Cells[Grid.ToIndex(x, y, 4)] = PackedCell.Pack(8, 10, 3, 0, 1, 4);
        }
    }

    public int Width => Grid.Width;
    public int Height => Grid.Height;
    public int Depth => Grid.Depth;
    public IReadOnlyList<ushort> ReadFireCells() => Cells;
    internal readonly uint[] Air = new uint[Grid.CellCount];
    public IReadOnlyList<uint> ReadTransportFields() => Air;
    public string SourceName => "bench";
    public WildfireReleaseSettingReadResult ReadInt32(string key) => WildfireReleaseSettingReadResult.Missing();
    public void RegisterChange(FireSimChange change) => throw new NotSupportedException();
    public GpuFireStepResult Tick() => throw new NotSupportedException();
    public IDisposable Subscribe(IFireSimListener listener) => throw new NotSupportedException();

    internal FireSafetyField Field(NativeResourceCoordinator resources, INavigationService navigation = null,
        BenchWaterMap world = null)
    {
        navigation ??= (INavigationService)FormatterServices.GetUninitializedObject(typeof(INavigationService).Assembly
            .GetType("Timberborn.Navigation.NavigationService", true));
        world ??= new BenchWaterMap(new(9, 9, 5));
        return new FireSafetyField(Runtime(resources), navigation, world.Ground, world.Blocks);
    }

    internal TimberbornFireRuntime Runtime(NativeResourceCoordinator resources)
    {
        var runtime = Empty<TimberbornFireRuntime>();
        var init = new TimberbornRuntimeInitialization();
        init.Load();
        init.Update(() => Grid, () => true, _ => { });
        Set(runtime, "<Initialization>k__BackingField", init);
        Set(runtime, "_releaseSettings", new WildfireReleaseSettings(this));
        Set(runtime, "_resources", resources);
        Set(runtime, "_fireSystem", new TimberbornFireSystem(this));
        Set(runtime, "_observedCellsReader", this);
        Set(runtime, "_observedTransportReader", this);
        return runtime;
    }
}
