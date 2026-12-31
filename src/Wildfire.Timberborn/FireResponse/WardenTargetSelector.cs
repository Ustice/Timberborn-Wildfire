using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Timberborn.FireResponse;

public readonly record struct WardenTarget(int CellIndex, Vector3 Approach);

// The bank still has to connect both legs. A blocked preview from the
// workplace is useful only if a safe route through water can be proven.
internal readonly record struct VolunteerAim(int CellIndex, Vector3 Center, Vector3 Approach,
    BlockedApproach? Obstruction = null);

internal readonly record struct WardenDispatch(WardenResponseReason Reason, WardenTarget Target,
    DeliveryRoute Route, BlockedApproach? Obstruction)
{
    internal WardenDispatch(WardenResponseReason reason, BlockedApproach? obstruction = null)
        : this(reason, default, default, obstruction) { }

    internal WardenDispatch(WardenTarget target, DeliveryRoute route)
        : this(WardenResponseReason.None, target, route, null) { }
}

/// <summary>Warden coverage and approach selection over the shared safety observation.</summary>
public sealed class WardenTargetSelector
{
    public const int ResponseRange = 20;
    internal const int VerticalReach = 2;
    internal const int ThrowRadius = 2;
    private const float StoppingTolerance = .25f;
    private readonly FireSafetyField _field;
    // Several fire cells can use the same throwing position. Keep the
    // navigation result only for this one worker's synchronous search.
    private readonly Dictionary<Vector3, double?> _approachDistances = new();
    private readonly List<(Vector3 Stop, double LowerBound, int Order)> _stops = new(12);
    private IReadOnlyList<ushort>? _observedCells;
    private readonly List<(int Index, Vector3 Position)> _burning = new();
    public WardenTargetSelector(FireSafetyField field) => _field = field;

    public bool TryFindTarget(Vector3 start, Vector3 station, out WardenTarget target)
    {
        var dispatch = FindTarget(start, station);
        target = dispatch.Target;
        return dispatch.Reason == WardenResponseReason.None;
    }

    // The bank is chosen later. The volunteer's current position constrains
    // duty range but is not the start of the final walk.
    internal VolunteerAim? FindVolunteerAim(Vector3 start, Vector3 bell, int range, FireTargetSearch? search = null)
    {
        if (!_field.TryObserve(out var field)) return null;
        RefreshFireTargets(field);
        if (_burning.Count == 0) return null;
        _approachDistances.Clear();
        VolunteerAim? fallback = null;
        foreach (var fire in Nearby(start, bell, range, search))
        foreach (var stop in VolunteerStops(_field, fire.Position, start, range))
        {
            if (ApproachDistance(start, stop, out var blocked).HasValue)
                return new(fire.Index, fire.Position, stop);
            if (blocked is { } hit)
                fallback ??= new(fire.Index, fire.Position, stop, new(fire.Index, hit.Center));
        }
        return fallback;
    }

    // Compare direct walks first. Only a complete native path intercepted
    // by the field can nominate a stop for the single fallback search.
    internal WardenDispatch FindTarget(Vector3 start, Vector3 station, WardenApproaches? history = null)
    {
        if (!_field.TryObserve(out var field)) return new(WardenResponseReason.Unavailable);
        RefreshFireTargets(field);
        if (_burning.Count == 0) return new(WardenResponseReason.NoFire);
        _approachDistances.Clear();
        var reason = WardenResponseReason.OutOfRange;
        (Vector3 Fire, WardenDispatch Dispatch)? fallback = null;
        BlockedStop? obstructed = null;
        foreach (var fire in Nearby(start, station, ResponseRange, history?.Search))
        {
            // Cell centers are spaced one unit apart. Squared distance up to
            // three includes cells sharing a face, edge or corner.
            if (fallback is { } previous && (fire.Position - previous.Fire).sqrMagnitude > 3f) continue;
            reason = WardenResponseReason.NoSafeFire;
            if (SafeApproach(start, fire, history, ref obstructed) is not { } approach) continue;

            var dispatch = new WardenDispatch(new WardenTarget(fire.Index, approach), new(_field.Revision, approach, null));
            if (history?.JustSprayed(fire.Index, _field.Revision) == true)
            {
                // A neighbour may be reheating this cell. Keep its verified
                // approach in case none of the touching flames is reachable.
                fallback = (fire.Position, dispatch);
                continue;
            }
#if WILDFIRE_STAGE_TRACE
            if (fallback.HasValue)
                Debug.Log($"wildfire_warden_neighbour revision={_field.Revision} cell={fire.Index}");
#endif
            return dispatch;
        }
        if (fallback.HasValue) return fallback.Value.Dispatch;
        if (obstructed is not { } stop) return new(reason);
        if (_field.Bypass(field, start, stop.Target.Approach, stop.Hit) is { } bypass)
            return new(stop.Target, bypass);
        return new(reason, new(stop.Target.CellIndex, stop.Hit.Center));
    }

