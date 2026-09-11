#if WILDFIRE_DEVELOPMENT_QA
using System.Security.Cryptography;
using System.Text;
using Timberborn.EntitySystem;
using Timberborn.ConstructionSites;
using Timberborn.TerrainPhysics;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.Resources;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Timberborn.Qa;

/// <summary>Explicit development-only owned session for copied-world lifecycle verification.</summary>
internal sealed class TimberbornOwnedQaSession : IDisposable
{
    private readonly TimberbornInitialWorldProjectionProvider _capture;
    private readonly NativeResourceCoordinator _guard;
    private readonly TimberbornOwnedNativeEffects _effects;
    private readonly TimberbornOwnedPresentationApi _presentation;
    private readonly TimberbornOwnedStructureClosureApi _structures;
    private readonly TimberbornOwnedStructureRebuildApi _rebuild;
    private readonly ITimberbornFireLogSink _log;
    private readonly TimberbornComputeShaderLoader _loader;
    private readonly List<ComputeShader> _shaders = new();
    private TimberbornOwnedWorldSession<TimberbornComputeFireSimulator>? _session;

    internal TimberbornOwnedQaSession(FireGrid grid, TimberbornInitialWorldProjectionProvider capture,
        NativeResourceCoordinator guard, EntityRegistry entities, EntityService entityService, ITimberbornFireLogSink log,
        ConstructionFactory construction, ITerrainPhysicsService physics, TimberbornWildfirePersistenceSnapshot? saved = null)
    {
        _capture = capture; _guard = guard; _log = log; _loader = new(log);
        _structures = new(entities);
        _rebuild = new(entities, entityService, construction, physics);
        var trees = TimberbornTextureTreeBurnConsequenceApi.CreateOwned(entities, log);
        var crops = new TimberbornTextureCropBurnConsequenceApi(entities, entityService, log);
        _presentation = new(trees, crops);
        _effects = new(new TimberbornOwnedBodyLiveness(entities), trees, crops,
            new TimberbornOwnedStorageInventoryApi(entities), new RejectHazards());
        try
        {
            _session = saved is null
                ? TimberbornOwnedWorldSession<TimberbornComputeFireSimulator>.PrepareInitial(grid, capture.CaptureDuringScope,
                    world => TimberbornNativeInitialAccounting.Compose(world, FireSimParameters.Default, 0), Create, _effects, guard)
                : TimberbornOwnedWorldSession<TimberbornComputeFireSimulator>.PrepareCompleteRestore(saved,
                    Create, capture.CaptureForRestoreDuringScope, _effects, guard);
        }
        catch { Dispose(); throw; }
    }

    internal string Step()
    {
        var step = RequireSession().AdvanceNativeWorld(_capture.CaptureForLifecycleDuringScope);
        var structures = step is null ? default : RequireSession().SynchronizeStructureClosure(_structures);
        return step is null ? "owned_status=deferred" : $"owned_status=stepped tick={step.Value.Step.Tick} " +
            $"deltas={step.Value.Step.Deltas.Count} damage_targets={step.Value.Consequences.Damage.DamageAppliedTargetCount} " +
            $"stored_items_destroyed={step.Value.Consequences.Storage.DestroyedItems} structures_closed={structures.Closed} " +
            $"structure_closure_unavailable={structures.Unavailable} gameplay_published=false";
    }

    internal string Rebuild(int index)
    {
        // Full current native definition/placement reread before preparing this exact owner.
        Snapshot();
        var replacement = RequireSession().RebuildDestroyedStructure(index, _rebuild);
        return $"owned_status=reconstruction_created replacement={replacement} material_salvage=0 " +
            "full_native_cost_required=true reconciliation_required=true gameplay_published=false";
    }

    internal string ReadCell(int index) => _guard.CaptureAtRest(() =>
    {
        var simulation = RequireSession().Simulator.CaptureSnapshot();
        if (index < 0 || index >= simulation.Grid.CellCount) throw new ArgumentOutOfRangeException(nameof(index));
        ushort cell = simulation.Cells[index];
        uint target = simulation.TargetIds[index];
        var owner = RequireSession().Registry.CaptureBindings().Entities.SingleOrDefault(entity => entity.TargetId == target);
        return $"owned_status=cell tick={simulation.Tick} index={index} packed={cell} fuel={PackedCell.Fuel(cell)} " +
            $"heat={PackedCell.Heat(cell)} water={PackedCell.Water(cell)} target={target} slot={simulation.SlotIds[index]} entity={owner?.EntityId.ToString() ?? "none"} " +
            (owner is null ? "structure_closure_available=false" : _structures.Describe(owner.EntityId));
    });

    // Deliberate fixture preparation only; this does not change native soil moisture or refuel material.
    internal string Dry(int index)
    {
        var session = RequireSession();
        _guard.CaptureAtRest(() =>
        {
            var simulation = session.Simulator.CaptureSnapshot();
            if (index < 0 || index >= simulation.Grid.CellCount || simulation.TargetIds[index] == 0)
                throw new ArgumentException("Owned drying requires an active material cell.");
            session.Simulator.RegisterChange(new(index, SetWater: 0));
            return true;
        });
        return $"owned_status=drying_queued index={index}";
    }

