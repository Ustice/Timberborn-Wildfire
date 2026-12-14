#if WILDFIRE_OBSERVE_CHANGES || WILDFIRE_STREAM_PLANTS
using System.Threading;
using Timberborn.InventorySystem;

namespace Wildfire.Timberborn.Runtime;

public sealed partial class TimberbornInitialWorldProjectionProvider
{
    // Native callbacks only invalidate. Read game objects on a settled tick.
    private class BodyWatch : IDisposable
    {
        internal readonly CapturedNativeBody Facts;
        private int _dirty;

        internal BodyWatch(CapturedNativeBody facts)
        {
            Facts = facts;
            foreach (var role in facts.Inventories)
            {
                role.Inventory.InventoryStockChanged += Stock;
                role.Inventory.InventoryEnabled += Changed;
                role.Inventory.InventoryDisabled += Changed;
            }
            if (facts.Plant is not { } plant) return;
            if (plant.Growth is { } growth) growth.HasGrown += Changed;
            if (plant.Life is { } life)
            {
                life.Died += Changed;
                life.ReversedDeath += Changed;
            }
            if (plant.Links.Cut is { } cut) cut.WasCut += Changed;
            foreach (var yield in plant.Yielders)
            {
                yield.YieldAdded += Changed;
                yield.YieldDecreased += Changed;
            }
        }

        private void Changed(object sender, EventArgs args) => Interlocked.Exchange(ref _dirty, 1);
        private void Stock(object sender, InventoryStockChangedEventArgs args) => Interlocked.Exchange(ref _dirty, 1);
        internal bool Drain() => Interlocked.Exchange(ref _dirty, 0) != 0;

        public void Dispose()
        {
            foreach (var role in Facts.Inventories)
            {
                role.Inventory.InventoryStockChanged -= Stock;
                role.Inventory.InventoryEnabled -= Changed;
                role.Inventory.InventoryDisabled -= Changed;
            }
            if (Facts.Plant is not { } plant) return;
            if (plant.Growth is { } growth) growth.HasGrown -= Changed;
            if (plant.Life is { } life)
            {
                life.Died -= Changed;
                life.ReversedDeath -= Changed;
            }
            if (plant.Links.Cut is { } cut) cut.WasCut -= Changed;
            foreach (var yield in plant.Yielders)
            {
                yield.YieldAdded -= Changed;
                yield.YieldDecreased -= Changed;
            }
        }
    }
}
#endif
