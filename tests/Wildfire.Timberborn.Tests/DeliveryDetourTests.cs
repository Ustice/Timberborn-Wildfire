using System.Collections;
using System.Reflection;
using Wildfire.Core;

namespace Wildfire.Timberborn.Tests;

public sealed class DeliveryDetourTests
{
    private readonly FireGrid _grid = new(13, 13, 4);
    private readonly NativeManagedTestContext _native = NativeManagedTestContext.ProxyContracts;
    private int _searches;
    private readonly uint[] _gas;
    private Func<int, int, bool> _onMesh = (_, _) => true;

    public DeliveryDetourTests() => _gas = new uint[_grid.CellCount];

    private void Smoke(int x, int y, byte density = 3, byte toxic = 0) =>
        _gas[_grid.ToIndex(x, y, 2)] = new WildfireTransportFieldState(0, density, toxic, 0, 0, false).Pack();

    [Theory]
    [InlineData(0, 0, false)]
    [InlineData(2, 0, false)]
    [InlineData(3, 0, true)]
    [InlineData(1, 1, true)]
    public void OnlyUnsafePathsTriggerTheExtraSearch(byte density, byte toxic, bool bypass)
    {
        Smoke(6, 6, density, toxic);
        Assert.True(Plan(out var via));
        Assert.Equal(bypass, via != null);
        Assert.InRange(_searches, bypass ? 2 : 1, bypass ? 19 : 1);
    }

    [Fact]
    public void MidTripPlanningChecksTheRemainingPathAgainstCurrentSmoke()
    {
        Smoke(6, 6, density: 2);
        Assert.True(Plan(out var direct));
        Assert.Null(direct);
        Assert.Equal(1, _searches);

        Smoke(6, 6);
        _searches = 0;
        Assert.True(Plan(out var bypass, x: 3.75f));
        Assert.NotNull(bypass);
        Assert.InRange(_searches, 2, 19);

        // A second shift cuts off every local crossing.
        for (int y = 0; y < _grid.Height; y++) Smoke(6, y);
        Assert.False(Plan(out var blocked, x: 4.5f, y: 5.5f));
        Assert.Null(blocked);

        Array.Clear(_gas);
        _searches = 0;
        Assert.True(Plan(out var clear, x: 4.5f, y: 5.5f));
        Assert.Null(clear);
        Assert.Equal(1, _searches);
    }

    [Fact]
    public void CannotJumpAcrossAContinuousPlume()
    {
        for (int y = 0; y < _grid.Height; y++) Smoke(6, y);
        Assert.False(Plan(out var via));
        Assert.Null(via);
        Assert.InRange(_searches, 2, 19);
    }

    [Fact]
    public void CannotCreateAWaypointOffTheMesh()
    {
        Smoke(6, 6);
        _onMesh = (_, _) => false;
        Assert.False(Plan(out _));
        Assert.Equal(1, _searches);
    }

    [Fact]
    public void AThreeTileSideLaneStillRequiresAnOpenMiddleAndThreeVerifiedLegs()
    {
        Smoke(6, 6);
        _onMesh = (x, y) => y == 5 && x is >= 5 and <= 7;
        Assert.True(Plan(out var via));
        Assert.NotNull(via);
        Assert.NotNull(Property(via, "Second"));
        Assert.Equal(4, _searches);

        _searches = 0;
        Smoke(6, 5, density: 1, toxic: 1);
        Assert.False(Plan(out _));
        Assert.Equal(1, _searches);
    }

    [Fact]
    public void HazardAtPlantBlocksEvenTheFirstQuery()
    {
        Smoke(11, 6);
        Assert.False(Plan(out _));
        Assert.Equal(0, _searches);
    }

    [Fact]
    public void LoadedWorkerBesidePlumeCanFinishWithOneBend()
    {
        Smoke(6, 6);
        Assert.True(Plan(out var via, 6.5f, 5.5f, 8.5f, 8.5f));
        Assert.NotNull(via);
        Assert.Null(via.GetType().GetProperty("Second")!.GetValue(via));
        Assert.Equal(3, _searches);
    }

    [Fact]
    public void ReservedReturnChecksEveryDirectEntranceBeforeTakingABend()
    {
        Smoke(6, 6);
        var route = ReturnRoute((11.5f, 6.5f), (1.5f, 9.5f));
        Assert.NotNull(route);
        Assert.Equal(2, _searches);
        Assert.Null(Property(route, "Via"));
        var end = Property(route, "End")!;
        Assert.Equal(9.5f, end.GetType().GetField("z")!.GetValue(end));
    }

