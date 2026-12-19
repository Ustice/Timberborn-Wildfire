using System.Collections.ObjectModel;
using Wildfire.Core;

namespace Wildfire.Timberborn.Consequences;

public sealed partial class TimberbornBurnDamageService : ITimberbornBurnDamageSink, ITimberbornBurnDamageTargetStateProvider
{
    private readonly TimberbornBurnDamageDescriptorCatalog _descriptorCatalog;
    private readonly TimberbornBurnDamageCapacityCalculator _capacityCalculator;
    private readonly ITimberbornFireLogSink _logSink;
    private Dictionary<string, TimberbornBurnDamageDescriptor> _dynamicDescriptorsBySpecId =
        new(StringComparer.Ordinal);
    // Only UpdateState and ReplaceStates may write to the published ledger.
    private Dictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageTargetState> _states = new();
    private Dictionary<TimberbornBurnDamageTargetKey, RegisteredTarget> _registrations = new();
    private FireGrid? _grid;
    private IReadOnlyDictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageAppliedEvent> _lastAppliedEventsByTargetKey =
        new Dictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageAppliedEvent>();
    private IReadOnlyDictionary<int, TimberbornBurnDamageTargetKey> _targetKeyByCellIndex =
        new Dictionary<int, TimberbornBurnDamageTargetKey>();

    public TimberbornBurnDamageService(
        TimberbornBurnDamageDescriptorCatalog descriptorCatalog,
        TimberbornBurnDamageCapacityCalculator? capacityCalculator = null,
        ITimberbornFireLogSink? logSink = null)
    {
        _descriptorCatalog = descriptorCatalog ?? throw new ArgumentNullException(nameof(descriptorCatalog));
        _capacityCalculator = capacityCalculator ?? new TimberbornBurnDamageCapacityCalculator();
        _logSink = logSink ?? NullTimberbornFireLogSink.Instance;
        LastRegistrationSummary = TimberbornBurnDamageRegistrationSummary.Empty;
        LastApplySummary = TimberbornBurnDamageApplySummary.Empty;
    }

    public TimberbornBurnDamageRegistrationSummary LastRegistrationSummary { get; private set; }

    public TimberbornBurnDamageApplySummary LastApplySummary { get; private set; }

    private ReadOnlyDictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageTargetState>? _view;
    public IReadOnlyDictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageTargetState> States => _view ??= new(_states);

    // A revision belongs to one ledger until the next hit, restore or
    // registration. Allocate once per observed version, not once per hit.
    internal sealed class DamageRevision { }
    private DamageRevision? _damageRevision;
    internal DamageRevision CurrentDamageRevision => _damageRevision ??= new();

    private void UpdateState(TimberbornBurnDamageTargetState state)
    {
        _states[state.TargetKey] = state;
        _damageRevision = null;
    }

    private void ReplaceStates(Dictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageTargetState> states)
    {
        _states = states;
        _damageRevision = null;
        _view = null;
        _restoredOwners = null;
    }

    public IReadOnlyDictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageAppliedEvent> LastAppliedEventsByTargetKey =>
        _lastAppliedEventsByTargetKey;

    public IReadOnlyDictionary<int, TimberbornBurnDamageTargetKey> TargetKeyByCellIndex => _targetKeyByCellIndex;

    public bool TryGetStateForCell(int cellIndex, out TimberbornBurnDamageTargetState state)
    {
        if (_targetKeyByCellIndex.TryGetValue(cellIndex, out TimberbornBurnDamageTargetKey targetKey) &&
            _states.TryGetValue(targetKey, out state!))
        {
            return true;
        }

        state = default!;
        return false;
    }

    public bool TryGetState(TimberbornBurnDamageTargetKey targetKey, out TimberbornBurnDamageTargetState state)
    {
        return _states.TryGetValue(targetKey, out state!);
    }

