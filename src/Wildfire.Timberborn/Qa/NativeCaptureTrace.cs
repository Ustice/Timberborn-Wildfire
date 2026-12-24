using System.Diagnostics;
using Timberborn.EntitySystem;
using Wildfire.Timberborn.Resources;

namespace Wildfire.Timberborn.Runtime;

public sealed partial class TimberbornInitialWorldProjectionProvider
{
#if WILDFIRE_STEP_MESSAGES || WILDFIRE_VERIFY_PROJECTION
    private sealed partial class CheckedBodies
    {
#if WILDFIRE_STEP_MESSAGES
        // Keep the observation even if fallback discards both binding arrays.
        private long _started, _liveStarted, _liveEnded;
        internal int Inspected { get; private set; }
        internal long WorkerTicks { get; private set; }
        internal long BindingTicks { get; private set; }
        internal long LiveTicks => _liveEnded - _liveStarted;
        internal long TailTicks { get; private set; }

        partial void BeginBindingRead() => _started = Stopwatch.GetTimestamp();
        partial void BeginLiveChecks() => _liveStarted = Stopwatch.GetTimestamp();
        partial void EndLiveChecks() => _liveEnded = Stopwatch.GetTimestamp();

        partial void EndBindingRead(int inspected, long workerTicks)
        {
            long end = Stopwatch.GetTimestamp();
            BindingTicks = end - _started;
            TailTicks = end - _liveEnded;
            Inspected = inspected;
            WorkerTicks = workerTicks;
        }
#endif
        internal int Retained { get; private set; }
        internal int Rechecked { get; private set; }
        internal int PairedPlants { get; private set; }
        internal int RebuildTreePairs { get; private set; }
        internal int CheckedTrees { get; private set; }
        internal int ConfirmedNames { get; private set; }
#if WILDFIRE_VERIFY_PROJECTION
        internal int CheckedSimple { get; private set; }
        internal int VerifiedFallbacks { get; private set; }
#endif

        partial void CountConfirmedName(BindingMatch match)
        {
            ConfirmedNames++;
            if (match == BindingMatch.StandingTree) CheckedTrees++;
#if WILDFIRE_VERIFY_PROJECTION
            if (match == BindingMatch.Simple) CheckedSimple++;
#endif
        }

        partial void CountPlantPair() => PairedPlants++;
        partial void CountRebuildTreePair() => RebuildTreePairs++;

        partial void CountAlignedBody(bool retained)
        {
            if (retained) Retained++;
            else Rechecked++;
        }
    }
#endif

    // One trace per synchronous read, including its final check. No counters
    // survive on the provider where they could influence the next admission.
    private sealed class NativeCaptureTrace
    {
        private readonly TimberbornInitialWorldProjectionProvider _provider;
        private readonly bool _observeLifecycle;
        private readonly long _started = Stopwatch.GetTimestamp();
#if WILDFIRE_VERIFY_PROJECTION
        private readonly long _componentChecks = NativeListSnapshot<object>.VerifiedHits;
        private readonly long _memberChecks = NativeListSnapshot<EntityComponent>.VerifiedHits;
#endif
        private long _bodyStart, _bodyTicks, _environmentAt;
        private long _verificationStarted, _terrainVerified;
        private long _bodiesAt;
        private int? _matched;
        private int _refreshed;
        private BodyCheck[] _bodies = Array.Empty<BodyCheck>();
        private CheckedBodies? _prefix;

        internal NativeCaptureTrace(TimberbornInitialWorldProjectionProvider provider, bool observeLifecycle)
        {
            _provider = provider;
            _observeLifecycle = observeLifecycle;
        }

        internal void BeginBodyCheck() => _bodyStart = Stopwatch.GetTimestamp();
        internal void EndBodyCheck() => _bodyTicks = Stopwatch.GetTimestamp() - _bodyStart;

        // The field worker overlaps body checks. Only the time outside those
        // checks belongs to the environment in the wall-clock breakdown.
        internal void EndEnvironment() => _environmentAt = Stopwatch.GetTimestamp() - _bodyTicks;

