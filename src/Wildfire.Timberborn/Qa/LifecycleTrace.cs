using System.Diagnostics;
using Wildfire.Core;
using Wildfire.Timberborn.Simulation;

namespace Wildfire.Timberborn.Persistence;

public sealed partial class TimberbornOwnedWorldSession<TSimulator>
{
    internal string LastLifecycleProfile { get; private set; } = "planning=unmeasured";

    // One synchronous plan, including the snapshot before its capture callback.
    // A failed read discards its samples without replacing the previous report.
    private sealed class LifecycleTrace
    {
        private readonly TimberbornOwnedWorldSession<TSimulator> _session;
        private readonly long _start = Stopwatch.GetTimestamp();
        private readonly int _collections = GC.CollectionCount(0);
        private long _snapshot, _history, _bindings, _association, _capture, _membership, _plan, _reread;
        private bool _reusedHistory, _compared;
        private MaterialLayoutChange _change;
        private FieldMatch _field;
        private LocalMaterialPlan _local;
#if WILDFIRE_SLICE_REGISTRY
        private int _ready, _rows;
#endif

#if WILDFIRE_MEMBERSHIP_PROBE && WILDFIRE_VERIFY_PROJECTION
        internal string? SoilExchange { private get; set; }
#endif
        internal LifecycleTrace(TimberbornOwnedWorldSession<TSimulator> session) => _session = session;

        internal void EndSnapshot()
        {
            _snapshot = Stopwatch.GetTimestamp();
#if WILDFIRE_SLICE_REGISTRY
            _ready = _session.Registry.PreparedRows;
            _rows = _session.Registry.SourceRows;
#endif
#if WILDFIRE_DAMAGE_WORKER
            _session._damageDuration = _session._damageOverlap = 0;
#endif
        }

        internal void EndHistory() => _history = Stopwatch.GetTimestamp();
        internal void EndBindings() => _bindings = Stopwatch.GetTimestamp();

        internal void EndAssociation(bool reusedHistory)
        {
            _association = Stopwatch.GetTimestamp();
            _reusedHistory = reusedHistory;
        }

        internal void EndCapture() => _capture = Stopwatch.GetTimestamp();

        internal void EndMembership(MaterialLayoutChange change)
        {
            _membership = Stopwatch.GetTimestamp();
            _change = change;
        }

        internal void EndPlan(FieldMatch field, LocalMaterialPlan local, bool compared)
        {
            _plan = Stopwatch.GetTimestamp();
            _field = field;
            _local = local;
            _compared = compared;
        }

        internal void EndReread() => _reread = Stopwatch.GetTimestamp();

        internal void Publish(FireSimSnapshot simulation, PreparedWorld prepared, MaterialLayoutUpdates updates)
        {
            bool reuse = _change == MaterialLayoutChange.None;
            bool stationary = _field == FieldMatch.Stationary && !updates.Any;
            bool scanned = _field == FieldMatch.Scanned && !updates.Any;
            int collections = GC.CollectionCount(0) - _collections;
            long end = Stopwatch.GetTimestamp();
            double ms = 1000d / Stopwatch.Frequency;
            var profile = $"history_reused={_reusedHistory} stationary_reconciled={stationary} scanned_reconciled={scanned} " +
                $"tree_growth_planned={_local == LocalMaterialPlan.Growth} building_slots_kept={_local == LocalMaterialPlan.Stock} " +
                $"layout_reused={reuse} layout_change={_change} refreshed_buildings={(reuse ? updates.Buildings : 0)} " +
                $"refreshed_baseline={reuse && updates.RefreshBaseline} layout_compared={_compared} " +
                $"refreshed_plants={(reuse ? updates.Plants : 0)} refreshed_piles={(reuse ? updates.Piles : 0)} gc_collections={collections} " +
                FormattableString.Invariant($"snapshot_ms={(_association - _start) * ms:F3} gpu_snapshot_ms={(_snapshot - _start) * ms:F3} history_ms={(_history - _snapshot) * ms:F3} ") +
                FormattableString.Invariant($"bindings_ms={(_bindings - _history) * ms:F3} association_ms={(_association - _bindings) * ms:F3} capture_ms={(_capture - _association) * ms:F3} ") +
                FormattableString.Invariant($"membership_ms={(_membership - _capture) * ms:F3} plan_ms={(_plan - _membership) * ms:F3} reread_ms={(_reread - _plan) * ms:F3} verify_ms={(end - _reread) * ms:F3} ") +
                $"baseline_reused={ReferenceEquals(_session.Registry.Baseline, prepared.Registry.Baseline)} " +
                $"damage_map_reused={_session.Damage.SharesCellCoverageWith(prepared.Damage)}";
#if WILDFIRE_STAGE_TRACE || WILDFIRE_VERIFY_PROJECTION
            profile += _session.MaterialProfile(simulation, prepared.Handoff, stationary);
#endif
#if WILDFIRE_SLICE_REGISTRY
            if (_session.Simulator is TimberbornComputeFireSimulator compute)
                profile += $" fuel_ready={_ready} fuel_rows={_rows} fuel_replaced={!ReferenceEquals(_session.Registry.DesiredCells, prepared.Registry.DesiredCells)}" +
                    compute.TakeSliceProfile();
#endif
#if WILDFIRE_DAMAGE_WORKER
            profile += FormattableString.Invariant($" worker_ms={_session._damageDuration * ms:F3} overlap_ms={_session._damageOverlap * ms:F3}");
#endif
#if WILDFIRE_MEMBERSHIP_PROBE && WILDFIRE_VERIFY_PROJECTION
            if (SoilExchange is not null) profile += $" soil_exchange={SoilExchange}";
#endif
            _session.LastLifecycleProfile = profile;
        }
    }
}