    internal int GetDestructionThreshold(TimberbornBurnDamageTargetKey targetKey)
    {
        var registration = _registrations[targetKey];
        if (registration.TreeMortalityThreshold is int threshold) return threshold;
        return registration.Descriptor.BurnableProfile is { Known: true } profile
            ? profile.DamageCapacity
            : _states[targetKey].DamageCapacity;
    }

    public bool TryGetAppliedEvent(
        TimberbornBurnDamageTargetKey targetKey,
        out TimberbornBurnDamageAppliedEvent appliedEvent)
    {
        return _lastAppliedEventsByTargetKey.TryGetValue(targetKey, out appliedEvent!);
    }

    public TimberbornBurnDamageRegistrationSummary RegisterTargets(
        FireGrid grid,
        IEnumerable<TimberbornBurnDamageTargetRegistration> registrations)
    {
        return RegisterTargets(grid, registrations, Array.Empty<TimberbornBurnDamageDescriptor>());
    }

    public TimberbornBurnDamageRegistrationSummary RegisterTargets(
        FireGrid grid,
        IEnumerable<TimberbornBurnDamageTargetRegistration> registrations,
        IEnumerable<TimberbornBurnDamageDescriptor> dynamicDescriptors)
    {
        if (registrations is null)
        {
            throw new ArgumentNullException(nameof(registrations));
        }

        if (dynamicDescriptors is null)
        {
            throw new ArgumentNullException(nameof(dynamicDescriptors));
        }

        Dictionary<string, TimberbornBurnDamageDescriptor> descriptors = new(_dynamicDescriptorsBySpecId, StringComparer.Ordinal);
        foreach (TimberbornBurnDamageDescriptor descriptor in dynamicDescriptors)
        {
            descriptors[descriptor.SpecId] = descriptor;
        }

        Dictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageTargetState> states = new();
        Dictionary<TimberbornBurnDamageTargetKey, RegisteredTarget> targets = new();
        foreach (TimberbornBurnDamageTargetRegistration target in registrations)
        {
            TargetStateBuildResult result = BuildState(grid, target, descriptors);
            // Duplicate identities are invalid even when their cells do not overlap.
            states.Add(target.TargetKey, result.State);
            targets.Add(target.TargetKey, CreateRegistration(target, result));
        }

        PublishRegistration(grid, targets, states, Array.Empty<TimberbornBurnDamageTargetKey>(), reset: true);
        _dynamicDescriptorsBySpecId = descriptors;
        return LastRegistrationSummary;
    }

    /// <summary>
    /// Adds a new identity or updates an existing identity's footprint/priority and resumes eligibility.
    /// Existing material/accounting profiles must match exactly: changing capacity or spec requires
    /// an explicit accounting policy, not an ownership refresh that might heal or refill a target.
    /// </summary>
    public void UpsertTarget(FireGrid grid, TimberbornBurnDamageTargetRegistration target)
    {
        if (_grid.HasValue && _grid.Value != grid)
        {
            throw new ArgumentException("Incremental registration must use the initialized fire grid.", nameof(grid));
        }

        TargetStateBuildResult result = BuildState(grid, target, _dynamicDescriptorsBySpecId);
        TimberbornBurnDamageTargetState updated = result.State;
        if (_states.TryGetValue(target.TargetKey, out TimberbornBurnDamageTargetState previous))
        {
            RequireUnchangedProfile(previous, updated, _registrations[target.TargetKey].Descriptor, result.Descriptor);
            updated = updated with { DamageTaken = previous.DamageTaken, LastDamagedTick = previous.LastDamagedTick };
        }

        Dictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageTargetState> states = new(_states)
        {
            [target.TargetKey] = updated,
        };
        Dictionary<TimberbornBurnDamageTargetKey, RegisteredTarget> targets = new(_registrations)
        {
            [target.TargetKey] = CreateRegistration(target, result),
        };
        PublishRegistration(grid, targets, states, new[] { target.TargetKey });
    }

