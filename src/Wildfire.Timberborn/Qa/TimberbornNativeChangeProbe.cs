#if WILDFIRE_OBSERVE_CHANGES
using System.Diagnostics;
using Timberborn.EntitySystem;
using Wildfire.Timberborn.Mapping;

namespace Wildfire.Timberborn.Runtime;

public sealed partial class TimberbornInitialWorldProjectionProvider
{
    private readonly NativeChangeProbe _changes = new();

    // Measure candidate invalidations alongside the unchanged authoritative
    // capture. No event may change gameplay or bypass a single native read.
    private sealed class NativeChangeProbe : IDisposable
    {
        private readonly Dictionary<Guid, Watch> _live = new();
        private readonly ChangeInbox<Guid> _events = new();
        private readonly Dictionary<Guid, TimberbornInitialMaterialBody> _shortTrees = new();
        private readonly HashSet<Guid> _candidates = new();
        private int _generation, _queued, _polled, _crossings, _unbound;
        private long _sampleUs;

        // Build the shortlist before the authoritative walk. Only a tree below
        // its full fuel height can gain a layer as the growth clock advances.
        // Resolve by ID again because a prior binding may already be gone.
        internal void Sample(EntityRegistry entities)
        {
            long start = Stopwatch.GetTimestamp();
            _candidates.Clear();
            _candidates.UnionWith(_events.Drain());
            _queued = _candidates.Count;
            _polled = _crossings = _unbound = 0;
            foreach (var pair in _shortTrees)
            {
                if (_candidates.Contains(pair.Key)) continue;
                _polled++;
                var entity = entities.GetEntity(pair.Key);
                if (entity is null || !entity || entity.Deleted || !entity.Initialized || entity.EntityId != pair.Key ||
                    ReadInitialGrowth(entity, pair.Value.Shape) is not { } growth)
                    _unbound++;
                else if (!pair.Value.MatchesFuelHeight(growth))
                    _crossings++;
                else continue;
                _candidates.Add(pair.Key);
            }
            _sampleUs = (Stopwatch.GetTimestamp() - start) * 1_000_000 / Stopwatch.Frequency;
        }

        internal void Compare(BodyCheck[] bodies, IReadOnlyList<TimberbornRetainedBodyObservation> states)
        {
            _generation++;
            int uncovered = 0, arrivals = 0, notified = 0, changed = 0, missed = 0, growth = 0, silentGrowth = 0;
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
                        if (!_candidates.Contains(state.EntityId)) uncovered++;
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
                    _shortTrees.Remove(state.EntityId);
                    watch.Dispose();
                }
                else arrivals++;
                _live[state.EntityId] = new Watch(facts, state, _generation, _events);
                if (facts.Body.FuelHeight.HasValue) _shortTrees.Add(state.EntityId, facts.Body);
            }
            var removed = _live.Where(pair => pair.Value.Generation != _generation).Select(pair => pair.Key).ToArray();
            foreach (var id in removed)
            {
                _live[id].Dispose();
                _live.Remove(id);
                _shortTrees.Remove(id);
            }
            UnityEngine.Debug.Log($"wildfire_change_probe sample={_generation} bodies={bodies.Length} added={arrivals} removed={removed.Length} notified={notified} changed={changed} missed={missed} growth_only={growth} silent_growth={silentGrowth}" +
                $" queued={_queued} polled={_polled} crossings={_crossings} unbound={_unbound} candidates={_candidates.Count} uncovered={uncovered} sample_us={_sampleUs}");
        }

        public void Dispose()
        {
            foreach (var watch in _live.Values) watch.Dispose();
            _live.Clear();
            _shortTrees.Clear();
            _candidates.Clear();
            _events.Drain();
        }

        private sealed class Watch : BodyWatch
        {
            internal TimberbornRetainedBodyObservation State;
            internal int Generation;

            internal Watch(CapturedNativeBody facts, TimberbornRetainedBodyObservation state, int generation, ChangeInbox<Guid> events)
                : base(facts, events)
            {
                State = state;
                Generation = generation;
            }
        }
    }
}
#endif
