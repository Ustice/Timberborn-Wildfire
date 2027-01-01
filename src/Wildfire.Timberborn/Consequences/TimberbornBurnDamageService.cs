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
    private RegistryMap<TimberbornBurnDamageTargetKey, RegisteredTarget> _registrations = new();
    private FireGrid? _grid;
    private IReadOnlyDictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageAppliedEvent> _lastAppliedEventsByTargetKey =
        new Dictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageAppliedEvent>();
    private Lazy<CellCoverage> _coverage = CellCoverage.Empty;

    public TimberbornBurnDamageService(
        TimberbornBurnDamageDescriptorCatalog descriptorCatalog,
        TimberbornBurnDamageCapacityCalculator? capacityCalculator = null,
        ITimberbornFireLogSink? logSink = null)
    {
        _descriptorCatalog = descriptorCatalog ?? throw new ArgumentNullException(nameof(descriptorCatalog));
        _capacityCalculator = capacityCalculator ?? new TimberbornBurnDamageCapacityCalculator();
        _logSink = logSink ?? NullTimberbornFireLogSink.Instance;
        LastApplySummary = TimberbornBurnDamageApplySummary.Empty;
    }

    public TimberbornBurnDamageRegistrationSummary LastRegistrationSummary => _coverage.Value.Summary;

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

    public IReadOnlyDictionary<int, TimberbornBurnDamageTargetKey> TargetKeyByCellIndex => _coverage.Value.Owners;

    public bool TryGetStateForCell(int cellIndex, out TimberbornBurnDamageTargetState state)
    {
        if (TargetKeyByCellIndex.TryGetValue(cellIndex, out TimberbornBurnDamageTargetKey targetKey) &&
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
        RegistryMap<TimberbornBurnDamageTargetKey, RegisteredTarget> targets = new();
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
        RegistryMap<TimberbornBurnDamageTargetKey, RegisteredTarget> targets = new(_registrations)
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

        RegistryMap<TimberbornBurnDamageTargetKey, RegisteredTarget> targets = new(_registrations)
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

        RegistryMap<TimberbornBurnDamageTargetKey, RegisteredTarget> targets = new(_registrations);
        Dictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageTargetState> states = new(_states);
        targets.Remove(targetKey, out _);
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
        RegistryMap<TimberbornBurnDamageTargetKey, RegisteredTarget> targets,
        Dictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageTargetState> states,
        IReadOnlyCollection<TimberbornBurnDamageTargetKey> invalidatedEventKeys,
        bool reset = false)
    {
        // General registrations can move, suspend or remove individual cells.
        // Resolve the complete index against this ledger before publication.
        var coverage = Summarize(grid, states).Index(targets, (key, _) => states[key].OwnedCellIndices);
        Dictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageAppliedEvent> events = reset
            ? new()
            : _lastAppliedEventsByTargetKey.Where(pair => !invalidatedEventKeys.Contains(pair.Key))
                .ToDictionary(static pair => pair.Key, static pair => pair.Value);

        _grid = grid;
        _registrations = targets;
        ReplaceStates(states);
        _coverage = new(coverage);
        _lastAppliedEventsByTargetKey = events;
        // LastApplySummary remains historical telemetry for the last ApplyDamage call. It is not
        // recomputed from the event cache, whose stale target entries are invalidated above.
        if (reset)
        {
            LastApplySummary = TimberbornBurnDamageApplySummary.Empty;
        }
        _logSink.Info(coverage.Summary.ToLogToken());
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

    private sealed record RegisteredTarget(
        int OwnershipPriority,
        bool IsActive,
        bool IsUnknownSpec,
        int DuplicateCellCount,
        TimberbornBurnDamageDescriptor Descriptor,
        int? TreeMortalityThreshold,
        VerifiedDamageBody? Verified = null);

    private sealed record TargetStateBuildResult(
        TimberbornBurnDamageTargetState State,
        bool IsUnknownSpec,
        TimberbornBurnDamageDescriptor Descriptor);
}
