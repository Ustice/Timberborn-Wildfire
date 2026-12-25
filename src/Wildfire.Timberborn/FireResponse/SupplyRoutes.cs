using Timberborn.BehaviorSystem;
using Timberborn.BlockingSystem;
using Timberborn.BuildingsNavigation;
using Timberborn.Carrying;
using Timberborn.CharacterNavigation;
using Timberborn.GameDistricts;
using Timberborn.Goods;
using Timberborn.InventorySystem;
using Timberborn.Navigation;
using Timberborn.ResourceCountingSystem;
using Timberborn.WorkSystem;
using Wildfire.Core;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.Resources;

namespace Wildfire.Timberborn.FireResponse;

// A native carrier owns the walk and delivery. Check both legs before
// committing scarce stock or sending the worker away from the post.
public sealed class SupplyRoutes
{
    private readonly FireSafetyField _field;
    private readonly CarryAmountCalculator _calculator;
    private readonly NativeResourceCoordinator _resources;

    public SupplyRoutes(FireSafetyField field, CarryAmountCalculator calculator, NativeResourceCoordinator resources) =>
        (_field, _calculator, _resources) = (field, calculator, resources);

    private static bool OpenSource(Inventory stock, string good) => stock.Enabled && stock.PublicOutput &&
        stock.Gives(good) && stock.GetComponent<BlockableObject>() is { IsUnblocked: true };

    internal PostEntry EntryFor(Workplace workplace) => new(_field, workplace);

    // A fire closure can leave stock in the district index. Count only
    // water we would consider for a trip, without pathfinding every source.
    internal static int OpenWaterUpTo(DistrictInventoryRegistry? stores, int limit)
    {
        if (stores is null) return 0;
        const string water = WardenEquipment.WaterId;
        int total = 0;
        foreach (var stock in stores.ActiveInventoriesWithStock(water))
        {
            if (!OpenSource(stock, water)) continue;
            total += Math.Max(0, stock.UnreservedAmountInStock(water));
            if (total >= limit) return limit;
        }
        return total;
    }

    internal bool TryReserve(BehaviorAgent agent, Inventory destination, GoodAmount request,
        out BlockedApproach? obstruction)
    {
        obstruction = null;
        if (request.Amount <= 0) return false;
        var source = FindSource(agent, destination, request.GoodId, out obstruction);
        if (source is null) return false;

        // Native carrying limits the load by worker, stock and space.
        // Both reservations must also respect the post's smaller request.
        int capacity = agent.GetComponent<GoodCarrier>().LiftingCapacity;
        var load = _calculator.AmountToCarry(capacity, request.GoodId, destination, source);
        if (load.Amount <= 0) return false;
        var amount = new GoodAmount(request.GoodId, Math.Min(request.Amount, load.Amount));
        return TryBook(agent.GetComponent<GoodReserver>(), source, destination, amount);
    }

    internal bool TryBook(GoodReserver reserver, Inventory source, Inventory destination, GoodAmount amount)
    {
        if (amount.Amount <= 0 || _resources.IsIndeterminate || WorkerReservations.HasAny(reserver) ||
            !source.Enabled || !destination.Enabled || !source.HasUnreservedStock(amount) ||
            !destination.HasUnreservedCapacity(amount)) return false;

        bool OwnsStock() => WorkerReservations.MatchesTransfer(source, reserver.StockReservation, amount);
        bool OwnsSpace() => WorkerReservations.MatchesTransfer(destination, reserver.CapacityReservation, amount);

        bool booked = false;
        _resources.TransferInventory(() =>
        {
            reserver.ReserveExactStockAmount(source, amount);
            if (_resources.IsIndeterminate) return;

            // ReserveCapacity replaces the worker's previous claim. Even an
            // identical claim made by a stock observer belongs to that job.
            if (reserver.CapacityReservation.Inventory is null && reserver.HasReservedStock &&
                destination && destination.Enabled && destination.HasUnreservedCapacity(amount))
            {
                reserver.ReserveCapacity(destination, amount);
                if (_resources.IsIndeterminate) return;
                booked = reserver.HasReservedStock && reserver.HasReservedCapacity && OwnsStock() && OwnsSpace();
                if (booked) return;
                if (OwnsSpace()) reserver.UnreserveCapacity();
            }

            // Releasing capacity can itself replace the stock reservation.
            if (!_resources.IsIndeterminate && OwnsStock()) reserver.UnreserveStock();
        });
        return booked;
    }

    private Inventory? FindSource(BehaviorAgent agent, Inventory destination, string good,
        out BlockedApproach? obstruction)
    {
        obstruction = null;
        var access = destination.GetEnabledComponent<Accessible>();
        var district = destination.GetComponent<DistrictBuilding>().District;
        if (!access || !district) return null;
        var picker = district.GetComponent<DistrictInventoryPicker>();
        var start = agent.GetComponent<Navigator>().CurrentAccessOrPosition();
        if (!_field.SafePosition(start)) return null;

        WalkPoint? rejected = null;
        bool Safe(Inventory stock)
        {
            if (stock.GetEnabledComponent<Accessible>() is not { } from) return false;
            if (_field.SafeSupplyTrip(start, from, access, out var blocked)) return true;
            rejected ??= blocked;
            return false;
        }

        // Keep the usual case to one round trip. Preserve the district's
        // road distance ordering when a blocked trip needs another source.
        var nearest = picker.ClosestInventoryWithStock(access, good, stock => OpenSource(stock, good));
        if (!nearest) return null;
        var source = Safe(nearest) ? nearest : picker.ClosestInventoryWithStock(access, good,
            stock => stock != nearest && OpenSource(stock, good) && Safe(stock));
        if (source) return source;
        if (rejected is { } foot) obstruction = new(null, foot);
        return null;
    }
}
