using Timberborn.Goods;
using Timberborn.InventorySystem;
using Timberborn.Persistence;
using Timberborn.WorldPersistence;
using Timberborn.EntitySystem;

namespace Wildfire.Timberborn.FireResponse;

// A cartridge becomes a primed nozzle at the station. It isn't tradable stock
// after fitting. Returning unused water never converts foam to drinking water.
public sealed partial class WardenEquipment : IPersistentEntity
{
    private static readonly ComponentKey FoamKey = new("Wildfire.WardenSprayer");
    private static readonly PropertyKey<bool> PrimedKey = new("Primed");
    private static readonly GoodAmount Cartridge = new(WardenStation.FoamId, 1);
    internal bool Primed { get; private set; }

    private void PrimeSprayer(Inventory station)
    {
        if (Primed || !station.Enabled || !station.HasUnreservedStock(Cartridge)) return;
        int before = station.AmountInStock(WardenStation.FoamId);
        station.TakeConsumed(Cartridge);
        if (station.AmountInStock(WardenStation.FoamId) != before - 1 || !Loaded)
            throw new InvalidOperationException("Equipment or foam stock changed while priming the Warden sprayer.");
        Primed = true;
    }

    // Invoked only for a committed simulation input. A second application
    // needs another accepted input and the same real unit in the water tank.
    internal void Discharge(bool foam)
    {
        if (!Loaded || Primed != foam)
            throw new InvalidOperationException("Warden payload changed after spray preparation.");
        if (foam) Primed = false;
        else ConsumeBucket();
    }

    public void Save(IEntitySaver saver)
    {
        if (!Primed) return;
        _delivery.ThrowIfSaveUnsafe();
        saver.GetComponent(FoamKey).Set(PrimedKey, true);
    }

    public void Load(IEntityLoader loader) =>
        Primed = loader.TryGetComponent(FoamKey, out var state) && state.Get(PrimedKey);
}