    /// <summary>Removes cell eligibility while retaining damage and registration for a later upsert.</summary>
    public bool SuspendTarget(TimberbornBurnDamageTargetKey targetKey)
    {
        if (!_registrations.TryGetValue(targetKey, out RegisteredTarget target) || !target.IsActive)
        {
            return false;
        }

        Dictionary<TimberbornBurnDamageTargetKey, RegisteredTarget> targets = new(_registrations)
        {
            [targetKey] = target with { IsActive = false },
        };
        PublishRegistration(_grid!.Value, targets, _states, new[] { targetKey });
        return true;
    }

    /// <summary>Retires a deleted identity and its damage; underlying overlapping owners become eligible.</summary>
    public bool RemoveTarget(TimberbornBurnDamageTargetKey targetKey)
    {
        if (!_registrations.ContainsKey(targetKey))
        {
            return false;
        }

        Dictionary<TimberbornBurnDamageTargetKey, RegisteredTarget> targets = new(_registrations);
        Dictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageTargetState> states = new(_states);
        targets.Remove(targetKey);
        states.Remove(targetKey);
        PublishRegistration(_grid!.Value, targets, states, new[] { targetKey });
        return true;
    }

    private static RegisteredTarget CreateRegistration(
        TimberbornBurnDamageTargetRegistration target,
        TargetStateBuildResult result)
    {
        return new RegisteredTarget(
            target.OwnershipPriority,
            IsActive: true,
            result.IsUnknownSpec,
            DuplicateCellCount: target.OwnedCells.Count - result.State.OwnedCellIndices.Count,
            result.Descriptor, target.TreeMortalityThreshold);
    }

    private void PublishRegistration(
        FireGrid grid,
        Dictionary<TimberbornBurnDamageTargetKey, RegisteredTarget> targets,
        Dictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageTargetState> states,
        IReadOnlyCollection<TimberbornBurnDamageTargetKey> invalidatedEventKeys,
        bool reset = false)
    {
        // Project all derived state before publication. Retaining every contributor makes removal
        // and suspension reveal the same deterministic owner as initial registration.
        var missing = new HashSet<string>(StringComparer.Ordinal);
        int capacity = 0, maximum = 0, zero = 0, slots = 0;
        foreach (var state in states.Values)
        {
            capacity = checked(capacity + state.DamageCapacity);
            maximum = Math.Max(maximum, state.DamageCapacity);
            if (state.DamageCapacity == 0) zero++;
            for (int i = 0; i < state.MissingResourceIds.Count; i++) missing.Add(state.MissingResourceIds[i]);
            slots = checked(slots + state.OwnedCellIndices.Count);
        }
        // Trees and tall buildings contribute several cells. Size by footprint
        // before filling the map to avoid resizing it during every rebuild.
        var owners = new Dictionary<int, TimberbornBurnDamageTargetKey>(Math.Min(grid.CellCount, slots));
        var overlaps = new HashSet<int>();
        int duplicates = 0, unknown = 0;
        foreach (var pair in targets)
        {
            duplicates = checked(duplicates + pair.Value.DuplicateCellCount);
            if (pair.Value.IsUnknownSpec) unknown++;
            if (!pair.Value.IsActive) continue;
            var cells = states[pair.Key].OwnedCellIndices;
            for (int i = 0; i < cells.Count; i++)
            {
                int cell = cells[i];
                if (owners.TryAdd(cell, pair.Key)) continue;
                overlaps.Add(cell);
                var incumbent = owners[cell];
                int priority = pair.Value.OwnershipPriority.CompareTo(targets[incumbent].OwnershipPriority);
                if (priority > 0 || priority == 0 && string.CompareOrdinal(pair.Key.StableId, incumbent.StableId) < 0)
                    owners[cell] = pair.Key;
            }
        }
        TimberbornBurnDamageRegistrationSummary summary = new(
            TargetCount: targets.Count,
            OwnedCellCount: owners.Count,
            DuplicateOwnedCellCount: duplicates,
            OverlappingCellCount: overlaps.Count,
            UnknownSpecCount: unknown,
            MissingResourceCount: missing.Count,
            TotalDamageCapacity: capacity,
            MaxDamageCapacity: maximum,
            ZeroCapacityTargetCount: zero);
        Dictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageAppliedEvent> events = reset
            ? new()
            : _lastAppliedEventsByTargetKey.Where(pair => !invalidatedEventKeys.Contains(pair.Key))
                .ToDictionary(static pair => pair.Key, static pair => pair.Value);

        _grid = grid;
        _registrations = targets;
        ReplaceStates(states);
        _targetKeyByCellIndex = new System.Collections.ObjectModel.ReadOnlyDictionary<int, TimberbornBurnDamageTargetKey>(owners);
        _lastAppliedEventsByTargetKey = events;
        LastRegistrationSummary = summary;
        // LastApplySummary remains historical telemetry for the last ApplyDamage call. It is not
        // recomputed from the event cache, whose stale target entries are invalidated above.
        if (reset)
        {
            LastApplySummary = TimberbornBurnDamageApplySummary.Empty;
        }
        _logSink.Info(summary.ToLogToken());
    }

