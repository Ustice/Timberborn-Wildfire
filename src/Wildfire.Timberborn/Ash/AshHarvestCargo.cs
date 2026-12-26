using Timberborn.Carrying;
using Wildfire.Core;
using Timberborn.Goods;
using Timberborn.InventorySystem;
using Wildfire.Timberborn.Resources;

namespace Wildfire.Timberborn.Ash;

/// <summary>Exact one-unit native ownership. No speculative refund follows a native event failure.</summary>
internal sealed class AshHarvestCargo
{
    private readonly AshHarvestCycle _cycle;
    internal GoodAmount Unit => AshHarvestGoods.Unit(
        _cycle.Pickup.Contamination == 0 ? WildfireAshQuality.Fertile : WildfireAshQuality.Tainted);
    private readonly GoodCarrier _carrier;
    private readonly GoodReserver _reserver;
    private readonly NativeResourceCoordinator _resources;
    internal AshHarvestCargo(GoodCarrier carrier, GoodReserver reserver, NativeResourceCoordinator resources, AshHarvestCycle cycle)
    { _carrier = carrier; _reserver = reserver; _resources = resources; _cycle = cycle; }
    internal bool Empty => !_carrier.IsCarrying;
    internal bool HasAnyReservation => WorkerReservations.HasAny(_reserver);

    private bool HasStockReservation => _reserver.StockReservation.Inventory is not null;
    private bool HasUnitSlot => WorkerReservations.MatchesTransfer(_reserver.CapacityReservation, Unit);

    // Timberborn checks that the reserved inventory is live and enabled.
    // Never cache this across a walk, route search or inventory callback.
    internal Inventory? ReservedDestination
    {
        get
        {
            if (HasStockReservation || !HasUnitSlot || !_reserver.HasReservedCapacity) return null;
            var destination = _reserver.CapacityReservation.Inventory;
            return AcceptsReservedUnit(destination) ? destination : null;
        }
    }

    // Changing a warehouse filter leaves the native reservation enabled.
    // Count our own slot even when no unreserved capacity remains.
    internal bool AcceptsReservedUnit(Inventory inventory)
    {
        var id = Unit.GoodId;
        return inventory.LimitedAmount(id) > inventory.AmountInStock(id);
    }

    internal bool IsOwnedUnit => _carrier.IsCarrying && _carrier.CarriedGood.Type == CarriedGoodType.Uncountable && IsUnit(_carrier.CarriedGood.GoodAmount);
    // Observe an actual native load, never reconstruct goods from phase.
    // A carrier with no surviving destination is normally emptied by
    // GoodCarrierCapacityReserver.PostLoadEntity, even on a paused load.
    private bool _loadedUnit;
    private bool _observing;
    internal void BeginLoad()
    {
        _observing = true;
        _loadedUnit = IsOwnedUnit;
        _carrier.CarriedGoodsChanged += Observe;
    }
    private void Observe(object sender, CarriedGoodsChangedEventArgs args)
    {
        if (!args.CarriedGood.IsEmpty) _loadedUnit = IsOwnedUnit;
    }

    internal void CompleteLoad(bool alive)
    {
        if (!_observing) return;
        _observing = false;
        _carrier.CarriedGoodsChanged -= Observe;
        bool restore = alive && _loadedUnit && _cycle.HasCargo && Empty && !HasAnyReservation;
        _loadedUnit = false;
        if (restore) _resources.TransferInventory(() => TimberbornInventoryMutations.CarryHarvest(_carrier, Unit));
    }

    internal void SetDown(Action<GoodAmount> place)
    {
        RequireLooseUnit();
        _resources.TransferInventory(() =>
        {
            place(_carrier.CarriedGood.GoodAmount);
            FinishDelivery();
        });
    }

    internal void Validate()
    {
        _cycle.ValidateCargo(_carrier.IsCarrying, IsOwnedUnit, _carrier.CarriedGood.GoodAmount.Amount);
        if (HasStockReservation || (_reserver.CapacityReservation.Inventory is not null && !HasUnitSlot))
            throw new InvalidOperationException("Ash harvest has an unrelated native reservation.");
    }
    internal bool TryReserve(Inventory inventory, Action? commitPhase = null)
    {
        // ReserveCapacity first releases any prior booking, even on a reroute.
        if (HasAnyReservation || !inventory || !inventory.Enabled || !inventory.HasUnreservedCapacity(Unit)) return false;
        bool reserved = false;
        _resources.TransferInventory(() =>
        {
            _reserver.ReserveCapacity(inventory, Unit);
            // Native reservation listeners may disable the target without throwing. Do not create
            // an active phase when admission will return false and no manager will tick this job.
            if (ReservedDestination is null) { ReleaseReservation(); return; }
            commitPhase?.Invoke();
            reserved = true;
        });
        return reserved;
    }
    internal void ReleaseReservation()
    {
        // HasReservedCapacity means usable/Enabled, not owned. Native release also handles
        // disabled live inventories and clears stale references to deleted inventories.
        if (HasUnitSlot) _reserver.UnreserveCapacity();
    }
    // Already inside the shared simulator resource transaction; phase transition is part of the callback.
    internal void Receive(byte collected)
    {
        if (!Empty || ReservedDestination is null)
            throw new InvalidOperationException("Ash receipt lost its empty hands or exact capacity reservation.");
        if (collected == 1) TimberbornInventoryMutations.CarryHarvest(_carrier, Unit);
        else if (collected == 0) ReleaseReservation();
        _cycle.Received(collected);
    }
    internal bool TryDeposit()
    {
        Validate();
        if (!IsOwnedUnit || ReservedDestination is not { } destination)
            throw new InvalidOperationException("Ash deposit requires live exact native ownership.");
        bool deposited = false;
        _resources.TransferInventory(() =>
        {
            _reserver.UnreserveCapacity();
            // A release listener may change the load or withdraw the slot.
            RequireLooseUnit();
            var goods = _carrier.CarriedGood.GoodAmount;
            if (!destination || !destination.Enabled || !destination.HasUnreservedCapacity(goods)) return;
            TimberbornInventoryMutations.DepositHarvest(destination, goods);
            FinishDelivery();
            deposited = true;
        });
        return deposited;
    }

    private void FinishDelivery()
    {
        // Placement and production invoke native listeners. Never clear a
        // replacement load or retry an uncertain credit.
        RequireLooseUnit();
        _carrier.EmptyHands();
        _cycle.Finish();
    }

    private void RequireLooseUnit()
    {
        if (!_cycle.HasCargo || !IsOwnedUnit || HasAnyReservation)
            throw new InvalidOperationException("Ash delivery requires one unreserved unit in native hands.");
    }

    private bool IsUnit(GoodAmount amount) => amount.GoodId == Unit.GoodId && amount.Amount == 1;
}
