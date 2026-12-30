namespace Wildfire.Timberborn.Consequences;

public sealed partial class TimberbornBurnDamageService
{
    /// <summary>Each normalized loss belongs to its original owner, even after the cell changes hands.</summary>
    internal TimberbornBurnDamageApplySummary ApplyOwnedDamage(
        uint tick, ReadOnlySpan<TimberbornOwnedBurnDecision> decisions, int replaySuppressedCount)
    {
        // Exact replays have already been removed before resolving candidates.
        var hits = new DamageBatch(decisions.Length + replaySuppressedCount, replaySuppressedCount);
        foreach (ref readonly var item in decisions)
        {
            var hit = new CellHit(item.Decision);
            if (hit.Units <= 0) continue;
            if (!_states.ContainsKey(item.TargetKey))
                throw new InvalidOperationException("An owned burn registration disappeared after batch preflight.");
            hits.Add(item.TargetKey, hit);
        }
        return ApplyHits(tick, hits);
    }

    public TimberbornBurnDamageApplySummary ApplyDamage(
        uint tick, IReadOnlyList<TimberbornFireCellDeltaDecision> decisions)
    {
        if (decisions is null) throw new ArgumentNullException(nameof(decisions));

        // Legacy reports lack slot provenance. Only the strongest loss at
        // each cell contributes, even when several reports name that cell.
        var hits = new DamageBatch(decisions.Count, 0);
        var cells = decisions.Select(d => new CellHit(d)).Where(hit => hit.Units > 0).GroupBy(hit => hit.Index);
        foreach (var cell in cells)
        {
            if (!TargetKeyByCellIndex.TryGetValue(cell.Key, out var owner))
            {
                hits.Unresolved += cell.Count();
                continue;
            }
            hits.Add(owner, cell.Aggregate(CellHit.Strongest), cell.Count());
        }
        return ApplyHits(tick, hits);
    }

    private readonly record struct CellHit(int Index, int Units, int Heat)
    {
        internal CellHit(TimberbornFireCellDeltaDecision decision)
            : this(decision.CellIndex, decision.OldFuel - decision.NewFuel, decision.NewHeat) { }

        internal static CellHit Strongest(CellHit a, CellHit b)
        {
            if (a.Units != b.Units) return a.Units > b.Units ? a : b;
            if (a.Heat != b.Heat) return a.Heat > b.Heat ? a : b;
            return a.Index <= b.Index ? a : b;
        }
    }

    // Retain first-hit order. The event points at the strongest individual
    // loss, while damage spends the sum of all contributions up to capacity.
    private sealed class TargetDamage
    {
        internal readonly TimberbornBurnDamageTargetKey Key;
        internal CellHit Source;
        internal long Total;

        internal TargetDamage(TimberbornBurnDamageTargetKey key, CellHit first)
        {
            Key = key;
            Source = first;
            Total = first.Units;
        }
    }

    private sealed class DamageBatch
    {
        private readonly Dictionary<TimberbornBurnDamageTargetKey, TargetDamage> _byKey = new();
        internal readonly List<TargetDamage> Targets = new();
        internal readonly int Considered;
        internal int Unresolved;
        internal int Resolved { get; private set; }
        internal int Suppressed { get; private set; }

        internal DamageBatch(int considered, int replays)
        {
            Considered = considered;
            Suppressed = replays;
        }

        internal void Add(TimberbornBurnDamageTargetKey key, CellHit hit, int reports = 1)
        {
            Resolved += reports;
            Suppressed += reports - 1;
            if (!_byKey.TryGetValue(key, out var target))
            {
                target = new(key, hit);
                _byKey.Add(key, target);
                Targets.Add(target);
                return;
            }
            target.Source = CellHit.Strongest(target.Source, hit);
            target.Total += hit.Units;
        }
    }

    private TimberbornBurnDamageApplySummary ApplyHits(uint tick, DamageBatch hits)
    {
        var events = new Dictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageAppliedEvent>(hits.Targets.Count);
        long total = 0;
        foreach (var target in hits.Targets)
        {
            if (!_states.TryGetValue(target.Key, out var state)) continue;
            int applied = (int)Math.Min(target.Total, state.RemainingCapacity);
            if (applied == 0) continue;

            var updated = state with { DamageTaken = state.DamageTaken + applied, LastDamagedTick = tick };
            UpdateState(updated);
            events.Add(target.Key, new(target.Key, state.SpecId, target.Source.Index,
                applied, updated.DamageTaken, updated.DamageCapacity, tick));
            total += applied;
        }
        _lastAppliedEventsByTargetKey = events;
        LastApplySummary = new TimberbornBurnDamageApplySummary(
            Tick: tick,
            ConsideredCellCount: hits.Considered,
            DamageCandidateCellCount: hits.Resolved + hits.Unresolved,
            ResolvedTargetCellCount: hits.Resolved,
            UnresolvedCellCount: hits.Unresolved,
            DuplicateCellSuppressedCount: hits.Suppressed,
            DamageAppliedTargetCount: events.Count,
            TotalDamageApplied: checked((int)total),
            PersistenceWriteCount: events.Count);
        if (_logSink is not NullTimberbornFireLogSink) _logSink.Info(LastApplySummary.ToLogToken());
        return LastApplySummary;
    }
}
