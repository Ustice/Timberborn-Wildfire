#if WILDFIRE_OBSERVE_CHANGES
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
                    var stamp = watch.Observe();
                    bool alerted = watch.Dirty;
                    watch.Accepted = stamp;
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

        private sealed class Watch : BodyWatch
        {
            internal TimberbornRetainedBodyObservation State;
            internal int Generation;

            internal Watch(CapturedNativeBody facts, TimberbornRetainedBodyObservation state, int generation)
                : base(facts)
            {
                State = state;
                Generation = generation;
            }
        }
    }
}
#endif
