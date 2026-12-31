using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using Wildfire.Core;

namespace Wildfire.Timberborn.Tests;

public sealed partial class WardenElevatedTargetTests
{
    private sealed class Fixture
    {
        private readonly NativeManagedTestContext _native = NativeManagedTestContext.ProxyContracts;
        private readonly Assembly _mod;
        private readonly object _selector;
        private readonly object _safety;
        internal readonly int FireIndex;
        internal int? OtherDeck { get; init; }
        internal int MeshQueries;
        internal int TerrainQueries;
        internal int PathQueries;
        private readonly FireGrid _grid;
        private readonly ushort[] _cells;
        private readonly uint[] _air;
        internal Fixture(int? height, bool blockPaths = false, bool unsafeGround = false, bool partialPath = false,
            bool cornerFire = false, ushort? fireCell = null, (int X, int Y, int Z)? secondFire = null, bool spentFirst = false,
            (int X, int Z)? onlyStop = null, int deck = 1, int? roof = null, int rows = 9, int depth = 5)
        {
            _mod = _native.LoadMod();
            _grid = new FireGrid(9, rows, depth);
            _cells = new ushort[_grid.CellCount];
            _air = new uint[_grid.CellCount];
            FireIndex = _grid.ToIndex(4, 4, height ?? 1);
            if (height.HasValue) _cells[FireIndex] = fireCell ?? PackedCell.Pack(8, 10, 3, 0, 1, 4);
            if (cornerFire) _cells[_grid.ToIndex(2, 1, 1)] = _cells[FireIndex];
            if (secondFire is { } other) _cells[_grid.ToIndex(other.X, other.Y, other.Z)] = _cells[FireIndex];
            if (spentFirst) _cells[FireIndex] = PackedCell.Pack(0, 10, 3, 0, 1, 3);
            if (unsafeGround)
                for (int y = 2; y <= 6; y++)
                for (int x = 2; x <= 6; x++)
                    if (Math.Abs(x - 4) + Math.Abs(y - 4) is 1 or 2)
                        _cells[_grid.ToIndex(x, y, 1)] = PackedCell.Pack(1, 3, 0, 0, 1, 0);
            bool OnMesh(object p) => (Coordinate(p, "y") == deck || Coordinate(p, "y") == OtherDeck) && (onlyStop is not { } stop ||
                Coordinate(p, "x") == stop.X + .5f && Coordinate(p, "z") == stop.Z + .5f);
            var navigation = NativePersistenceProxy.Create(T("Timberborn.Navigation", "INavigationService"), (method, args) =>
            {
                if (method.Name == "IsOnNavMesh")
                {
                    MeshQueries++;
                    return OnMesh(args[0]!);
                }
                if (method.Name == "InStoppingProximity")
                    return new[] { "x", "y", "z" }.All(axis => Math.Abs(Coordinate(args[0]!, axis) - Coordinate(args[1]!, axis)) < .25f);
                if (method.Name != "FindPath") throw new NotSupportedException(method.Name);
                PathQueries++;
                if (blockPaths || !OnMesh(args[1]!)) return false;
                var path = (IList)args[2]!;
                path.Add(Activator.CreateInstance(T("Timberborn.Navigation", "PathCorner"), partialPath ? args[0] : args[1], 1f, 0));
                return true;
            });
            var runtime = RuntimeHelpers.GetUninitializedObject(Mod("Runtime.TimberbornFireRuntime"));
            var initialization = New("Runtime.TimberbornRuntimeInitialization");
            var store = NativePersistenceProxy.Create(Mod("Settings.IWildfireReleaseSettingsStore"),
                (method, _) => method.Name == "get_SourceName" ? "fixture" : method.ReturnType.GetMethod("Missing")!.Invoke(null, null));
            Set(runtime, "_releaseSettings", New("Settings.WildfireReleaseSettings", store));
            Set(runtime, "_resources", New("Resources.NativeResourceCoordinator"));
            Set(runtime, "<Initialization>k__BackingField", initialization);
            initialization.GetType().GetMethod("Load")!.Invoke(initialization, null);
            initialization.GetType().GetMethod("Update")!.Invoke(initialization,
                [(Func<FireGrid>)(() => _grid), (Func<bool>)(() => true), (Action<FireGrid>)(_ => { })]);
            var simulator = NativePersistenceProxy.Create(typeof(IGpuFireSimulator), (method, _) => method.Name switch
            {
                "get_Width" => _grid.Width, "get_Height" => _grid.Height, "get_Depth" => _grid.Depth,
                _ => throw new NotSupportedException(method.Name)
            });
            Set(runtime, "_fireSystem", New("Runtime.TimberbornFireSystem", simulator));
            Set(runtime, "_observedCellsReader", NativePersistenceProxy.Create(Mod("Simulation.ITimberbornCellFieldReader"), (_, _) => _cells));
            Set(runtime, "_observedTransportReader", NativePersistenceProxy.Create(Mod("Simulation.ITimberbornTransportFieldReader"), (_, _) => _air));
            var terrain = NativePersistenceProxy.Create(T("Timberborn.TerrainSystem", "ITerrainService"),
                (method, _) =>
                {
                    if (method.Name == "Underground") TerrainQueries++;
                    return method.Name == "Contains";
                });
            var blocks = NativePersistenceProxy.Create(T("Timberborn.BlockSystem", "IBlockService"),
                (method, args) => method.Name == "AnyObjectAt" && roof.HasValue &&
                    (int)args[0]!.GetType().GetProperty("z")!.GetValue(args[0])! == roof);
            _safety = New("FireSafety.FireSafetyField", runtime, navigation, terrain, blocks);
            _selector = New("FireResponse.WardenTargetSelector", _safety);
        }
        internal object? VolunteerAim(int range, float startZ = .5f) =>
            _selector.GetType().GetMethod("FindVolunteerAim", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(_selector, [Vector(4.5f, 1, startZ), Vector(4.5f, 1, 2.5f), range, null]);

        internal object? VolunteerApproach(int range, float startZ = .5f)
        {
            var aim = VolunteerAim(range, startZ);
            if (aim is null || aim.GetType().GetProperty("Obstruction")!.GetValue(aim) is not null) return null;
            return aim.GetType().GetProperty("Approach")!.GetValue(aim);
        }

        internal int Ignite(int x, int y, int z)
        {
            int index = _grid.ToIndex(x, y, z);
            _cells[index] = PackedCell.Pack(8, 10, 3, 0, 1, 4);
            return index;
        }

        internal bool Redirect(out object? target, float shoreZ = .5f, float bellZ = .5f,
            float workplaceZ = .5f, int floor = 1)
        {
            object Point(float z) => Vector(4.5f, floor, z);
            var method = _selector.GetType().GetMethod("TryRedirect", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(method);
            object?[] args = [Point(shoreZ), Point(bellZ), Point(workplaceZ), 16, null];
            bool found = (bool)method.Invoke(_selector, args)!;
            target = args[4];
            return found;
        }

        private object BucketTrip(object bank, int fire, object approach, bool authorized = true)
        {
            var pickup = New("FireBell.ShorePickup", null!, bank);
            return New("FireBell.BorrowedWaterTrip", null!, pickup, fire, approach, null!, (Func<bool>)(() => authorized));
        }

        internal bool StationaryThrow(bool distantBell = false, bool distantOrigin = false, float actualX = 2.5f,
            bool alreadyRerouted = false)
        {
            var footing = Vector(2.5f, 1, 4.5f);
            var bank = alreadyRerouted ? Vector(.5f, 1, .5f) : footing;
            var far = Vector(30, 1, 1);
            var trip = BucketTrip(bank, 0, alreadyRerouted ? footing : Vector(6.5f, 1, 4.5f));
            var type = trip.GetType();
            var rerouted = type.GetProperty("Rerouted", BindingFlags.Instance | BindingFlags.NonPublic)!;
            rerouted.SetValue(trip, alreadyRerouted);
            var chosen = type.GetMethod("AimFrom", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(trip, [_safety, distantOrigin ? far : bank, distantBell ? far : bank, footing, Vector(actualX, 1, 4.5f)]);
            if (chosen is null) return false;
            Assert.Equal(FireIndex, type.GetProperty("FireCell")!.GetValue(chosen));
            Assert.Equal(footing, type.GetProperty("Approach")!.GetValue(chosen));
            Assert.Equal(bank, type.GetProperty("PickupPoint", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(chosen));
            Assert.Equal(alreadyRerouted, rerouted.GetValue(chosen));
            return true;
        }

        internal int WardenReplacement(int x, int y, bool distantStation = false, float? actualX = null)
        {
            var station = distantStation ? Vector(30, 1, 1) : Vector(6.5f, 1, 6.5f);
            var approach = Vector(x + .5f, 1, y + .5f);
            var previous = New("FireResponse.WardenTarget", FireIndex, approach);
            return (int)_selector.GetType().GetMethod("ReplacementAtApproach", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(_selector, [station, previous, actualX.HasValue ? Vector(actualX.Value, 1, y + .5f) : null])!;
        }

        internal int RedirectFromStop(bool displaced = false, bool distantStation = false)
        {
            var stop = Vector(4.5f, 1, 2.5f);
            var standing = displaced ? Vector(4.5f, 1, 1.5f) : stop;
            var previous = New("FireResponse.WardenTarget", FireIndex, stop);
            var station = distantStation ? Vector(30, 1, 1) : Vector(6.5f, 1, 1.5f);
            var dispatch = _selector.GetType().GetMethod("RedirectFromStop", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(_selector, [standing, previous, station, null])!;
            if (Part(dispatch, "Reason").ToString() != "None") return -1;
            var target = Part(dispatch, "Target");
            Assert.NotEqual(stop, Part(target, "Approach"));
            Assert.Equal(Part(target, "Approach"), Part(Part(dispatch, "Route"), "End"));
            return (int)Part(target, "CellIndex");
        }

        internal bool KeepApproach(bool authorized = true, bool alreadyRerouted = false,
            bool distantBell = false, bool distantOrigin = false)
        {
            var approach = Vector(2.5f, 1, 4.5f);
            var origin = Vector(.5f, 1, .5f);
            var far = Vector(30, 1, 1);
            var trip = BucketTrip(origin, 0, approach, authorized);
            var type = trip.GetType();
            var rerouted = type.GetProperty("Rerouted", BindingFlags.Instance | BindingFlags.NonPublic)!;
            rerouted.SetValue(trip, alreadyRerouted);
            var next = type.GetMethod("KeepApproach", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(trip, [_safety, distantOrigin ? far : origin, distantBell ? far : origin]);
            if (next is null) return false;
            Assert.Equal(FireIndex, type.GetProperty("FireCell")!.GetValue(next));
            Assert.Equal(approach, type.GetProperty("Approach")!.GetValue(next));
            Assert.Equal(alreadyRerouted, rerouted.GetValue(next));
            return true;
        }

        internal void CoverRoad(int radius)
        {
            Array.Clear(_air);
            for (int x = 4 - radius; x <= 4 + radius; x++)
                _air[_grid.ToIndex(x, 2, 2)] = new WildfireTransportFieldState(0, 3, 0, 0, 0, false).Pack();
        }

        internal bool DispatchAcrossRoad(out object? bend)
        {
            var start = Vector(4.5f, 1, .5f);
            var dispatch = Dispatch(start, start, null);
            var reason = Part(dispatch, "Reason").ToString();
            var route = Part(dispatch, "Route");
            var type = route.GetType();
            bend = type.GetProperty("Via")!.GetValue(route);
            if (reason == "NoSafeFire") return false;
            Assert.Equal("None", reason);
            var target = Part(dispatch, "Target");
            Assert.Equal(FireIndex, target.GetType().GetProperty("CellIndex")!.GetValue(target));
            Assert.Equal(target.GetType().GetProperty("Approach")!.GetValue(target), type.GetProperty("End")!.GetValue(route));
            return true;
        }

        internal object? RouteBucket(object? trip = null, bool resume = false)
        {
            var start = Vector(4.5f, 1, .5f);
            trip ??= BucketTrip(start, FireIndex, Vector(4.5f, 1, 6.5f));
            const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
            var bend = trip.GetType().GetProperty("Bypass", hidden)!.GetValue(trip);
            return trip.GetType().GetMethod(resume ? "ResumeBypass" : "Reroute", hidden)!
                .Invoke(trip, resume ? [_safety, start, start, bend] : [_safety, start, start]);
        }

        internal object? Reroute(bool authorized = true, bool extinguished = false, bool outOfRange = false)
        {
            var start = Vector(4.5f, 1, .5f);
            var trip = BucketTrip(start, extinguished ? 0 : FireIndex, Vector(6.5f, 1, 4.5f), authorized);
            return trip.GetType().GetMethod("AlternateApproach", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(trip, [_safety, outOfRange ? Vector(23, 1, 1) : start, start]);
        }

        internal object? RerouteAgain(object trip) => trip.GetType()
            .GetMethod("AlternateApproach", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(trip, [_safety, Vector(4.5f, 1, .5f), Vector(4.5f, 1, .5f)]);

        internal bool RouteTo(float x, float z) => (bool)_safety.GetType().GetMethod("SafeRoute")!
            .Invoke(_safety, [Vector(1.5f, 1, 1.5f), Vector(x, 1, z), false])!;

        internal int ChosenCell(object? history = null)
        {
            Assert.Equal("None", Reason(1.5f, history, out var target));
            return (int)target!.GetType().GetProperty("CellIndex")!.GetValue(target)!;
        }

        internal object Sprayed(long age = 1)
        {
            var history = New("FireResponse.WardenApproaches");
            history.GetType().GetMethod("RecordSpray")!.Invoke(history, [FireIndex, -age]);
            return history;
        }

        internal object FailedApproach(object target)
        {
            var history = New("FireResponse.WardenApproaches");
            var position = target.GetType().GetProperty("Approach")!.GetValue(target)!;
            history.GetType().GetMethod("Reject")!.Invoke(history, [position, 0L]);
            return history;
        }

        internal bool StillBlocked(object history, object target, long revision) =>
            (bool)history.GetType().GetMethod("Avoid")!.Invoke(history,
                [target.GetType().GetProperty("Approach")!.GetValue(target), revision])!;

        internal int Alarm(float stationX, int range)
        {
            var find = _selector.GetType().GetMethod("TryFindFireInRange", BindingFlags.Instance | BindingFlags.NonPublic)!;
            object?[] args = [Vector(stationX, 1, 4.5f), range, -1];
            bool found = (bool)find.Invoke(_selector, args)!;
            int index = (int)args[2]!;
            Assert.Equal(index >= 0, found);
            return index;
        }

        internal string Reason(float stationX) => Reason(stationX, null, out _);

        internal string Reason(float stationX, object? history, out object? target)
        {
            var dispatch = Dispatch(Vector(1.5f, 1, 1.5f), Vector(stationX, 1, 4.5f), history);
            target = Part(dispatch, "Target");
            return Part(dispatch, "Reason").ToString()!;
        }

        private object Dispatch(object start, object station, object? history) =>
            _selector.GetType().GetMethod("FindTarget", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(_selector, [start, station, history])!;

        private static object Part(object value, string property) =>
            value.GetType().GetProperty(property)!.GetValue(value)!;

        internal bool Find(out object? target, float startHeight = 1)
        {
            var start = Vector(1.5f, startHeight, 1.5f);
            object?[] args = [start, start, null];
            var found = (bool)_selector.GetType().GetMethod("TryFindTarget")!.Invoke(_selector, args)!;
            target = args[2];
            return found;
        }
        internal bool InReach(float x, float y, float z)
        {
            var type = _selector.GetType();
            object?[] args = [FireIndex, null];
            Assert.True((bool)type.GetMethod("TryCenter", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(_selector, args)!);
            return (bool)type.GetMethod("InReach", BindingFlags.Static | BindingFlags.NonPublic)!
                .Invoke(null, [args[1], Vector(x, y, z)])!;
        }
        internal float Coordinate(object vector, string name) => (float)vector.GetType().GetField(name)!.GetValue(vector)!;
        private Type T(string assembly, string name) => _native.LoadNative(assembly).GetType(assembly + "." + name)!;
        private Type Mod(string name) => _mod.GetType("Wildfire.Timberborn." + name)!;
        private object New(string name, params object?[] args) => Activator.CreateInstance(Mod(name), args)!;
        private object Vector(float x, float y, float z) => Activator.CreateInstance(
            _native.LoadNative("UnityEngine.CoreModule").GetType("UnityEngine.Vector3")!, x, y, z)!;
        private static void Set(object owner, string field, object value) => owner.GetType()
            .GetField(field, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!.SetValue(owner, value);
    }
}