    internal string Ignite(int index)
    {
        var session = RequireSession();
        _guard.CaptureAtRest(() =>
        {
            var simulation = session.Simulator.CaptureSnapshot();
            if (index < 0 || index >= simulation.Grid.CellCount || simulation.TargetIds[index] == 0 ||
                PackedCell.Fuel(simulation.Cells[index]) == 0)
                throw new ArgumentException("Owned ignition requires an active fueled material cell.");
            session.Simulator.RegisterChange(new(index, Ignite: true));
            return true;
        });
        return $"owned_status=ignition_queued index={index}";
    }

    internal string VerifyRestore()
    {
        var expected = Snapshot();
        var encoded = TimberbornWildfirePersistenceCodec.Encode(expected);
        int firstTemporary = _shaders.Count;
        try
        {
            using var restored = TimberbornOwnedWorldSession<TimberbornComputeFireSimulator>.PrepareCompleteRestore(
                TimberbornWildfirePersistenceCodec.Decode(encoded), Create, _capture.CaptureForRestoreDuringScope, _effects, _guard);
            var actual = TimberbornWildfirePersistenceCodec.Encode(restored.Capture(expected.AshField, expected.BeaverBehavior));
            if (!string.Equals(encoded, actual, StringComparison.Ordinal)) throw new InvalidOperationException("Owned lifecycle restore changed complete saved authority.");
            return Describe("restored_exact");
        }
        finally
        {
            foreach (var shader in _shaders.Skip(firstTemporary)) UnityEngine.Object.Destroy(shader);
            _shaders.RemoveRange(firstTemporary, _shaders.Count - firstTemporary);
        }
    }

    internal string Describe(string status = "ready")
    {
        var snapshot = Snapshot();
        var owned = snapshot.OwnedMaterial!; var simulation = owned.CaptureSimulation();
        var encoded = TimberbornWildfirePersistenceCodec.Encode(snapshot);
        using var sha = SHA256.Create();
        var hash = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(encoded))).Replace("-", "").ToLowerInvariant();
        return $"owned_status={status} tick={simulation.Tick} owners={owned.History!.Owners.Count} " +
            $"retired={owned.History.Owners.Count(owner => owner.Retention == OwnedBodyRetention.RetiredNativeOwner)} " +
            $"archives={simulation.MaterialAuthority.Archives.Length} known_slots={simulation.MaterialAuthority.KnownSlots.Length} " +
            $"damage={snapshot.Consequences.BurnDamageStates.Sum(entry => entry.DamageTaken)} sha256={hash} gameplay_published=false";
    }

    internal string EncodeCurrentSnapshot() => TimberbornWildfirePersistenceCodec.Encode(Snapshot());

    internal string RestorePresentation()
    {
        var results = RequireSession().Consumer.RehydratePresentation(_presentation);
        var structures = RequireSession().SynchronizeStructureClosure(_structures);
        return $"presentation_applied={results.Count(result => result == OwnedPresentationResult.Applied)} " +
            $"presentation_already_satisfied={results.Count(result => result == OwnedPresentationResult.AlreadySatisfied)} " +
            $"presentation_unavailable={results.Count(result => result == OwnedPresentationResult.Unavailable)} " +
            $"presentation_not_live={results.Count(result => result == OwnedPresentationResult.NotLive)} " +
            $"structures_closed={structures.Closed} structure_closure_unavailable={structures.Unavailable}";
    }

    private TimberbornWildfirePersistenceSnapshot Snapshot()
    {
        var empty = TimberbornWildfirePersistenceSnapshot.Empty;
        return RequireSession().CaptureCurrentWorld(empty.AshField, empty.BeaverBehavior, _capture.CaptureForRestoreDuringScope);
    }
    private TimberbornOwnedWorldSession<TimberbornComputeFireSimulator> RequireSession() =>
        _session ?? throw new InvalidOperationException("No development owned session is active.");
    private TimberbornComputeFireSimulator Create(FireSimSnapshot snapshot)
    {
        var shader = UnityEngine.Object.Instantiate(_loader.Load()); _shaders.Add(shader);
        return TimberbornComputeFireSimulator.CreateFromSnapshot(snapshot, shader, _log);
    }
    public void Dispose()
    {
        if (!_guard.IsIndeterminate) _guard.TransferInventory(_structures.Release);
        _session?.Dispose(); _session = null;
        foreach (var shader in _shaders) UnityEngine.Object.Destroy(shader);
        _shaders.Clear(); _loader.Dispose();
    }
    private sealed class RejectHazards : ITimberbornStoredGoodHazardConsequenceSink
    {
        public TimberbornStoredGoodHazardConsequenceResult ApplyHazards(TimberbornStoredGoodBurnTarget target,
            TimberbornStoredGoodBurnConsequence consequence, IReadOnlyList<TimberbornStoredGoodHazardStack> hazardStacks) =>
            throw new InvalidOperationException("Owned lifecycle QA has no hazardous-stock delivery binding.");
    }
}
#endif
