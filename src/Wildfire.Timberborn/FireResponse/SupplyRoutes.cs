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
using Wildfire.Core;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Timberborn.FireResponse;

// A native carrier owns the walk and delivery. Check both legs before
// committing scarce stock or sending the worker away from the post.
public sealed class SupplyRoutes
{
    private readonly FireSafetyField _field;
    private readonly CarryAmountCalculator _calculator;

    public SupplyRoutes(FireSafetyField field, CarryAmountCalculator calculator) =>
        (_field, _calculator) = (field, calculator);

    internal static bool OpenSource(Inventory stock, string good) => stock.Enabled && stock.PublicOutput &&
        stock.Gives(good) && stock.GetComponent<BlockableObject>() is { IsUnblocked: true };

    internal BlockedApproach? EntryObstruction(UnityEngine.Vector3 start, Inventory destination)
    {
        var gate = destination.GetEnabledComponent<Accessible>();
        return gate && _field.EntryObstruction(start, gate) is { } foot ? new(null, foot) : null;
    }

    internal bool TryReserve(BehaviorAgent agent, Inventory destination, string good, int limit,
        out BlockedApproach? obstruction)
    {
        obstruction = null;
        var access = destination.GetEnabledComponent<Accessible>();
        var district = destination.GetComponent<DistrictBuilding>().District;
        if (!access || !district || limit <= 0) return false;
        var picker = district.GetComponent<DistrictInventoryPicker>();
        var start = agent.GetComponent<Navigator>().CurrentAccessOrPosition();
        if (!_field.SafePosition(start)) return false;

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
        if (!nearest) return false;
        var source = Safe(nearest) ? nearest : picker.ClosestInventoryWithStock(access, good,
            stock => stock != nearest && OpenSource(stock, good) && Safe(stock));
        if (!source)
        {
            if (rejected is { } foot) obstruction = new(null, foot);
            return false;
        }

        // The native limited carry helper cannot filter the source. Keep
        // its exact reservations so a carrier never takes spare water
        // beyond the station target or into the district reserve.
        var capacity = agent.GetComponent<GoodCarrier>().LiftingCapacity;
        var load = _calculator.AmountToCarry(capacity, good, destination, source);
        if (load.Amount <= 0) return false;
        var amount = new GoodAmount(good, Math.Min(limit, load.Amount));
        var reserver = agent.GetComponent<GoodReserver>();
        reserver.ReserveExactStockAmount(source, amount);
        reserver.ReserveCapacity(destination, amount);
        return true;
    }
}