    private readonly record struct BlockedStop(WardenTarget Target, FireSafetyField.Blockage Hit);

    private double? ApproachDistance(Vector3 from, Vector3 approach, out FireSafetyField.Blockage? obstruction)
    {
        // The first visit already nominated this stop if eligible. Only
        // the distance is needed when another flame shares the same stop.
        obstruction = null;
        if (!_approachDistances.TryGetValue(approach, out var distance))
        {
            distance = _field.ThrowingDistance(from, approach, out obstruction);
            _approachDistances[approach] = distance;
        }
        return distance;
    }

    private Vector3? SafeApproach(Vector3 from, (int Index, Vector3 Position) fire, WardenApproaches? history,
        ref BlockedStop? obstructed)
    {
        // Keep the extra distance from flames even if a closer stop would
        // save a few steps. Only compare routes within one ring at a time.
        var column = new ThrowingColumn(_field, fire.Position);
        foreach (var ring in ApproachRings)
        {
            Vector3? best = null;
            double shortest = double.PositiveInfinity;
            foreach (var candidate in OrderedStops(from, column, ring))
            {
                // A path cannot beat a shorter straight line.
                if (candidate.LowerBound >= shortest) break;
                if (history?.Avoid(candidate.Stop, _field.Revision) == true) continue;
                double? path = ApproachDistance(from, candidate.Stop, out var obstruction);
                if (obstruction is { } hit) obstructed ??= new(new(fire.Index, candidate.Stop), hit);
                if (path is not double distance || distance >= shortest) continue;
                // A straight walk to the nearest stop settles this ring
                // without searching for decks higher up the fire column.
                if (distance <= candidate.LowerBound) return candidate.Stop;
                best = candidate.Stop;
                shortest = distance;
            }
            if (best.HasValue) return best;
        }
        return null;
    }

    private IEnumerable<(Vector3 Stop, double LowerBound)> OrderedStops(Vector3 from, ThrowingColumn column, Vector3[] ring)
    {
        var start = FireSafetyField.Point(from);
        var nearest = column.Nearest(from, ring);
        _stops.Clear();
        foreach (var stop in column.Stops(ring))
        {
            // Keep unsupported upper floors out of the Warden's distance sort.
            if (stop.y > column.FireHeight && !_field.OnMesh(stop)) continue;
            double bound = start.DistanceTo(FireSafetyField.Point(stop));
            if (stop.Equals(nearest)) yield return (stop, bound);
            else _stops.Add((stop, bound, _stops.Count));
        }
        _stops.Sort(static (a, b) =>
        {
            int byDistance = a.LowerBound.CompareTo(b.LowerBound);
            return byDistance != 0 ? byDistance : a.Order.CompareTo(b.Order);
        });
        foreach (var candidate in _stops) yield return (candidate.Stop, candidate.LowerBound);
    }

    // A volunteer can still defend the edge of a moving incident. Check the bell’s
    // coverage and the original departure radius separately, even after a pickup.
    internal bool TryRedirect(Vector3 from, Vector3 station, Vector3 origin, int range, out WardenTarget target)
    {
        target = default;
        if (!_field.TryObserve(out var field)) return false;
        RefreshFireTargets(field);
        _approachDistances.Clear();
        var walk = new VolunteerWalk(from);
        var redirect = new FireTargetSearch { Eligible = fire => HasStopInRange(fire, origin, range) };
        foreach (var fire in Nearby(from, station, range, redirect))
        foreach (var approach in VolunteerStops(_field, fire.Position, origin, range, walk))
        {
            if (!walk.TryShorten(ApproachDistance(from, approach, out _))) continue;
            target = new WardenTarget(fire.Index, approach);
            if (walk.AtStop) return true;
        }
        return walk.Found;
    }