    private static void RequireUnchangedProfile(
        TimberbornBurnDamageTargetState previous,
        TimberbornBurnDamageTargetState updated,
        TimberbornBurnDamageDescriptor previousDescriptor,
        TimberbornBurnDamageDescriptor updatedDescriptor)
    {
        if (previous.SpecId != updated.SpecId || previous.TargetKind != updated.TargetKind ||
            previous.MaterialKind != updated.MaterialKind || previous.DamageCapacity != updated.DamageCapacity ||
            previous.FuelValue != updated.FuelValue || previous.Flammability != updated.Flammability ||
            !previous.MissingResourceIds.SequenceEqual(updated.MissingResourceIds) ||
            !previous.AccountedResourceIds.SequenceEqual(updated.AccountedResourceIds) ||
            previousDescriptor.BurnableProfile != updatedDescriptor.BurnableProfile ||
            !OrderedStacks(previousDescriptor.ResourceYields).SequenceEqual(OrderedStacks(updatedDescriptor.ResourceYields)) ||
            !OrderedStacks(previousDescriptor.ConstructionResources).SequenceEqual(OrderedStacks(updatedDescriptor.ConstructionResources)))
        {
            throw new InvalidOperationException(
                $"Target {previous.TargetKey} material/accounting profile changed. Incremental ownership refresh cannot change its spec or capacity.");
        }
    }

    private static IEnumerable<TimberbornBurnDamageResourceStack> OrderedStacks(
        IEnumerable<TimberbornBurnDamageResourceStack> stacks)
    {
        return stacks.OrderBy(static stack => stack.ResourceId, StringComparer.Ordinal).ThenBy(static stack => stack.Amount);
    }

    public TimberbornBurnDamageApplySummary ApplyDamage(
        uint tick,
        IReadOnlyList<TimberbornFireCellDeltaDecision> decisions)
    {
        if (decisions is null)
        {
            throw new ArgumentNullException(nameof(decisions));
        }

        TimberbornBurnDamageCellHit[] candidateHits = decisions
            .Select(CreateHit)
            .Where(static hit => hit.DamageUnits > 0)
            .ToArray();
        TimberbornBurnDamageCellHit[] resolvedHits = candidateHits
            .Where(hit => _targetKeyByCellIndex.ContainsKey(hit.CellIndex))
            .Select(hit => hit with { TargetKey = _targetKeyByCellIndex[hit.CellIndex] })
            .ToArray();
        // Legacy cell-routed reports lack durable slot provenance. Retain their historical per-cell
        // maximum policy explicitly; complete owned batches use ordered transition normalization.
        var distinct = resolvedHits.GroupBy(hit => (hit.TargetKey, hit.CellIndex))
            .Select(group => group.OrderByDescending(hit => hit.DamageUnits).ThenByDescending(hit => hit.Heat).First()).ToArray();
        return ApplyHits(tick, decisions.Count, candidateHits.Length, resolvedHits.Length, distinct,
            resolvedHits.Length - distinct.Length);
    }