        internal void EndCapture(NativeProjection current, CheckedBodies? prefix, CapturedBodies? rebuilt, int refreshed)
        {
            _bodiesAt = Stopwatch.GetTimestamp();
            _bodies = current.Bodies;
            _prefix = prefix;
            _matched = rebuilt?.MatchedCount;
            _refreshed = refreshed;
        }

        internal void BeginVerification() => _verificationStarted = Stopwatch.GetTimestamp();
        internal void EndTerrainCheck() => _terrainVerified = Stopwatch.GetTimestamp();

        internal void Publish(bool pure, bool mixed, bool audit, int confirmed)
        {
#if WILDFIRE_STEP_MESSAGES
            var finished = Stopwatch.GetTimestamp();
            double ms = 1000d / Stopwatch.Frequency;
            var environment = _provider._environment;
            int admitted = _bodies.Length;
            var prefix = _prefix;
            bool reused = !_matched.HasValue;
            int reusedBodies = _matched ?? admitted - _refreshed;
#if WILDFIRE_VERIFY_PROJECTION
            bool compared = reused;
#else
            const bool compared = false;
#endif
            var message = FormattableString.Invariant(
                $"native_projection_reused={reused} native_pure_plan={pure} native_mixed_plan={pure && mixed} native_full_audit={audit} native_projection_compared={compared} ") +
                $"native_terrain_columns_read={environment.TerrainColumnsRead} native_voxel_image={pure && environment.ComparedVoxelImage} " +
                $"native_surface_indices={environment.ReusedSurfaceIndices} native_soil_geometry_reused={environment.ReusedSoilGeometry} native_water_geometry_reused={environment.ReusedWaterGeometry} " +
                FormattableString.Invariant($"native_field_worker_ms={environment.FieldWorkerTicks * ms:F3} native_environment_ms={(_environmentAt - _started) * ms:F3} native_bodies_ms={(_bodiesAt - _environmentAt) * ms:F3} native_body_walk_ms={_bodyTicks * ms:F3} ") +
                $"native_admitted_bodies={admitted} native_bodies_reused={reusedBodies} native_bodies_built={admitted - reusedBodies} native_refreshed_bodies={_refreshed} " +
                $"native_checked_prefix={prefix?.Retained ?? 0} native_rechecked_bodies={prefix?.Rechecked ?? 0} native_confirmed_names={prefix?.ConfirmedNames ?? 0} native_confirmed_bodies={confirmed} " +
                FormattableString.Invariant($"plant_parallel={prefix?.Inspected ?? 0} plant_worker_ms={(prefix?.WorkerTicks ?? 0) * ms:F3} ") +
                FormattableString.Invariant($"native_bindings_ms={(prefix?.BindingTicks ?? 0) * ms:F3} native_live_ms={(prefix?.LiveTicks ?? 0) * ms:F3} native_join_tail_ms={(prefix?.TailTicks ?? 0) * ms:F3} ") +
                $"checked_trees={prefix?.CheckedTrees ?? 0} native_rebuild_tree_pairs={prefix?.RebuildTreePairs ?? 0} native_paired_plants={(reused ? prefix?.PairedPlants ?? 0 : 0)} " +
                FormattableString.Invariant($"native_environment_verify_ms={(_terrainVerified - _verificationStarted) * ms:F3} native_bodies_verify_ms={(finished - _terrainVerified) * ms:F3}");
#if WILDFIRE_VERIFY_PROJECTION
            message += $" checked_simple={prefix?.CheckedSimple ?? 0} checked_fallbacks={prefix?.VerifiedFallbacks ?? 0} checked_component_lists={NativeListSnapshot<object>.VerifiedHits - _componentChecks} checked_entity_lists={NativeListSnapshot<EntityComponent>.VerifiedHits - _memberChecks}";
#endif
#if WILDFIRE_MEMBERSHIP_PROBE
            if (_observeLifecycle && _provider._guard is NativeResourceCoordinator { DispatchCapture: not null })
                message += _provider.Membership.Compare(_bodies);
#endif
#if WILDFIRE_STREAM_PLANTS
            var stream = _provider._stream;
            message += $" streamed_plants={stream.Reused} notified_plants={stream.Notified} inspected_plants={stream.Inspected} rechecked_streamed_plants={stream.RecheckedHits}";
#endif
            _provider.LastCaptureProfile = message;
#endif
        }
    }
}