    // The selected building can refresh every frame. Share the responder
    // list and recount only on a new cell plane or a different entrance.
    private readonly HashSet<int> _burningTiles = new();
    private (Vector3 Center, int Radius, ResponseFires Fires)? _survey;

    internal ResponseFires Survey(Vector3 center, int radius)
    {
        if (!_field.ResponseEnabled || !_field.TryObserve(out var field)) return default;
        RefreshFireTargets(field);
        if (_survey is { } previous && previous.Center.Equals(center) && previous.Radius == radius)
            return previous.Fires;
        _burningTiles.Clear();
        float best = float.PositiveInfinity;
        Vector3 nearest = default;
        int layer = field.Width * field.Height;
        foreach (var fire in _burning)
        {
            if (!InRange(fire.Position, center, radius)) continue;
            _burningTiles.Add(fire.Index % layer);
            float distance = (fire.Position - center).sqrMagnitude;
            if (distance >= best) continue;
            best = distance;
            nearest = fire.Position;
        }
        var result = new ResponseFires(_burningTiles.Count, nearest);
        _survey = (center, radius, result);
        return result;
    }

    // Reporting a fire in range does not imply there is a safe path to it.
    internal bool TryFindFireInRange(Vector3 station, int range, out int cellIndex)
    {
        cellIndex = -1;
        if (!_field.TryObserve(out var field)) return false;
        RefreshFireTargets(field);
        foreach (var fire in _burning)
        {
            if (!InRange(fire.Position, station, range)) continue;
            cellIndex = fire.Index;
            return true;
        }
        return false;
    }

    private static bool InRange(Vector3 point, Vector3 origin, int range) =>
        (point - origin).sqrMagnitude <= range * range;

    private IEnumerable<(int Index, Vector3 Position)> Nearby(Vector3 start, Vector3 station, int range,
        FireTargetSearch? search) =>
        (search ?? new FireTargetSearch()).Survey(_burning, start, station, _field.Revision, range);

    internal bool TryCenter(int cellIndex, out Vector3 center)
    {
        center = default;
        if (!_field.TryObserve(out var field) || cellIndex < 0 || cellIndex >= field.Cells.Count) return false;
        var coordinates = new FireGrid(field.Width, field.Height, field.Depth).FromIndex(cellIndex);
        center = new Vector3(coordinates.X + .5f, coordinates.Z, coordinates.Y + .5f);
        return true;
    }

    // Losing the original flame does not authorize a new route from a
    // displaced or unsafe stop. A replacement still needs a full path check.
    internal WardenDispatch RedirectFromStop(Vector3 position, WardenTarget previous,
        Vector3 station, WardenApproaches? history) =>
        _field.AtSafeEndpoint(position, previous.Approach)
            ? FindTarget(position, station, history)
            : new(WardenResponseReason.UnsafeRoute);

    // While travelling, plan from the destination. After arrival require
    // actual footing and reach as well, just as for a volunteer's throw.
    internal int ReplacementAtApproach(Vector3 station, WardenTarget previous, Vector3? standing)
    {
        var approach = previous.Approach;
        if (standing is { } position && !_field.AtSafeEndpoint(position, approach)) return -1;
        if (!_field.SafePosition(approach) || !_field.TryObserve(out var field)) return -1;
        return ClosestFlame(_field, field, station, ResponseRange, approach, standing ?? approach, previous.CellIndex);
    }

