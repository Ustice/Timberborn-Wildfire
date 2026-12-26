using Timberborn.Navigation;
using Timberborn.CharacterMovementSystem;
using Timberborn.BlockSystem;
using Timberborn.TerrainSystem;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.Compatibility;
using Wildfire.Timberborn.Runtime;

namespace Wildfire.Timberborn.FireSafety;

public sealed record FireFieldObservation(int Width, int Height, int Depth,
    IReadOnlyList<ushort> Cells, IReadOnlyList<uint> TransportFields)
{
    // A burn roll can consume the last fuel band and still report flame for
    // that step. The cell stays dangerous but has nothing left to extinguish.
    internal bool CanSuppress(int index)
    {
        if (index < 0 || index >= Cells.Count) return false;
        return PackedCell.HasBurningFuel(Cells[index]);
    }
}

/// <summary>Shared field observation and movement safety. The simulator remains authoritative.</summary>
public sealed partial class FireSafetyField
{
    internal bool Initializing => _runtime.IsWildfireEnabled() &&
        _runtime.InitializationState is TimberbornRuntimeInitializationState.Unloaded or
            TimberbornRuntimeInitializationState.WaitingForWorld or TimberbornRuntimeInitializationState.Initializing;
    public bool ResponseEnabled => _runtime.FireResponseEnabled;
    private readonly TimberbornFireRuntime _runtime;
    private readonly INavigationService _navigation;
    private readonly List<PathCorner> _path = new();
    private readonly VerticalAccess _vertical;
    public FireSafetyField(TimberbornFireRuntime runtime, INavigationService navigation,
        ITerrainService terrain, IBlockService blocks)
    {
        _runtime = runtime;
        _navigation = navigation;
        _vertical = new(terrain, blocks);
    }

    internal bool ClearDrop(Vector3 fire, Vector3 footing)
    {
        for (int level = (int)fire.y + 1; level <= (int)footing.y; level++)
            if (!OpenAbove(fire, level)) return false;
        return true;
    }

    internal bool OpenAbove(Vector3 fire, int level) =>
        _vertical.OpenAboveFire(new((int)fire.x, (int)fire.z, (int)fire.y), level);

    internal bool OnMesh(Vector3 point) => _navigation.IsOnNavMesh(point);

    public long Revision => _runtime.FireObservationRevision;
    public bool Ready => _runtime.FireResponseEnabled && ObservationAvailable;
    public bool ObservationAvailable => TryObserve(out _);
    internal bool TryObserve(out FireFieldObservation field) => _runtime.TryObserveFireField(out field);

    internal bool CanSuppress(int cellIndex) => TryObserve(out var field) && field.CanSuppress(cellIndex);

    public bool IsBurning(int cellIndex) => TryObserve(out var field) &&
        cellIndex >= 0 && cellIndex < field.Cells.Count && PackedCell.BurningLevel(field.Cells[cellIndex]) > 0;

    public bool SafeRoute(Vector3 start, Vector3 end, bool escaping = false) =>
        SafeDistance(start, end, escaping).HasValue;

    // A native carrier can use different entrances and different paths on
    // the two legs. Check both before reserving stock or starting a trip.
    internal bool SafeSupplyTrip(Vector3 start, Accessible source, Accessible destination, out WalkPoint? obstruction)
    {
        obstruction = null;
        if (!source.ValidAccessible || !destination.ValidAccessible || !TryObserve(out var field)) return false;
        if (!ClearLeg(field, start, source, out obstruction)) return false;
        var pickup = _path.Count == 0 ? start : _path[_path.Count - 1].Position;
        return ClearLeg(field, pickup, destination, out obstruction);
    }

    // An outdoor worker can be beside the door Navigator uses as the start.
    // Only allow an escape through danger if the worker is already in it.
    internal WalkPoint? EntryObstruction(Vector3 start, Vector3 position, Accessible entrance)
    {
        if (!ResponseEnabled || !entrance.ValidAccessible || !TryObserve(out var field)) return null;
        var hazards = Hazards(field);
        int risk = hazards.Risk(Point(start));
        if (risk < 0 || !FindLeg(start, entrance)) return null;
        if (risk >= 2 && hazards.Risk(Point(position)) is >= 0 and < 2) return Point(start);

        // A clear way out needs no intervention. A second hazard farther
        // along the same road can still block the idle walk.
        CheckInstalledPath(field, start, _path, escaping: true, out var blocked);
        return blocked;
    }

    private bool ClearLeg(FireFieldObservation field, Vector3 from, Accessible to, out WalkPoint? blocked)
    {
        blocked = null;
        return FindLeg(from, to) && CheckInstalledPath(field, from, _path, false, out blocked);
    }

