namespace Wildfire.Core;

// Grid coordinates use Z for height. A worker occupies the foot and head cells.
public readonly record struct WalkPoint(double X, double Y, double Z)
{
    public double DistanceTo(WalkPoint other)
    {
        double dx = X - other.X, dy = Y - other.Y, dz = Z - other.Z;
        return Math.Sqrt(dx * dx + dy * dy + dz * dz);
    }
}

public enum RouteHazard { Heat, Flames, Smoke, TaintedSmoke }

public readonly record struct RouteHazardSite(int X, int Y, int Z, RouteHazard Hazard);

public readonly struct WalkHazards
{
    private readonly FireGrid _grid;
    private readonly IReadOnlyList<ushort> _cells;
    private readonly IReadOnlyList<uint> _transport;
    private readonly int? _retreatFrom;

    public WalkHazards(FireGrid grid, IReadOnlyList<ushort> cells, IReadOnlyList<uint> transport)
    {
        _grid = grid;
        _cells = cells;
        _transport = transport;
        _retreatFrom = null;
    }

    private WalkHazards(WalkHazards field, int origin) : this(field._grid, field._cells, field._transport)
    {
        _retreatFrom = origin;
    }

    internal WalkHazards ForRetreat(WalkPoint start) => Risk(start) >= 2
        ? new(this, _grid.ToIndex((int)start.X, (int)start.Y, (int)start.Z)) : this;

    internal bool Contains(WalkPoint p) =>
        p.X >= 0 && p.X < _grid.Width && p.Y >= 0 && p.Y < _grid.Height && p.Z >= 0 && p.Z < _grid.Depth;

    public int Risk(WalkPoint p) => Contains(p) ? Risk((int)p.X, (int)p.Y, (int)p.Z) : -1;

    internal int Risk(int x, int y, int z)
    {
        if (_cells.Count != _grid.CellCount || _transport.Count != _grid.CellCount) return -1;
        int foot = _grid.ToIndex(x, y, z);
        int risk = CellRisk(foot, out _);
        return z + 1 < _grid.Depth ? Math.Max(risk, CellRisk(foot + _grid.Width * _grid.Height, out _)) : risk;
    }

    // The walker reports the rejected foot tile. A planner needs to see
    // which cell actually closed it, including smoke one floor higher.
    public RouteHazardSite? Inspect(WalkPoint foot)
    {
        if (!Contains(foot) || _cells.Count != _grid.CellCount || _transport.Count != _grid.CellCount) return null;
        int x = (int)foot.X, y = (int)foot.Y, z = (int)foot.Z;
        int risk = CellRisk(_grid.ToIndex(x, y, z), out var cause);
        if (z + 1 < _grid.Depth && CellRisk(_grid.ToIndex(x, y, z + 1), out var above) > Math.Max(1, risk))
            return new(x, y, z + 1, above);
        return risk >= 2 ? new(x, y, z, cause) : null;
    }

    private int CellRisk(int index, out RouteHazard cause)
    {
        var cell = _cells[index];
        WildfireTransportFieldState.ReadSmoke(_transport[index], out byte smoke, out byte contamination);
        int burning = PackedCell.BurningLevel(cell);
        int heat = burning * 4 + PackedCell.Heat(cell);
        if (_retreatFrom is { } origin)
        {
            // An idle beaver can cross a low heat pocket to get clear. Never
            // let a cool flame look like warm air, even above the path.
            if (burning > 0)
            {
                cause = RouteHazard.Flames;
                return index == origin || index == origin + _grid.Width * _grid.Height ? 16 : 17;
            }
            if (heat is >= 2 and <= 5) heat = 2;
        }
        int air = contamination > 0 ? 3 : smoke >= 3 ? 2 : 0;
        if (air > 0 && air >= heat)
        {
            cause = contamination > 0 ? RouteHazard.TaintedSmoke : RouteHazard.Smoke;
            return air;
        }
        cause = burning > 0 ? RouteHazard.Flames : RouteHazard.Heat;
        return heat;
    }
}

// One escape allowance for the entire walk, never renewed at a waypoint.
public struct RouteExposure
{
    private readonly int _limit;
    private readonly double _distance;
    public bool Safe { get; private set; }

    public RouteExposure(int initialRisk, bool escaping) : this(initialRisk, escaping, 1.5) { }

    internal RouteExposure(int initialRisk, bool escaping, double distance)
    {
        _distance = distance;
        _limit = escaping ? initialRisk : 1;
        Safe = initialRisk is >= 0 and < 2;
    }

    public bool Accept(double distance, int risk)
    {
        if (risk < 0 || _limit < 0) return false;
        if (risk < 2) return Safe = true;
        return risk <= LimitAt(distance);
    }

    internal readonly int LimitAt(double distance) => !Safe && distance <= _distance ? _limit : 1;
}