    internal static int ClosestFlame(FireSafetyField field, FireFieldObservation observation, Vector3 station, float range,
        Vector3 footing, Vector3 actual, int exclude = -1)
    {
        var grid = new FireGrid(observation.Width, observation.Height, observation.Depth);
        float best = float.PositiveInfinity;
        int chosen = -1;
        // Lower floors still have to be inside the station's response sphere.
        const int radius = ThrowRadius;
        int sx = (int)footing.x, sy = (int)footing.z, sz = (int)footing.y;
        int bottom = Math.Max(0, (int)MathF.Ceiling(station.y - range));
        for (int z = bottom; z <= Math.Min(grid.Depth - 1, sz + VerticalReach); z++)
        for (int y = Math.Max(0, sy - radius); y <= Math.Min(grid.Height - 1, sy + radius); y++)
        for (int x = Math.Max(0, sx - radius); x <= Math.Min(grid.Width - 1, sx + radius); x++)
        {
            int index = grid.ToIndex(x, y, z);
            if (index == exclude || !observation.CanSuppress(index)) continue;
            var center = new Vector3(x + .5f, z, y + .5f);
            float distance = (center - actual).sqrMagnitude;
            if (distance >= best || (center - station).sqrMagnitude > range * range ||
                !InReach(center, footing) || !InReach(center, actual) || !field.ClearDrop(center, footing)) continue;
            best = distance;
            chosen = index;
        }
        return chosen;
    }

    internal static bool InReach(Vector3 target, Vector3 position)
    {
        var difference = target - position;
        // Never pour straight through the floor under the responder.
        return float.IsFinite(difference.y) && difference.y <= VerticalReach + StoppingTolerance &&
            (difference.y >= -StoppingTolerance || (int)position.x != (int)target.x || (int)position.z != (int)target.z) &&
            difference.x * difference.x + difference.z * difference.z <= (ThrowRadius + StoppingTolerance) * (ThrowRadius + StoppingTolerance);
    }

    // A loaded runner gets one group of targets. Reserve it for fires with
    // at least one possible throwing stop inside the original duty sphere.
    // Test the level nearest work. A throw can go down any distance,
    // but only two levels up. Routes still need a real floor and clear drop.
    private static bool HasStopInRange(Vector3 fire, Vector3 origin, int range)
    {
        var level = new Vector3(fire.x, MathF.Max(fire.y - VerticalReach, MathF.Round(origin.y)), fire.z);
        foreach (var ring in ApproachRings)
        foreach (var offset in ring)
            if (InRange(level + offset, origin, range)) return true;
        return false;
    }

    // Duty range stays centered on the workplace. For a loaded volunteer
    // the shortest safe walk so far also limits the remaining search.
    internal static IEnumerable<Vector3> VolunteerStops(FireSafetyField field, Vector3 fire, Vector3 origin,
        int range, VolunteerWalk? walk = null)
    {
        if (walk?.CanImproveAtOrAbove(fire, (int)fire.y - VerticalReach) == false) yield break;
        var column = new ThrowingColumn(field, fire, origin.y + range);
        foreach (var ring in ApproachRings)
        foreach (var stop in column.Stops(ring, walk))
            if (InRange(stop, origin, range) && (walk is null || walk.CanImprove(stop))) yield return stop;
    }

    internal sealed class VolunteerWalk
    {
        private readonly Vector3 _from;
        private double _shortest = double.PositiveInfinity;

        internal VolunteerWalk(Vector3 from) => _from = from;
        internal bool Found => double.IsFinite(_shortest);
        internal bool AtStop => _shortest == 0;

        internal bool TryShorten(double? distance)
        {
            if (distance is not double length || length >= _shortest) return false;
            _shortest = length;
            return true;
        }

        internal bool CanImprove(Vector3 stop) => (stop - _from).sqrMagnitude < _shortest * _shortest;

        // The square spanning all three rings extends upward to the sky.
        // Its nearest point bounds every remaining walk, even from a high deck.
        // Ties keep the earlier stop.
        internal bool CanImproveAtOrAbove(Vector3 fire, int level)
        {
            if (!Found) return true;
            return CanImprove(new Vector3(
                Math.Clamp(_from.x, fire.x - ThrowRadius, fire.x + ThrowRadius),
                Math.Max(_from.y, level),
                Math.Clamp(_from.z, fire.z - ThrowRadius, fire.z + ThrowRadius)));
        }
    }

    // All three rings drop water through the same column. Share clearance
    // only within this search. The actual throw still checks the live roof.
    private sealed class ThrowingColumn
    {
        private readonly FireSafetyField _field;
        private readonly Vector3 _fire;
        private int _clearThrough;
        private float _highest;

        public ThrowingColumn(FireSafetyField field, Vector3 fire, float highest = float.PositiveInfinity)
        {
            _field = field;
            _fire = fire;
            _clearThrough = (int)fire.y;
            _highest = highest;
        }

        public float FireHeight => _fire.y;