    [Fact]
    public void ReservedReturnKeepsTheActualGoalAcrossBothBends()
    {
        Smoke(6, 6, 1, 1);
        var route = ReturnRoute((11.5f, 6.5f));
        Assert.NotNull(route);
        Assert.InRange(_searches, 2, 19);
        var end = Property(route, "End");
        for (int i = 0; i < 2; i++)
        {
            Assert.NotEqual(end, Property(route, "Current"));
            route = route.GetType().GetMethod("Next", Private)!.Invoke(route, null)!;
            Assert.Equal(end, Property(route, "End"));
        }
        Assert.Null(Property(route, "Via"));
        Assert.Equal(end, Property(route, "Current"));
    }

    [Fact]
    public void WaterCanOnlyBeDepositedAtTheStillOpenFinalEntrance()
    {
        Smoke(6, 6, 1, 1);
        var route = ReturnRoute((11.5f, 6.5f))!;
        var end = Property(route, "End")!;
        var bend = Property(route, "Current")!;
        bool FinalAccess(params object[] points)
        {
            var entrances = Array.CreateInstance(end.GetType(), points.Length);
            for (int i = 0; i < points.Length; i++) entrances.SetValue(points[i], i);
            return (bool)route.GetType().GetMethod("IsFinalAccess", Private)!.Invoke(route, [entrances])!;
        }

        while (Property(route, "Via") is not null)
        {
            Assert.False(FinalAccess(Property(route, "Current")!, end));
            route = route.GetType().GetMethod("Next", Private)!.Invoke(route, null)!;
        }
        Assert.False(FinalAccess());
        Assert.False(FinalAccess(bend));
        Assert.True(FinalAccess(bend, end));
    }

    [Fact]
    public void AnExposedCarrierCanEscapeDirectlyButCannotResetExposureAtABend()
    {
        Smoke(1, 6);
        Smoke(6, 6);
        Assert.Null(ReturnRoute((11.5f, 6.5f)));
        Assert.Equal(1, _searches);
        Assert.NotNull(ReturnRoute((3.5f, 6.5f)));
        Assert.Equal(2, _searches);
    }

    [Fact]
    public void BlockedReturnCannotSubstituteALocalRetreatForStorage()
    {
        for (int y = 0; y < _grid.Height; y++) Smoke(6, y);
        Assert.Null(ReturnRoute((11.5f, 6.5f), (11.5f, 7.5f)));
        Assert.InRange(_searches, 2, 20);
        Assert.Null(ReturnRoute());
    }

    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static object? Property(object obj, string name) =>
        obj.GetType().GetProperty(name, Private | BindingFlags.Public)!.GetValue(obj);

    private object? ReturnRoute(params (float X, float Y)[] ends)
    {
        var (safety, field, vector) = Fixture();
        object Position(float x, float y) => Activator.CreateInstance(vector, x, 1f, y)!;
        var accesses = Array.CreateInstance(vector, ends.Length);
        for (int i = 0; i < ends.Length; i++) accesses.SetValue(Position(ends[i].X, ends[i].Y), i);
        return safety.GetType().GetMethod("PlanReturn", Private)!
            .Invoke(safety, [field, Position(1.5f, 6.5f), accesses, 4L]);
    }

    private bool Plan(out object? via, float x = 1.5f, float y = 6.5f, float goalX = 11.5f, float goalY = 6.5f)
    {
        var (safety, field, vector) = Fixture();
        object?[] args = [field, Activator.CreateInstance(vector, x, 1f, y),
            Activator.CreateInstance(vector, goalX, 1f, goalY), null];
        bool ok = (bool)safety.GetType().GetMethod("PlanDelivery", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(safety, args)!;
        via = args[3];
        return ok;
    }

    private (object Safety, object Field, Type Vector) Fixture()
    {
        var mod = _native.LoadMod();
        Type Safety(string name) => mod.GetType("Wildfire.Timberborn.FireSafety." + name)!;
        var navigation = _native.LoadNative("Timberborn.Navigation");
        var vector = _native.LoadNative("UnityEngine.CoreModule").GetType("UnityEngine.Vector3")!;
        var nav = NativePersistenceProxy.Create(navigation.GetType("Timberborn.Navigation.INavigationService")!,
            (method, args) =>
            {
                if (method.Name == "InStoppingProximity") return args[0]!.Equals(args[1]);
                if (method.Name == "IsOnNavMesh")
                {
                    int Tile(string axis) => (int)(float)vector.GetField(axis)!.GetValue(args[0])!;
                    return _onMesh(Tile("x"), Tile("z"));
                }
                if (method.Name != "FindPath") throw new NotSupportedException(method.Name);
                ++_searches;
                ((IList)args[2]!).Add(Activator.CreateInstance(navigation.GetType("Timberborn.Navigation.PathCorner")!, args[1], 1f, 0));
                return true;
            });
        var safety = Activator.CreateInstance(Safety("FireSafetyField"), null, nav, null, null)!;
        var field = Activator.CreateInstance(Safety("FireFieldObservation"), _grid.Width, _grid.Height,
            _grid.Depth, new ushort[_grid.CellCount], _gas);
        return (safety, field!, vector);
    }
}
