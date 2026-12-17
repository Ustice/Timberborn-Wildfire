using Wildfire.Core;
using Wildfire.Timberborn.Resources;

namespace Wildfire.Timberborn.Persistence;

public sealed partial class TimberbornOwnedWorldSession<TSimulator>
    where TSimulator : class, IGpuFireSimulator, IFireSimSnapshotSimulator, IDisposable
{
    /// <summary>Stage a genuinely new fire world. Never use this entry as fallback after failed restore.</summary>
    internal static TimberbornOwnedWorldSession<TSimulator> PrepareInitial(FireGrid grid,
        Func<FireGrid, TimberbornInitialWorldCapture> captureDuringScope,
        Func<TimberbornInitialWorldCapture, TimberbornInitialOwnedPlan> compose,
        Func<FireSimSnapshot, TSimulator> createSimulator, TimberbornOwnedNativeEffects effects,
        INativeResourceMutationGuard guard)
    {
        if (captureDuringScope is null) throw new ArgumentNullException(nameof(captureDuringScope));
        if (compose is null) throw new ArgumentNullException(nameof(compose));
        if (createSimulator is null) throw new ArgumentNullException(nameof(createSimulator));
        if (guard is null) throw new ArgumentNullException(nameof(guard));
        return guard.CaptureAtRest(() =>
        {
            var capture = captureDuringScope(grid) ?? throw new InvalidOperationException("No initial native capture returned.");
            if (capture.Grid != grid) throw new ArgumentException("Initial capture belongs to a different grid.");
            if (capture.Environment.OwnedDomain is null)
                throw new NotSupportedException("Owned initial formation requires explicit native total-world domain evidence.");
            var inventories = capture.InventoryDeclarations ?? throw new NotSupportedException("Initial formation requires explicit original inventory declaration evidence.");
            inventories.RequireSupportedMaterialBodies(capture.Bodies);
            var plan = compose(capture) ?? throw new InvalidOperationException("No explicit initial accounting plan returned.");
            var compiled = TimberbornInitialBodyCompiler.Compile(capture, plan.Bodies);
            var environment = TimberbornInitialEnvironmentProjection.Project(capture.Environment);
            var registry = new TimberbornNativeMaterialRegistry(environment.MaterialBaseline);
            TimberbornHarvestedTreeMaterial.BindInitialFootprints(registry, capture.Bodies);
            registry.Reconcile(compiled.Projections, Array.Empty<Guid>());
            var damage = compiled.CreateDamage(grid);
            var consumer = TimberbornOwnedDeltaConsumer.CreateWithCompleteNativeDefinitionsDuringCapture(registry, damage, effects, guard, capture.Bodies, inventories);
            var initial = TimberbornInitialSimulationAssembly.Build(registry, environment, plan);
            var bindings = registry.CaptureBindings();
            var consequences = TimberbornWildfirePersistenceCodec.CaptureConsequences(damage);
            var history = consumer.CopyHistoryDuringCapture();
            history.ValidateAssociation(initial, bindings, consequences);
            _ = new TimberbornOwnedMaterialSnapshot(initial, bindings, history);
#if !WILDFIRE_COLD_LAYOUT
            // Publish the same sealed damage profiles used by complete restore.
            // General registrations have mutable descriptors and would require
            // another full accounting comparison on every unchanged tick.
            bool rememberLayout = !capture.Bodies.Any(body => body.IsHarvestedTree);
            if (rememberLayout)
            {
                damage = TimberbornBurnDamageService.CreateFromCompleteSavedOwnedDefinitions(grid, history,
                    consequences, capture.Bodies, inventories);
                consumer = TimberbornOwnedDeltaConsumer.CreateFromHistory(registry, damage, effects, guard, history);
            }
#endif
            TSimulator? simulator = null;
            try
            {
                // A factory receives its own mutable array copy; it cannot rewrite our expected initial authority.
                simulator = createSimulator(FireSimSnapshotValidation.ValidateAndClone(initial))
                    ?? throw new InvalidOperationException("No new initial simulator returned.");
                if (simulator.Width != grid.Width || simulator.Height != grid.Height || simulator.Depth != grid.Depth ||
                    simulator.SnapshotCapability != FireSimSnapshotCapability.CompleteMaterialHistory)
                    throw new ArgumentException("Initial simulator must retain complete material history on the captured grid.");
                var actual = FireSimSnapshotValidation.ValidateAndClone(simulator.CaptureSnapshot());
                FireSimSnapshotInspection.RequireUnchanged(initial, actual);
                // This invokes native liveness callbacks; the complete reread below must follow it.
                consumer.CopyHistoryDuringCapture().ValidateAssociation(actual, bindings, consequences);
                var final = captureDuringScope(grid) ?? throw new InvalidOperationException("No final native capture returned.");
                if (!capture.SameReadings(final)) throw new ArgumentException("Native world changed during initial staging; no session was published.");
                FireSimSnapshotInspection.RequireUnchanged(initial,
                    FireSimSnapshotValidation.ValidateAndClone(simulator.CaptureSnapshot()));
                var session = new TimberbornOwnedWorldSession<TSimulator>(simulator, registry, damage, consumer, guard, effects, TimberbornDesiredWorldCapability.CompleteStaged);
#if !WILDFIRE_COLD_LAYOUT
                // Initial accounting has no independent lifecycle observations.
                // A cut tree needs generation and remnant checks on its first read.
                if (rememberLayout) session.RememberLoadedLayout(capture, history);
#endif
                return session;
            }
            catch
            {
                simulator?.Dispose();
                throw;
            }
        });
    }
}
