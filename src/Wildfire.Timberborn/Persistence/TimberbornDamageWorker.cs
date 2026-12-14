#if WILDFIRE_DAMAGE_WORKER
using System.Threading.Tasks;
using System.Diagnostics;

namespace Wildfire.Timberborn.Persistence;

public sealed partial class TimberbornOwnedWorldSession<TSimulator>
{
    private long _damageDuration, _damageOverlap;

    // Disposable QA builds only. The concurrent branch receives copied facts
    // and reads the previous service's registrations under the dispatch guard.
    // Both branches finish before the guard can end, including on failure.
    private (TimberbornOwnedRemnantValidation.Plan, TimberbornNativeMaterialRegistry, TimberbornBurnDamageService)
        StageWithDamageWorker(OwnedWorldCheckpoint checkpoint, TimberbornOwnedRestoreObservation current,
            bool requireExistingBindings, bool guarded)
    {
        var grid = checkpoint.Simulation.Grid;
        var history = checkpoint.History;
        var consequences = checkpoint.Consequences;
        var bodies = current.RetainedBodies;
        var inventories = current.InventoryDeclarations;
        var previous = guarded ? Damage : null;
        var caller = Environment.CurrentManagedThreadId;
        var worker = guarded ? Task.Run(() =>
        {
            if (Environment.CurrentManagedThreadId == caller)
                throw new InvalidOperationException("Damage experiment did not run on a separate worker.");
            long start = Stopwatch.GetTimestamp();
            var service = TimberbornBurnDamageService.CreateFromCompleteSavedOwnedDefinitions(
                grid, history, consequences, bodies, inventories, previous);
            return (service, start, end: Stopwatch.GetTimestamp());
        }) : null;

        long mainStart = Stopwatch.GetTimestamp();
        TimberbornOwnedRemnantValidation.Plan projection;
        TimberbornNativeMaterialRegistry registry;
        try
        {
            TimberbornOwnedRemnantValidation.RequireRetainedHarvestState(checkpoint.Bindings, current);
            projection = TimberbornOwnedRemnantValidation.CreatePlan(current, history, consequences);
            MarkStage("project");
            registry = StageRegistry(current.CurrentWorld.Environment, checkpoint.Bindings, bodies,
                projection.Projections, requireExistingBindings);
            MarkStage("registry");
        }
        catch (Exception mainError)
        {
            try { worker?.GetAwaiter().GetResult(); }
            catch (Exception workerError) { throw new AggregateException(mainError, workerError); }
            throw;
        }
        long mainEnd = Stopwatch.GetTimestamp();
        TimberbornBurnDamageService damage;
        if (worker is null)
            damage = TimberbornBurnDamageService.CreateFromCompleteSavedOwnedDefinitions(grid, history, consequences, bodies, inventories);
        else
        {
            var result = worker.GetAwaiter().GetResult();
            damage = result.service;
            _damageDuration = result.end - result.start;
            _damageOverlap = Math.Max(0, Math.Min(mainEnd, result.end) - Math.Max(mainStart, result.start));
        }
        // In this experiment the damage stage measures only the remaining wait.
        MarkStage("damage");
        return (projection, registry, damage);
    }
}
#endif
