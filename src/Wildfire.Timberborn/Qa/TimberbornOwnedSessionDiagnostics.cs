#if WILDFIRE_DEVELOPMENT_QA
using System.Security.Cryptography;
using System.Text;
using Timberborn.EntitySystem;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.Resources;

namespace Wildfire.Timberborn.Qa;

/// <summary>Unpublished native/GPU staging and cold-step proof. Never installs a session into gameplay.</summary>
internal static class TimberbornOwnedSessionDiagnostics
{
    internal static void Verify(FireGrid grid, TimberbornInitialWorldProjectionProvider capture,
        NativeResourceCoordinator guard, EntityRegistry entities, EntityService entityService, ITimberbornFireLogSink log)
    {
        var effects = new TimberbornOwnedNativeEffects(new TimberbornOwnedBodyLiveness(entities),
            TimberbornTextureTreeBurnConsequenceApi.CreateOwned(entities, log),
            new TimberbornTextureCropBurnConsequenceApi(entities, entityService, log),
            new TimberbornOwnedStorageInventoryApi(entities), new RejectHazards());
        using var loader = new TimberbornComputeShaderLoader(log);
        var shader = loader.Load();
        var clones = new List<ComputeShader>();
        try
        {
            using var initial = TimberbornOwnedWorldSession<TimberbornComputeFireSimulator>.PrepareInitial(grid,
                capture.CaptureDuringScope, world => TimberbornNativeInitialAccounting.Compose(world, FireSimParameters.Default, 0),
                Create, effects, guard);
            var empty = TimberbornWildfirePersistenceSnapshot.Empty;
            var saved = initial.Capture(empty.AshField, empty.BeaverBehavior);
            var encoded = TimberbornWildfirePersistenceCodec.Encode(saved);
            using var restored = TimberbornOwnedWorldSession<TimberbornComputeFireSimulator>.PrepareCompleteRestore(
                TimberbornWildfirePersistenceCodec.Decode(encoded), Create, capture.CaptureForRestoreDuringScope, effects, guard);
            var roundTrip = TimberbornWildfirePersistenceCodec.Encode(restored.Capture(empty.AshField, empty.BeaverBehavior));
            if (!string.Equals(encoded, roundTrip, StringComparison.Ordinal))
                throw new InvalidOperationException("Native owned GPU session changed across complete codec/restore.");
            using var sha = SHA256.Create();
            var hash = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(encoded))).Replace("-", "").ToLowerInvariant();
            log.Info($"wildfire_owned_session_diagnostics status=staged_restored_exact cells={grid.CellCount} " +
                $"owners={saved.OwnedMaterial!.History!.Owners.Count} encoded_bytes={Encoding.UTF8.GetByteCount(encoded)} sha256={hash} " +
                "gpu_backends=2 gameplay_published=false steps=0");
            var step = restored.AdvanceRetainedWorld(capture.CaptureForRestoreDuringScope)
                ?? throw new InvalidOperationException("Unchanged cold owned world unexpectedly deferred its first step.");
            if (step.Step.Tick != 1 || step.Consequences.Damage.DamageAppliedTargetCount != 0)
                throw new InvalidOperationException("Cold owned step produced unexpected time or native damage.");
            var stepped = TimberbornWildfirePersistenceCodec.Encode(restored.Capture(empty.AshField, empty.BeaverBehavior));
            using var afterStep = TimberbornOwnedWorldSession<TimberbornComputeFireSimulator>.PrepareCompleteRestore(
                TimberbornWildfirePersistenceCodec.Decode(stepped), Create, capture.CaptureForRestoreDuringScope, effects, guard);
            if (!string.Equals(stepped, TimberbornWildfirePersistenceCodec.Encode(afterStep.Capture(empty.AshField, empty.BeaverBehavior)), StringComparison.Ordinal))
                throw new InvalidOperationException("Owned cold-step authority changed across complete restore.");
            log.Info($"wildfire_owned_session_diagnostics status=cold_step_restored_exact tick={step.Step.Tick} " +
                $"deltas={step.Step.Deltas.Count} gpu_backends=3 gameplay_published=false damage_targets=0");
        }
        finally
        {
            foreach (var clone in clones) UnityEngine.Object.Destroy(clone);
        }

        TimberbornComputeFireSimulator Create(FireSimSnapshot snapshot)
        {
            // ComputeShader buffer bindings are mutable. Each unpublished backend owns a clone.
            var clone = UnityEngine.Object.Instantiate(shader);
            clones.Add(clone);
            return TimberbornComputeFireSimulator.CreateFromSnapshot(snapshot, clone, log);
        }
    }

    private sealed class RejectHazards : ITimberbornStoredGoodHazardConsequenceSink
    {
        public TimberbornStoredGoodHazardConsequenceResult ApplyHazards(TimberbornStoredGoodBurnTarget target,
            TimberbornStoredGoodBurnConsequence consequence, IReadOnlyList<TimberbornStoredGoodHazardStack> hazardStacks) =>
            throw new InvalidOperationException("Unpublished owned staging must never deliver native hazards.");
    }
}
#endif