    /// <summary>Applies preflighted original-owner decisions. Never resolves a current cell occupant.</summary>
    internal TimberbornBurnDamageApplySummary ApplyOwnedDamage(
        uint tick, IReadOnlyList<TimberbornOwnedBurnDecision> decisions, int replaySuppressedCount)
    {
        var hits = decisions.Select(item => CreateHit(item.Decision) with { TargetKey = item.TargetKey })
            .Where(hit => hit.DamageUnits > 0).ToArray();
        if (hits.Any(hit => !_states.ContainsKey(hit.TargetKey)))
            throw new InvalidOperationException("An owned burn registration disappeared after batch preflight.");
        return ApplyHits(tick, decisions.Count + replaySuppressedCount, hits.Length, hits.Length, hits, replaySuppressedCount);
    }

    private TimberbornBurnDamageApplySummary ApplyHits(uint tick, int consideredCount, int candidateCount,
        int resolvedCount, TimberbornBurnDamageCellHit[] contributions, int replaySuppressedCount)
    {
        TimberbornBurnDamageAppliedEvent[] appliedEvents = contributions
            .GroupBy(static hit => hit.TargetKey)
            .Select(static group =>
            {
                var representative = group.OrderByDescending(hit => hit.DamageUnits)
                    .ThenByDescending(hit => hit.Heat).ThenBy(hit => hit.CellIndex).First();
                // Only the body's capacity can be spent; saturate before converting the sum.
                return representative with { DamageUnits = (int)Math.Min(int.MaxValue, group.Sum(hit => (long)hit.DamageUnits)) };
            })
            .Select(hit => ApplyResolvedHit(tick, hit))
            .Where(static appliedEvent => appliedEvent.DamageApplied > 0)
            .ToArray();
        _lastAppliedEventsByTargetKey = appliedEvents.ToDictionary(static appliedEvent => appliedEvent.TargetKey);

        LastApplySummary = new TimberbornBurnDamageApplySummary(
            Tick: tick,
            ConsideredCellCount: consideredCount,
            DamageCandidateCellCount: candidateCount,
            ResolvedTargetCellCount: resolvedCount,
            UnresolvedCellCount: candidateCount - resolvedCount,
            DuplicateCellSuppressedCount: replaySuppressedCount,
            DamageAppliedTargetCount: appliedEvents.Length,
            TotalDamageApplied: appliedEvents.Sum(static appliedEvent => appliedEvent.DamageApplied),
            PersistenceWriteCount: appliedEvents.Length);
        _logSink.Info(LastApplySummary.ToLogToken());

        return LastApplySummary;
    }

    public IReadOnlyList<TimberbornBurnDamageStateSnapshot> CaptureState()
    {
        return _states.Values
            .OrderBy(static state => state.TargetKey.StableId)
            .Select(static state => state.ToSnapshot())
            .ToArray();
    }

    public void RestoreState(IEnumerable<TimberbornBurnDamageStateSnapshot> snapshots)
    {
        if (snapshots is null)
        {
            throw new ArgumentNullException(nameof(snapshots));
        }

        snapshots
            .ToList()
            .ForEach(snapshot =>
            {
                if (_states.TryGetValue(snapshot.TargetKey, out TimberbornBurnDamageTargetState state))
                {
                    UpdateState(state with
                    {
                        DamageTaken = Math.Clamp(snapshot.DamageTaken, 0, state.DamageCapacity),
                        LastDamagedTick = snapshot.LastDamagedTick,
                    });
                }
            });
    }