    private bool FindLeg(Vector3 from, Accessible to)
    {
        _path.Clear();
        CountPathQuery();
        return to.FindPathUnlimitedRange(from, _path, out _);
    }

    // Candidate throwing stops are exact tile centers. Skip missing floors
    // before asking the native pathfinder to build a route to each height.
    internal double? ThrowingDistance(Vector3 start, Vector3 stop, out Blockage? obstruction)
    {
        obstruction = null;
        if (!_navigation.IsOnNavMesh(stop) || !TryObserve(out var field)) return null;
        return Distance(Hazards(field), start, stop, false, out obstruction);
    }

    internal double? SafeDistance(Vector3 start, Vector3 end, bool escaping = false)
    {
        if (!TryObserve(out var field)) return null;
        return Distance(Hazards(field), start, end, escaping, out _);
    }

    private double? Distance(WalkHazards hazards, Vector3 start, Vector3 end, bool escaping, out Blockage? blockage)
    {
        blockage = null;
        if (hazards.Risk(Point(end)) is < 0 or >= 2 || escaping && hazards.Risk(Point(start)) < 0) return null;
        var walk = new FireWalk(hazards, Point(start), escaping);
        // A normal trip cannot leave unsafe footing. Avoid constructing a
        // native path to every candidate while the worker needs to retreat.
        if (!escaping && !walk.CanStop) return null;
        _path.Clear();
        CountPathQuery();
        if (!_navigation.FindPath(start, end, _path)) return null;
        var last = _path.Count == 0 ? start : _path[_path.Count - 1].Position;
        if (!_navigation.InStoppingProximity(last, end)) return null;
        var previous = start;
        for (int i = 0; i <= _path.Count; ++i)
        {
            var next = i == _path.Count ? end : _path[i].Position;
            if (!walk.Advance(Point(next)))
            {
                if (walk.Obstruction is { } center)
                    blockage = new Blockage(center, next - previous);
                return null;
            }
            previous = next;
        }
        return walk.CanStop ? walk.Distance : null;
    }

    // Begin at the worker's actual position. A new hazard behind the
    // worker should not force a fresh route through an already passed turn.
    internal bool SafeRemainingPath(Vector3 start, PathFollower follower, bool escaping) =>
        TryObserve(out var field) && CheckRemainingPath(field, start, follower, escaping);

    internal static bool CheckRemainingPath(FireFieldObservation field, Vector3 start, PathFollower follower, bool escaping)
    {
        if (NativeWalkProgress.Instance.Read(follower) is not { } route || route.Next == route.Path.Count)
            return false;
        var walk = new FireWalk(Hazards(field), Point(start), escaping);
        for (int i = route.Next; i < route.Path.Count; ++i)
            if (!walk.Advance(Point(route.Path[i].Position))) return false;
        return walk.CanStop;
    }

    public bool SafeInstalledPath(Vector3 start, IEnumerable<PathCorner> path, bool escaping) =>
        TryObserve(out var field) && CheckInstalledPath(field, start, path, escaping, out _);

    internal static bool CheckInstalledPath(FireFieldObservation field, Vector3 start,
        IEnumerable<PathCorner> path, bool escaping, out WalkPoint? obstruction)
    {
        obstruction = null;
        var walk = new FireWalk(Hazards(field), Point(start), escaping);
        foreach (var corner in path)
        {
            if (walk.Advance(Point(corner.Position))) continue;
            obstruction = walk.Obstruction;
            return false;
        }
        return walk.CanStop;
    }

    internal static WalkPoint Point(Vector3 point) => new(point.x, point.z, point.y);

    internal static WalkHazards Hazards(FireFieldObservation field) =>
        new(new FireGrid(field.Width, field.Height, field.Depth), field.Cells, field.TransportFields);

    public bool SafePosition(Vector3 position) =>
        TryObserve(out var field) && Hazards(field).Risk(Point(position)) is >= 0 and < 2;

    internal bool AtSafeEndpoint(Vector3 actualPosition, Vector3 endpoint) =>
        SafePosition(actualPosition) && _navigation.InStoppingProximity(actualPosition, endpoint);

    public bool TryRetreat(Vector3 start, IEnumerable<Vector3> preferredAccesses, out Vector3 end)
    {
        foreach (var access in preferredAccesses)
            if (SafeRoute(start, access, escaping: true)) { end = access; return true; }
        foreach (var offset in RetreatOffsets)
        {
            var candidate = start + offset;
            if (SafeRoute(start, candidate, escaping: true)) { end = candidate; return true; }
        }
        end = default;
        return false;
    }

    private static readonly Vector3[] RetreatOffsets = { new(1,0,0), new(-1,0,0), new(0,0,1), new(0,0,-1), new(2,0,0), new(-2,0,0), new(0,0,2), new(0,0,-2) };
}
