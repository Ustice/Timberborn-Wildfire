using Timberborn.InventorySystem;
using Timberborn.Persistence;
using Timberborn.WorldPersistence;

namespace Wildfire.Timberborn.Fertilizer;

public sealed partial class FertilizerExecutor
{
    private static readonly ComponentKey Key = new("Wildfire.FertilizerJob");
    private static readonly PropertyKey<int> PhaseKey = new("Phase");
    private static readonly PropertyKey<float> HoursKey = new("Hours");
    private static readonly PropertyKey<int> OrderCellKey = new("OrderCell");
    private static readonly PropertyKey<Inventory> SourceKey = new("Source");

    // Every loaded job must be reconciled on its first tick, including
    // interrupted pickups and legacy deliveries with no OrderCell key.
    private PendingRestore? _pendingRestore;
    private bool DeliveringDose => Phase is FertilizerJobPhase.Approaching or FertilizerJobPhase.Ready;

    public void Save(IEntitySaver saver)
    {
        _resources.ThrowIfSaveUnsafe();
        var state = saver.GetComponent(Key);
        state.Set(PhaseKey, (int)Phase);
        if (DeliveringDose)
        {
            if (DestinationToSave() is int cell) state.Set(OrderCellKey, cell);
            if (_elapsedHours > 0) state.Set(HoursKey, _elapsedHours);
        }
        if (_source is not null && _source) state.Set(SourceKey, _source, _references.Of<Inventory>());
    }

    // A missing key allows legacy recovery. A cancelled order must keep
    // its explicit -1 even when the player saves again before unpausing.
    private int? DestinationToSave()
    {
        if (_pendingRestore is { } saved) return saved.Destination?.Cell;
        return _target is { Order.IsCurrent: true } target ? target.CellIndex : -1;
    }

    public void Load(IEntityLoader loader)
    {
        var state = loader.GetComponent(Key);
        int phase = state.Get(PhaseKey);
        if (phase is < 0 or > (int)FertilizerJobPhase.Ending) throw new InvalidOperationException("Invalid fertilizer job phase.");
        float hours = state.Has(HoursKey) ? state.Get(HoursKey) : 0f;
        if (!float.IsFinite(hours) || hours < 0 || hours > JobHours)
            throw new InvalidOperationException("Invalid fertilizer job duration.");
        Phase = (FertilizerJobPhase)phase;
        _elapsedHours = hours;
        _source = null;
        if (state.Has(SourceKey)) state.GetObsoletable(SourceKey, _references.Of<Inventory>(), out _source);
        _target = null;
        int? cell = state.Has(OrderCellKey) ? state.Get(OrderCellKey) : null;
        _pendingRestore = Phase == FertilizerJobPhase.Idle ? null : new PendingRestore(cell);
    }

    // Native reservations expire at save/load. Hold the original seedbed
    // before other farmers get a turn, without moving or spending ash.
    public void PostLoadEntity()
    {
        if (!DeliveringDose || _pendingRestore?.Destination is not { } destination ||
            !_worker.Employed || !_satchel.Loaded ||
            _worker.Workplace.GetComponent<FertilizerDesignationWorkplaceBehavior>() is not { } work) return;
        _pendingRestore.HoldPlot(work.RestorePlanting(destination, _indices.TerrainSize));
    }

    private bool ResumeDelivery(PendingRestore saved)
    {
        // Reacquire synchronously under the full live job checks.
        saved.ReleasePlot();
        if (!DeliveringDose || saved.Destination?.Cell is < 0 ||
            !_field.Ready || !Eligible || !NoReservations || !_satchel.AvailableForOrder ||
            _worker.Workplace.GetComponent<FertilizerDesignationWorkplaceBehavior>() is not { } work)
            return false;
        _walk.Stop();
        if (!work.TryResume(this, saved.Destination?.Cell)) return false;
        _pendingRestore = null;
        return true;
    }

    private sealed class PendingRestore
    {
        private PlantingTrip? _plot;
        internal FertilizerOrders.SavedDestination? Destination { get; }

        internal PendingRestore(int? cell)
        {
            if (cell.HasValue) Destination = new(cell.Value);
        }

        internal void HoldPlot(PlantingTrip? plot)
        {
            _plot = plot;
            _plot?.Reserve();
        }

        internal void ReleasePlot()
        {
            _plot?.Release();
            _plot = null;
        }
    }
}
