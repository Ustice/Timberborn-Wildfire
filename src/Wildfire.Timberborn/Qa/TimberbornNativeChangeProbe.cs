#if WILDFIRE_OBSERVE_CHANGES
using Timberborn.InventorySystem;
using System.Threading;

namespace Wildfire.Timberborn.Runtime;

public sealed partial class TimberbornInitialWorldProjectionProvider
{
    private readonly NativeChangeProbe _changes = new();

    // Measure candidate invalidations alongside the unchanged authoritative
    // capture. No event may change gameplay or bypass a single native read.
    private sealed class NativeChangeProbe : IDisposable
    {
        private readonly Dictionary<Guid, Watch> _live = new();
        private int _generation;

        internal void Compare(BodyCheck[] bodies, IReadOnlyList<TimberbornRetainedBodyObservation> states)
        {
            _generation++;
            int arrivals = 0, notified = 0, changed = 0, missed = 0, growth = 0, silentGrowth = 0;
            for (int i = 0; i < bodies.Length; i++)
            {
                var facts = bodies[i].Facts;
                var state = states[i];
                if (state.EntityId != facts.Body.EntityId) throw new InvalidOperationException("Unpaired change probe.");
                if (_live.TryGetValue(state.EntityId, out var watch))
                {
                    bool alerted = watch.Drain();
                    if (alerted) notified++;
                    if (!watch.Facts.Body.SameReadings(facts.Body) || !watch.State.SameMaterialReadings(state))
                    {
                        changed++;
                        if (!alerted) missed++;
                    }
                    else if (watch.State.InitialGrowthProgress != state.InitialGrowthProgress)
                    {
                        growth++;
                        if (!alerted) silentGrowth++;
                    }
                    if (ReferenceEquals(watch.Facts, facts))
                    {
                        watch.State = state;
                        watch.Generation = _generation;
                        continue;
                    }
                    watch.Dispose();
                }
                else arrivals++;
                _live[state.EntityId] = new Watch(facts, state, _generation);
            }
            var removed = _live.Where(pair => pair.Value.Generation != _generation).Select(pair => pair.Key).ToArray();
            foreach (var id in removed)
            {
                _live[id].Dispose();
                _live.Remove(id);
            }
            UnityEngine.Debug.Log($"wildfire_change_probe sample={_generation} bodies={bodies.Length} added={arrivals} removed={removed.Length} notified={notified} changed={changed} missed={missed} growth_only={growth} silent_growth={silentGrowth}");
        }

        public void Dispose()
        {
            foreach (var watch in _live.Values) watch.Dispose();
            _live.Clear();
        }

        private sealed class Watch : IDisposable
        {
            internal readonly CapturedNativeBody Facts;
            internal TimberbornRetainedBodyObservation State;
            internal int Generation;
            private int _dirty;

            internal Watch(CapturedNativeBody facts, TimberbornRetainedBodyObservation state, int generation)
            {
                Facts = facts;
                State = state;
                Generation = generation;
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
}
#endif