    private TargetStateBuildResult BuildState(
        FireGrid grid,
        TimberbornBurnDamageTargetRegistration target,
        IReadOnlyDictionary<string, TimberbornBurnDamageDescriptor> dynamicDescriptors)
    {
        if (target is null)
        {
            throw new ArgumentNullException(nameof(target));
        }
        if (string.IsNullOrWhiteSpace(target.TargetKey.StableId))
        {
            throw new ArgumentException("Registration requires a non-empty target identity.", nameof(target));
        }

        bool isKnownSpec;
        TimberbornBurnDamageDescriptor descriptor;
        if (target.DescriptorOverride is not null)
        {
            descriptor = target.DescriptorOverride;
            isKnownSpec = true;
        }
        else
        {
            isKnownSpec = dynamicDescriptors.TryGetValue(target.SpecId, out descriptor) ||
                _descriptorCatalog.TryLookup(target.SpecId, out descriptor);
        }

        TimberbornBurnDamageCapacity capacity = _capacityCalculator.Calculate(descriptor);
        int Index(TimberbornCellCoordinates cell) => grid.ToIndex(cell.X, cell.Y, cell.Z);
        int[] ownedCellIndices = target.OwnedCells.Count == 1
            ? new[] { Index(target.OwnedCells[0]) }
            : target.OwnedCells.Select(Index).Distinct().OrderBy(static index => index).ToArray();

        return new TargetStateBuildResult(
            new TimberbornBurnDamageTargetState(
                target.TargetKey,
                descriptor.SpecId,
                descriptor.TargetKind,
                descriptor.MaterialKind,
                capacity.Capacity,
                capacity.FuelValue,
                capacity.Flammability,
                DamageTaken: 0,
                LastDamagedTick: 0,
                OwnedCellIndices: ownedCellIndices,
                MissingResourceIds: capacity.MissingResourceIds.ToArray(),
                AccountedResourceIds: capacity.AccountedResourceIds.ToArray()),
            IsUnknownSpec: !isKnownSpec,
            descriptor);
    }

    private TimberbornBurnDamageAppliedEvent ApplyResolvedHit(uint tick, TimberbornBurnDamageCellHit hit)
    {
        if (!_states.TryGetValue(hit.TargetKey, out TimberbornBurnDamageTargetState state))
        {
            return new TimberbornBurnDamageAppliedEvent(hit.TargetKey, "", hit.CellIndex, 0, 0, 0, tick);
        }

        int damageApplied = Math.Min(hit.DamageUnits, state.RemainingCapacity);
        if (damageApplied <= 0)
        {
            return new TimberbornBurnDamageAppliedEvent(
                hit.TargetKey,
                state.SpecId,
                hit.CellIndex,
                0,
                state.DamageTaken,
                state.DamageCapacity,
                tick);
        }

        TimberbornBurnDamageTargetState updatedState = state with
        {
            DamageTaken = state.DamageTaken + damageApplied,
            LastDamagedTick = tick,
        };
        UpdateState(updatedState);

        return new TimberbornBurnDamageAppliedEvent(
            hit.TargetKey,
            state.SpecId,
            hit.CellIndex,
            damageApplied,
            updatedState.DamageTaken,
            updatedState.DamageCapacity,
            tick);
    }

    private static TimberbornBurnDamageCellHit CreateHit(TimberbornFireCellDeltaDecision decision)
    {
        int damageUnits = Math.Max(0, decision.OldFuel - decision.NewFuel);

        return new TimberbornBurnDamageCellHit(
            decision.CellIndex,
            default,
            DamageUnits: damageUnits,
            Heat: decision.NewHeat);
    }

    private sealed record RegisteredTarget(
        int OwnershipPriority,
        bool IsActive,
        bool IsUnknownSpec,
        int DuplicateCellCount,
        TimberbornBurnDamageDescriptor Descriptor,
        int? TreeMortalityThreshold,
        VerifiedDamageBody? Verified = null);

    private readonly record struct TimberbornBurnDamageCellHit(
        int CellIndex,
        TimberbornBurnDamageTargetKey TargetKey,
        int DamageUnits,
        int Heat);

    private sealed record TargetStateBuildResult(
        TimberbornBurnDamageTargetState State,
        bool IsUnknownSpec,
        TimberbornBurnDamageDescriptor Descriptor);
}
