using System.Diagnostics;
using Timberborn.EntitySystem;
using Wildfire.Timberborn.Resources;

namespace Wildfire.Timberborn.Runtime;

#if WILDFIRE_STEP_MESSAGES
public sealed partial class TimberbornInitialEnvironmentCaptureProvider
{
    private long _fieldStarted;
    internal long FieldWorkerTicks { get; private set; }

    partial void ResetFieldTiming() => FieldWorkerTicks = 0;
    partial void BeginFieldRead() => _fieldStarted = Stopwatch.GetTimestamp();
    partial void EndFieldRead() => FieldWorkerTicks = Stopwatch.GetTimestamp() - _fieldStarted;
}
#endif

public sealed partial class TimberbornInitialWorldProjectionProvider
{
#if WILDFIRE_STEP_MESSAGES || WILDFIRE_VERIFY_PROJECTION
    private sealed partial class CheckedBodies
    {
#if WILDFIRE_STEP_MESSAGES
        // Discarding an invalid match must not discard the cost of checking it.
        internal BindingReadTrace Bindings;
        partial void BeginBindingRead(int count) => Bindings.Begin(count);
        partial void BeginRange(int start, int end) => Bindings.BeginRange(start, end);
        partial void EndRange(int start, int end) => Bindings.EndRange(start, end);
        partial void BeginLiveChecks() => Bindings.BeginLive();
        partial void EndLiveChecks() => Bindings.EndLive();
        partial void EndBindingRead(int inspected) => Bindings.End(inspected);
#endif
        internal int Retained { get; private set; }
        internal int Rechecked { get; private set; }
        internal int PairedPlants { get; private set; }
        internal int RebuildTreePairs { get; private set; }
        internal int RebuildCropPairs { get; private set; }
        internal int CheckedCrops { get; private set; }
        internal int CheckedTrees { get; private set; }
        internal int CheckedStumps { get; private set; }
        internal int ConfirmedNames { get; private set; }
#if WILDFIRE_VERIFY_PROJECTION
        internal int CheckedSimple { get; private set; }
        internal int VerifiedFallbacks { get; private set; }

        // Repeat shortcuts through independent native reads. A missing worker
        // result already requires a serial check in the production walk.
        partial void VerifyParallelBinding(BodyCheck check, BindingMatch match)
        {
            if (match == BindingMatch.None) return;
            if (match is BindingMatch.Simple or BindingMatch.HarvestedTree)
            {
                if (!_provider.MatchesLiveBody(check))
                    throw new InvalidOperationException("Parallel body differs from the complete native reading.");
                return;
            }
            if (!MatchesSerially(check))
                throw new InvalidOperationException("Parallel plant comparison differs from the complete native reading.");
        }

        partial void VerifyPlantName(BodyCheck check)
        {
            if (!check.Identity.Matches(_provider._entities, out var name) || name != check.Facts.Body.SpecId)
                throw new InvalidOperationException("Matched plant differs from independent native admission.");
        }

        partial void VerifyFallbackOwner(BodyCheck prior, EntityComponent entity)
        {
            bool matched = prior.Identity.Ordinary
                ? prior.Identity.StillBound(entity)
                : prior.Candidate == BindingMatch.HarvestedTree && _provider.MatchesLiveBody(prior);
            if (!matched || !ReferenceEquals(_provider._entities.GetEntity(prior.Identity.Id), entity))
                throw new InvalidOperationException("Checked owner changed before native fallback.");
            VerifiedFallbacks++;
        }
#endif

        partial void CountConfirmedName(BindingMatch match)
        {
            ConfirmedNames++;
            if (match == BindingMatch.StandingTree) CheckedTrees++;
            if (match == BindingMatch.HarvestedTree) CheckedStumps++;
            if (match == BindingMatch.StandingCrop) CheckedCrops++;
#if WILDFIRE_VERIFY_PROJECTION
            if (match == BindingMatch.Simple) CheckedSimple++;
#endif
        }

        partial void CountPlantPair() => PairedPlants++;
        partial void CountRebuildPair(BindingMatch match)
        {
            if (match == BindingMatch.StandingTree) RebuildTreePairs++;
            if (match == BindingMatch.StandingCrop) RebuildCropPairs++;
        }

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
        private readonly bool _liveStep;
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

        internal NativeCaptureTrace(TimberbornInitialWorldProjectionProvider provider, bool liveStep)
        {
            _provider = provider;
            _liveStep = liveStep;
        }

        internal void BeginBodyCheck() => _bodyStart = Stopwatch.GetTimestamp();
        internal void EndBodyCheck() => _bodyTicks = Stopwatch.GetTimestamp() - _bodyStart;

        // The field worker overlaps body checks. Only the time outside those
        // checks belongs to the environment in the wall-clock breakdown.
        internal void EndEnvironment() => _environmentAt = Stopwatch.GetTimestamp() - _bodyTicks;

        internal void EndCapture(NativeProjection current, CheckedBodies? prefix, BodyRead bodies, int refreshed)
        {
            _bodiesAt = Stopwatch.GetTimestamp();
            _bodies = current.Bodies;
            _prefix = prefix;
            _matched = (bodies as CapturedBodies)?.MatchedCount;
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
                (prefix?.Bindings ?? default).Describe(ms) +
                $"checked_crops={prefix?.CheckedCrops ?? 0} native_rebuild_crop_pairs={prefix?.RebuildCropPairs ?? 0} " +
                $"checked_stumps={prefix?.CheckedStumps ?? 0} checked_trees={prefix?.CheckedTrees ?? 0} native_rebuild_tree_pairs={prefix?.RebuildTreePairs ?? 0} native_paired_plants={(reused ? prefix?.PairedPlants ?? 0 : 0)} " +
                FormattableString.Invariant($"native_environment_verify_ms={(_terrainVerified - _verificationStarted) * ms:F3} native_bodies_verify_ms={(finished - _terrainVerified) * ms:F3}");
#if WILDFIRE_VERIFY_PROJECTION
            message += $" checked_simple={prefix?.CheckedSimple ?? 0} checked_fallbacks={prefix?.VerifiedFallbacks ?? 0} checked_component_lists={NativeListSnapshot<object>.VerifiedHits - _componentChecks} checked_entity_lists={NativeListSnapshot<EntityComponent>.VerifiedHits - _memberChecks}";
#endif
#if WILDFIRE_MEMBERSHIP_PROBE
            if (_liveStep && _provider._guard is NativeResourceCoordinator { DispatchCapture: not null })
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
