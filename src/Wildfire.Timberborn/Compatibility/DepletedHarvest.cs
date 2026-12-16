using Timberborn.BlockSystem;
using Timberborn.Characters;
using Timberborn.EntitySystem;
using Timberborn.InventorySystem;
using Timberborn.ReservableSystem;
using Timberborn.Yielding;

namespace Wildfire.Timberborn.Compatibility;

// CompleteReservation pays the original offer before subtracting it. Native
// work can be several ticks from completion when fire clears the plant.
// Release only a claim on an exhausted yielder. Timberborn stops the work
// on the worker's next tick and chooses what to do next.
internal sealed class DepletedHarvest
{
    private readonly EntityRegistry _entities;
    private readonly CharacterPopulation? _population;

    internal DepletedHarvest(EntityRegistry entities, CharacterPopulation? population)
    {
        _entities = entities;
        _population = population;
    }

    internal void Release(BlockObject plant)
    {
        if (!plant || !plant.TryGetComponent(out Reservable reservation) || !reservation.Reserved) return;
        var worker = Find(plant);
        if (worker is null) return;
        var source = worker.ReservedYielder;
        if (!source.IsYieldRemoved) return;
        var goods = worker.GetComponent<GoodReserver>();
        if (goods && goods.CapacityReservation.Inventory is not null &&
            goods.CapacityReservation.GoodAmount.GoodId == source.Yield.GoodId)
            goods.UnreserveCapacity();
        if (worker && ReferenceEquals(worker.ReservedYielder, source)) worker.Unreserve();
    }

    private YielderRemover? Find(BlockObject plant)
    {
        // The player runtime has Timberborn's maintained character list.
        if (_population is not null)
        {
            foreach (var character in _population.Characters)
                if (character.TryGetComponent(out YielderRemover worker) && Owns(worker, plant)) return worker;
            return null;
        }
        // Isolated adapters can run without a game population.
        foreach (var entity in _entities.Entities)
            if (entity.TryGetComponent(out YielderRemover worker) && Owns(worker, plant)) return worker;
        return null;
    }

    private static bool Owns(YielderRemover worker, BlockObject plant) =>
        worker.HasReservedYielder && ReferenceEquals(worker.ReservedYielder.GetComponent<BlockObject>(), plant);
}
