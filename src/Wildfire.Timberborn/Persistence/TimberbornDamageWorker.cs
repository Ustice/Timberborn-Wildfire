using System.Diagnostics;
using Wildfire.Core;

namespace Wildfire.Timberborn.Persistence;

public sealed partial class TimberbornOwnedWorldSession<TSimulator>
{
    // Compile only the immutable observations and previous registrations.
    // Neither the native read nor any simulator work leaves the calling thread.
    private sealed record DamageWork(FireGrid Grid, TimberbornOwnedConsequenceSnapshot History,
        TimberbornConsequencePersistenceSnapshot Consequences, IReadOnlyList<TimberbornInitialMaterialBody> Bodies,
        TimberbornInventoryDeclarationCapture Inventories, TimberbornBurnDamageService? Previous)
    {
        internal TimberbornBurnDamageService Build() =>
            TimberbornBurnDamageService.CreateFromCompleteSavedOwnedDefinitions(
                Grid, History, Consequences, Bodies, Inventories, Previous);

        // Small colonies and unguarded reads stay serial. The previous
        // registrations are stable only under the native planning guard.
        internal bool CanParallelize => Previous is not null && Bodies.Count >= 4096;

        internal Task<TimberbornBurnDamageService>? Start()
        {
#if WILDFIRE_DAMAGE_WORKER
            return Previous is null ? null : Task.Run(Measure);
#else
            return CanParallelize && Environment.ProcessorCount > 1 ? Task.Run(Build) : null;
#endif
        }

#if WILDFIRE_DAMAGE_WORKER
        internal long Started { get; private set; }
        internal long Ended { get; private set; }
        internal int Thread { get; private set; }

        private TimberbornBurnDamageService Measure()
        {
            Thread = Environment.CurrentManagedThreadId;
            Started = Stopwatch.GetTimestamp();
            var damage = Build();
            Ended = Stopwatch.GetTimestamp();
            return damage;
        }
#endif
    }

#if WILDFIRE_DAMAGE_WORKER
    private long _damageDuration, _damageOverlap;
#endif

    private TimberbornBurnDamageService FinishDamage(Task<TimberbornBurnDamageService>? worker, DamageWork work)
    {
        if (worker is null) return work.Build();
#if WILDFIRE_DAMAGE_WORKER
        long mainEnd = Stopwatch.GetTimestamp();
#endif
        var damage = worker.GetAwaiter().GetResult();
#if WILDFIRE_DAMAGE_WORKER
        if (work.Thread == Environment.CurrentManagedThreadId)
            throw new InvalidOperationException("Damage experiment ran inline.");
        _damageDuration = work.Ended - work.Started;
        _damageOverlap = Math.Max(0, Math.Min(mainEnd, work.Ended) - work.Started);
#endif
        return damage;
    }
}