        // The same offsets repeat on each floor. Pick the closest possible
        // floor, breaking half-level ties toward the fire as Stops does.
        // A roof, map edge or missing deck may keep this stop out entirely.
        public Vector3 Nearest(Vector3 from, Vector3[] ring)
        {
            double floor = from.y > _fire.y ? Math.Ceiling(from.y - .5) : Math.Floor(from.y + .5);
            var center = _fire;
            center.y = (float)Math.Max(Math.Max(0, _fire.y - VerticalReach), floor);
            var start = FireSafetyField.Point(from);
            var nearest = center + ring[0];
            double best = start.DistanceTo(FireSafetyField.Point(nearest));
            for (int i = 1; i < ring.Length; i++)
            {
                var stop = center + ring[i];
                double distance = start.DistanceTo(FireSafetyField.Point(stop));
                if (distance >= best) continue;
                nearest = stop;
                best = distance;
            }
            return nearest;
        }

        private bool OpenAbove(int level)
        {
            if (level > _highest) return false;
            if (level <= _clearThrough) return true;
            if (!_field.OpenAbove(_fire, level))
            {
                _highest = level - 1;
                return false;
            }
            _clearThrough = level;
            return true;
        }

        public IEnumerable<Vector3> Stops(Vector3[] ring, VolunteerWalk? walk = null)
        {
            for (int below = 0; below <= VerticalReach && below <= _fire.y; below++)
            foreach (var offset in ring)
                yield return _fire + offset - new Vector3(0, below, 0);

            if (!_field.TryObserve(out var observation)) yield break;
            for (int z = (int)_fire.y + 1; z < observation.Depth; z++)
            {
                if (walk?.CanImproveAtOrAbove(_fire, z) == false || !OpenAbove(z)) yield break;
                var level = new Vector3(_fire.x, z, _fire.z);
                foreach (var offset in ring)
                {
                    var stop = level + offset;
                    if (stop.x >= 0 && stop.x < observation.Width && stop.z >= 0 && stop.z < observation.Height)
                        yield return stop;
                }
            }
        }
    }

    private void RefreshFireTargets(FireFieldObservation field)
    {
        if (ReferenceEquals(_observedCells, field.Cells)) return;
        _observedCells = field.Cells;
        _survey = null;
        _burning.Clear();
        var grid = new FireGrid(field.Width, field.Height, field.Depth);
        for (int index = PackedCell.FindBurningFuel(field.Cells); index >= 0;
             index = PackedCell.FindBurningFuel(field.Cells, index + 1))
        {
            var coordinates = grid.FromIndex(index);
            _burning.Add((index, new Vector3(coordinates.X + .5f, coordinates.Z, coordinates.Y + .5f)));
        }
    }

    private static readonly Vector3[][] ApproachRings =
    {
        new Vector3[] { new(ThrowRadius, 0, 0), new(-ThrowRadius, 0, 0), new(0, 0, ThrowRadius), new(0, 0, -ThrowRadius) },
        new Vector3[] { new(1, 0, 1), new(-1, 0, 1), new(1, 0, -1), new(-1, 0, -1) },
        new Vector3[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back }
    };
}

// One worker remembers interrupted approaches and the last successful discharge.
// These transient hints never reserve a fire or change the shared field.
internal sealed class WardenApproaches
{
    internal FireTargetSearch Search { get; } = new();
    private const int RetryAfter = 16;
    private readonly Queue<(Vector3 Position, long Until)> _failed = new();
    private (int Cell, long Until)? _lastSpray;

    public void RecordSpray(int cell, long revision) => _lastSpray = (cell, revision + RetryAfter);

    public bool JustSprayed(int cell, long revision) =>
        _lastSpray is { } last && cell == last.Cell && revision < last.Until;

    // A native route can pass the preview but end short of its destination.
    public void Reject(Vector3 position, long revision)
    {
        Expire(revision);
        _failed.Enqueue((position, revision + RetryAfter));
    }

    public bool Avoid(Vector3 position, long revision)
    {
        Expire(revision);
        foreach (var failure in _failed)
            if (failure.Position.Equals(position)) return true;
        return false;
    }

    private void Expire(long revision)
    {
        while (_failed.Count > 0 && _failed.Peek().Until <= revision) _failed.Dequeue();
    }
}
