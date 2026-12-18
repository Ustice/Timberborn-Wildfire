namespace Wildfire.Timberborn.Mapping;

// The declaration capture fixes the slot order for an entire settled walk.
// A body refresh can preserve this order. A membership rebuild cannot.
internal sealed class LifecycleReadings
{
    private readonly TimberbornInventoryDeclarationCapture _order;
    private TimberbornRetainedBodyObservation[]? _rows;

    internal LifecycleReadings(TimberbornInventoryDeclarationCapture order)
    {
        _order = order;
        _rows = new TimberbornRetainedBodyObservation[order.Bodies.Count];
    }

    private TimberbornRetainedBodyObservation[] Rows =>
        _rows ?? throw new InvalidOperationException("Lifecycle readings already consumed.");

    internal void Record(int slot, TimberbornRetainedBodyObservation reading) => Rows[slot] = reading;

    internal void Forget(int slot) => Array.Clear(Rows, slot, 1);

    internal TimberbornRetainedBodyObservation[] Take(TimberbornInventoryDeclarationCapture order)
    {
        if (!ReferenceEquals(_order, order))
            throw new InvalidOperationException("Lifecycle readings no longer match the native declarations.");
        var rows = Rows;
        _rows = null;
        return rows;
    }
}
