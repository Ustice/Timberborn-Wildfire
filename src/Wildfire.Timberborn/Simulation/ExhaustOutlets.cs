using Wildfire.Core;

namespace Wildfire.Timberborn.Simulation;

// Keep only outlet positions until the guarded plan supplies both field
// planes. A save or a queued edit can invalidate the earlier settled read.
internal sealed class ExhaustOutlets
{
    private readonly List<int> _cells = new();

    internal void Add(int index) => _cells.Add(index);
    internal void Clear() => _cells.Clear();

    internal void Offer(FireSimStepCoordinator step, FireSimSnapshot field)
    {
        foreach (int index in _cells)
            step.OfferExhaust(index, field.Cells[index], WildfireTransportFieldState.Unpack(field.TransportFields[index]));
        _cells.Clear();
    }
}