public struct FireWalk
{
    private readonly WalkHazards _field;
    private RouteExposure _exposure;
    private WalkPoint _from;
    private CornerEntry? _arrival;
    private bool _valid;
    public double Distance { get; private set; }
    // First rejected foot cell, including a dangerous neighbor on a diagonal.
    // Bad starts and invalid geometry do not identify a tile to bypass.
    public WalkPoint? Obstruction { get; private set; }
    public bool CanStop => _valid && _exposure.Safe;

    public FireWalk(WalkHazards field, WalkPoint start, bool escaping)
        : this(field, start, escaping, 1.5) { }

    // Evacuation may cross a wider patch of heat or smoke than an ordinary
    // work trip. The first clear tile still ends the allowance.
    public static FireWalk ForIdleRetreat(WalkHazards field, WalkPoint start) =>
        new(field.ForRetreat(start), start, true, 6);

    private FireWalk(WalkHazards field, WalkPoint start, bool escaping, double escapeDistance)
    {
        _field = field;
        _from = start;
        _arrival = null;
        int risk = field.Risk(start);
        _exposure = new RouteExposure(risk, escaping, escapeDistance);
        _valid = _exposure.Accept(0, risk);
        Obstruction = null;
        Distance = 0;
    }

    // Visit the occupied intervals in order. Test at each interval's exit
    // so even a short stay past the escape limit is caught.
    public bool Advance(WalkPoint to)
    {
        if (!_valid || !_field.Contains(to)) return _valid = false;
        var x = new Axis(_from.X, to.X);
        var y = new Axis(_from.Y, to.Y);
        var z = new Axis(_from.Z, to.Z);
        var arrival = _arrival;
        if (arrival is { } entry && to != _from)
        {
            _arrival = null;
            // With opposite signs only one horizontal axis crosses on departure.
            if (x.Step * y.Step < 0 && !CheckCorner(entry, x.FirstCell, y.FirstCell)) return _valid = false;
        }
        double length = _from.DistanceTo(to);
        while (true)
        {
            double next = Math.Min(x.Next, Math.Min(y.Next, z.Next));
            double exit = Distance + Math.Min(1, next) * length;
            int intervalRisk = _field.Risk(x.Cell, y.Cell, z.Cell);
            if (!_exposure.Accept(exit, intervalRisk))
            {
                if (intervalRisk >= 2) Obstruction = new WalkPoint(x.Cell + .5, y.Cell + .5, z.Cell);
                return _valid = false;
            }
            if (double.IsPositiveInfinity(next)) break;

            if (x.Next == next && y.Next == next)
            {
                // When both axes decrease, a climb can change floors at
                // the waypoint before either axis crosses on departure.
                var corner = next == 0 && arrival is { } prior && prior.X == x.Cell && prior.Y == y.Cell
                    ? prior : new CornerEntry(x.Cell, y.Cell, z.Cell, _exposure.LimitAt(exit));
                if (!CheckCorner(corner, x.Cell + x.Step, y.Cell + y.Step)) return _valid = false;
            }
            // Remember the approach whenever a diagonal reaches a grid
            // corner with at least one horizontal crossing still pending.
            else if (next == 1 && x.Step != 0 && y.Step != 0 && to.X == (int)to.X && to.Y == (int)to.Y)
                _arrival = new(x.Cell, y.Cell, z.Cell, _exposure.LimitAt(exit));
            x.Cross(next);
            y.Cross(next);
            z.Cross(next);
        }
        Distance += length;
        _from = to;
        return true;
    }

    private readonly record struct CornerEntry(int X, int Y, int Z, int Limit);

    // Only opposite cells cross the corner. A turn back stays on one side.
    private bool CheckCorner(CornerEntry from, int x, int y)
    {
        if (x == from.X || y == from.Y) return true;
        int acrossX = _field.Risk(x, from.Y, from.Z);
        int acrossY = _field.Risk(from.X, y, from.Z);
        if (Math.Max(acrossX, acrossY) <= from.Limit) return true;
        Obstruction = acrossX >= acrossY
            ? new WalkPoint(x + .5, from.Y + .5, from.Z)
            : new WalkPoint(from.X + .5, y + .5, from.Z);
        return false;
    }

    private struct Axis
    {
        private readonly double _origin;
        private readonly int _end;
        private readonly double _delta;
        public readonly int Step;
        public int Cell { get; private set; }
        public double Next { get; private set; }
        public int FirstCell => Next == 0 ? Cell + Step : Cell;

        public Axis(double start, double end)
        {
            _origin = start;
            _end = (int)end;
            _delta = end - start;
            Step = Math.Sign(_delta);
            Cell = (int)start;
            Next = double.PositiveInfinity;
            Next = Boundary();
        }

        // Recompute from the original coordinate, avoiding accumulated error
        // and extra crossings at a negative-direction integer endpoint.
        private double Boundary() => Cell == _end ? double.PositiveInfinity :
            (Cell + (Step > 0 ? 1 : 0) - _origin) / _delta;

        public void Cross(double time)
        {
            if (Next != time) return;
            Cell += Step;
            Next = Boundary();
        }
    }
}
