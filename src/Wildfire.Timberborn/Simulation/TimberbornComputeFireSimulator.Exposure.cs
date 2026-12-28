using Wildfire.Core;

namespace Wildfire.Timberborn.Simulation;

public sealed partial class TimberbornComputeFireSimulator
{
    // Copy out IDs only. Never touch native needs while borrowing the field.
    internal void FindFlameContacts(uint tick, IReadOnlyList<TimberbornBeaverPositionSample> residents, List<Guid> contacts)
    {
        if (!_step.TryBorrowSettledField(this, tick, out var cells, out _)) return;
        for (int i = 0; i < residents.Count; i++)
        {
            var resident = residents[i];
            if (FlameExposure.Touching(Grid, cells, resident.X, resident.Y, resident.Z))
                contacts.Add(Guid.Parse(resident.BeaverId));
        }
    }

    // Read only during the current sample. Do not call back into the host
    // or the simulator while borrowing the committed planes.
    internal SettledResidentField ResidentField(FireGrid grid, uint tick) =>
        grid == Grid && _step.TryBorrowSettledField(this, tick, out var cells, out var transport)
            ? new(cells, transport, _parameters)
            : default;

    internal static VisualFieldReading ProjectReading(ushort cell, uint transport, in FireSimParameters parameters)
    {
        var air = WildfireTransportFieldState.Unpack(transport);
        var v = TimberbornVisualFieldProjection.Project(cell, air, parameters);
        return new TimberbornVisualFieldValues(v.x, v.y, v.z, v.w).Read(air);
    }
}

internal readonly ref struct SettledResidentField
{
    private readonly ReadOnlySpan<ushort> _cells;
    private readonly ReadOnlySpan<uint> _transport;
    private readonly FireSimParameters _parameters;

    internal SettledResidentField(ReadOnlySpan<ushort> cells, ReadOnlySpan<uint> transport,
        in FireSimParameters parameters)
    {
        _cells = cells;
        _transport = transport;
        _parameters = parameters;
    }

    internal bool Available => !_cells.IsEmpty;

    internal bool IsClear(int index) => _transport[index] == 0 &&
        PackedCell.BurningLevel(_cells[index]) == 0 && PackedCell.Heat(_cells[index]) == 0;

    internal VisualFieldReading Project(int index) =>
        TimberbornComputeFireSimulator.ProjectReading(_cells[index], _transport[index], _parameters);
}
