namespace Wildfire.Timberborn.Mapping;

// Sampled afresh under the native guard. Only the immutable observation
// wrapper can be shared across reads, never the decision to read these fields.
internal readonly record struct NativePlantState(TimberbornInitialCaptureExclusion? Exclusion, bool? IsDead,
    bool Tree, float? Growth, bool FieldPlant, bool Empty, bool Harvested)
{
    internal TimberbornRetainedBodyObservation Observe(TimberbornBodyInventoryDeclarations declarations,
        TimberbornRetainedBodyObservation? previous)
    {
        if (previous is not null && ReferenceEquals(previous.InventoryRow, declarations) &&
            previous.InitialGrowthProgress == Growth &&
            previous.IsDead == IsDead && previous.Exclusion == Exclusion &&
            previous.SupportsRetainedTreeMaterial == Tree && previous.SupportsRetainedFieldPlantMaterial == FieldPlant &&
            previous.SupportsEmptyTreeRemnant == Empty && previous.SupportsHarvestedTreeStock == Harvested)
            return previous;
        return new(declarations, Exclusion, IsDead, Tree, Growth, FieldPlant, Empty, Harvested);
    }
}

/// <summary>Transient native state evidence. Initial exclusion is recorded, never interpreted as material removal.</summary>
internal sealed class TimberbornRetainedBodyObservation
{
    internal TimberbornRetainedBodyObservation(Guid entityId, TimberbornInitialCaptureExclusion? exclusion,
        bool? isDead, bool supportsRetainedTreeMaterial, IEnumerable<TimberbornInventoryDeclaration> inventories, float? initialGrowthProgress = null, bool supportsRetainedFieldPlantMaterial = false,
        bool supportsEmptyTreeRemnant = false, bool supportsHarvestedTreeStock = false)
        : this(new TimberbornBodyInventoryDeclarations(entityId, inventories), exclusion, isDead,
            supportsRetainedTreeMaterial, initialGrowthProgress, supportsRetainedFieldPlantMaterial,
            supportsEmptyTreeRemnant, supportsHarvestedTreeStock) { }

    internal TimberbornRetainedBodyObservation(TimberbornBodyInventoryDeclarations declarations,
        TimberbornInitialCaptureExclusion? exclusion, bool? isDead, bool supportsRetainedTreeMaterial,
        float? initialGrowthProgress, bool supportsRetainedFieldPlantMaterial, bool supportsEmptyTreeRemnant, bool supportsHarvestedTreeStock)
    {
        if (exclusion is { } reason && !Enum.IsDefined(typeof(TimberbornInitialCaptureExclusion), reason))
            throw new ArgumentException("Retained observation requires an exact native identity and known state.");
        if (initialGrowthProgress is { } progress && (float.IsNaN(progress) || float.IsInfinity(progress) || progress < 0 || progress > 1))
            throw new ArgumentException("Native initial growth must be a finite fraction.");
        InitialGrowthProgress = initialGrowthProgress;
        SupportsRetainedFieldPlantMaterial = supportsRetainedFieldPlantMaterial;
        SupportsEmptyTreeRemnant = supportsEmptyTreeRemnant;
        SupportsHarvestedTreeStock = supportsHarvestedTreeStock;
        InventoryRow = declarations;
        Exclusion = exclusion;
        IsDead = isDead;
        SupportsRetainedTreeMaterial = supportsRetainedTreeMaterial;
    }
    internal TimberbornBodyInventoryDeclarations InventoryRow { get; }
    internal Guid EntityId => InventoryRow.EntityId;
    internal TimberbornInitialCaptureExclusion? Exclusion { get; }
    internal bool IsTreeRemnant => Exclusion == TimberbornInitialCaptureExclusion.TreeLeftover;
    internal bool? IsDead { get; }
    internal float? InitialGrowthProgress { get; }
    internal bool SupportsRetainedTreeMaterial { get; }
    internal bool SupportsRetainedFieldPlantMaterial { get; }
    internal bool SupportsEmptyTreeRemnant { get; }
    internal bool SupportsHarvestedTreeStock { get; }
    internal IReadOnlyList<TimberbornInventoryDeclaration> Inventories => InventoryRow.Declarations;
    internal bool SameReadings(TimberbornRetainedBodyObservation other) => SameMaterialReadings(other) && InitialGrowthProgress == other.InitialGrowthProgress;
    // A newly dead but still standing plant keeps its identity. RequireSupported
    // independently checks the new evidence, and fresh eligibility is recomputed.
    internal bool DiedStanding(TimberbornRetainedBodyObservation other, TimberbornInitialBodyShape shape) =>
        shape is TimberbornInitialBodyShape.Crop or TimberbornInitialBodyShape.Vegetation or TimberbornInitialBodyShape.Tree &&
        EntityId == other.EntityId && IsDead == false && other.IsDead == true &&
        Exclusion is null && other.Exclusion is null &&
        !SupportsEmptyTreeRemnant && !other.SupportsEmptyTreeRemnant &&
        !SupportsHarvestedTreeStock && !other.SupportsHarvestedTreeStock &&
        SameInventories(other);

    private bool SameInventories(TimberbornRetainedBodyObservation other) =>
        ReferenceEquals(Inventories, other.Inventories) || Inventories.SequenceEqual(other.Inventories);

    internal bool SameMaterialReadings(TimberbornRetainedBodyObservation other) => EntityId == other.EntityId &&
        Exclusion == other.Exclusion && IsDead == other.IsDead &&
        SupportsRetainedTreeMaterial == other.SupportsRetainedTreeMaterial && SupportsRetainedFieldPlantMaterial == other.SupportsRetainedFieldPlantMaterial &&
        SupportsEmptyTreeRemnant == other.SupportsEmptyTreeRemnant && SupportsHarvestedTreeStock == other.SupportsHarvestedTreeStock &&
        SameInventories(other);
}

/// <summary>One settled native observation, separate from saved accounting and GPU material history.</summary>
internal sealed class TimberbornOwnedRestoreObservation
{
    internal TimberbornOwnedRestoreObservation(TimberbornInitialWorldCapture currentWorld,
        IEnumerable<TimberbornInitialMaterialBody> retainedBodies, IEnumerable<TimberbornRetainedBodyObservation> states)
    {
        CurrentWorld = currentWorld ?? throw new ArgumentNullException(nameof(currentWorld));
        var bodies = retainedBodies.OrderBy(body => body.EntityId).ToArray();
        var readings = states.OrderBy(state => state.EntityId).ToArray();
        if (bodies.Select(body => body.EntityId).Distinct().Count() != bodies.Length ||
            !bodies.Select(body => body.EntityId).SequenceEqual(readings.Select(state => state.EntityId)))
            throw new ArgumentException("Every retained body requires exactly one state observation.");
        RetainedBodies = new PublishedRows<TimberbornInitialMaterialBody>(bodies);
        _states = readings;
        _remnantSlots = Enumerable.Range(0, readings.Length).Where(i => readings[i].IsTreeRemnant).ToArray();
        States = new PublishedRows<TimberbornRetainedBodyObservation>(_states);
        InventoryDeclarations = TimberbornInventoryDeclarationCapture.FromOrdered(readings, static state => state.InventoryRow);
    }
    // The current-world capture has already sorted and validated the complete body
    // set and its declarations. A restore can have a different retained set and
    // continues to use the independent constructor above.
    internal TimberbornOwnedRestoreObservation(TimberbornInitialWorldCapture world,
        Func<TimberbornInitialMaterialBody, TimberbornBodyInventoryDeclarations, TimberbornRetainedBodyObservation> observe)
        : this(world, (_, body, declarations) => observe(body, declarations)) { }

    // Guarded reads use this world's slot, even when a rebuild has moved
    // the body from a different position in the previous projection.
    internal TimberbornOwnedRestoreObservation(TimberbornInitialWorldCapture world,
        Func<int, TimberbornInitialMaterialBody, TimberbornBodyInventoryDeclarations, TimberbornRetainedBodyObservation> observe)
        : this(world, new TimberbornRetainedBodyObservation[world.Bodies.Count], Array.Empty<int>())
    {
        var bodies = world.BodyRows;
        var roles = InventoryDeclarations.Rows;
        List<int>? remnants = null;
        for (int i = 0; i < _states.Length; i++)
        {
            var body = bodies[i];
            var declarations = roles[i];
            var state = observe(i, body, declarations);
            RequireReading(declarations, state);
            _states[i] = state;
            if (state.IsTreeRemnant) (remnants ??= new()).Add(i);
        }
        _remnantSlots = remnants?.ToArray() ?? Array.Empty<int>();
    }

    private TimberbornOwnedRestoreObservation(TimberbornInitialWorldCapture world,
        TimberbornRetainedBodyObservation[] states, int[] remnants)
    {
        CurrentWorld = world;
        RetainedBodies = world.Bodies;
        InventoryDeclarations = world.InventoryDeclarations ?? throw new ArgumentException("Missing native inventories.");
        _states = states;
        _remnantSlots = remnants;
        States = new PublishedRows<TimberbornRetainedBodyObservation>(states);
    }

    // The world has already paired each body with its immutable declaration row.
    // Its identity proves both the owner and the exact inventory list, even when empty.
    private static void RequireReading(TimberbornBodyInventoryDeclarations declarations,
        TimberbornRetainedBodyObservation state)
    {
        if (!ReferenceEquals(state.InventoryRow, declarations))
            throw new InvalidOperationException("Lifecycle readings must use this body's verified declarations.");
    }

    // During a rebuild the world and live readings are gathered concurrently.
    // Keep the only array private until the joined projection proves its order.
    internal sealed class StagedReadings
    {
        private readonly TimberbornRetainedBodyObservation[] _states;

        internal StagedReadings(int count, Func<int, TimberbornRetainedBodyObservation> read)
        {
            _states = new TimberbornRetainedBodyObservation[count];
            for (int i = 0; i < count; i++) _states[i] = read(i);
        }

        internal TimberbornOwnedRestoreObservation Pair(TimberbornInitialWorldCapture world,
            Action<int, TimberbornInitialMaterialBody, TimberbornBodyInventoryDeclarations> requireOrder)
        {
            if (_states.Length != world.Bodies.Count)
                throw new InvalidOperationException("Rebuilt lifecycle readings differ from the projected body count.");
            var bodies = world.BodyRows;
            var roles = (world.InventoryDeclarations ?? throw new ArgumentException("Missing native inventories.")).Rows;
            List<int>? remnants = null;
            for (int i = 0; i < _states.Length; i++)
            {
                var body = bodies[i];
                var declarations = roles[i];
                requireOrder(i, body, declarations);
                RequireReading(declarations, _states[i]);
                if (_states[i].IsTreeRemnant) (remnants ??= new()).Add(i);
            }
            return new(world, _states, remnants?.ToArray() ?? Array.Empty<int>());
        }
    }

    internal TimberbornInventoryDeclarationCapture InventoryDeclarations { get; }
    internal TimberbornInitialWorldCapture CurrentWorld { get; }
    internal IReadOnlyList<TimberbornInitialMaterialBody> RetainedBodies { get; }
    // Only private storage backs the published view. Keep the collection view for retained
    // observations and read the same rows directly during settlement-wide checks.
    private readonly TimberbornRetainedBodyObservation[] _states;
    private readonly int[] _remnantSlots;
    internal ReadOnlySpan<int> RemnantSlots => _remnantSlots;
    internal ReadOnlySpan<TimberbornRetainedBodyObservation> StateSpan => _states;
    internal IReadOnlyList<TimberbornRetainedBodyObservation> States { get; }
    internal bool SameReadings(TimberbornOwnedRestoreObservation other) => CurrentWorld.SameReadings(other.CurrentWorld) &&
        RetainedBodies.Count == other.RetainedBodies.Count &&
        RetainedBodies.Zip(other.RetainedBodies, (a, b) => a.SameReadings(b)).All(equal => equal) &&
        States.Zip(other.States, (a, b) => a.SameReadings(b)).All(equal => equal);

    // Matching layout alone can hide a partial pickup. A remnant decision
    // depends on the exact stock, yields and lifecycle evidence for each
    // leftover. Both captures own immutable rows in the same Guid order.
    internal bool SharesRemnants(TimberbornOwnedRestoreObservation other)
    {
        if (_states.Length != other._states.Length || !RemnantSlots.SequenceEqual(other.RemnantSlots)) return false;
        foreach (int i in _remnantSlots)
            if (!ReferenceEquals(_states[i], other._states[i]) ||
                !ReferenceEquals(RetainedBodies[i], other.RetainedBodies[i])) return false;
        return true;
    }

    // The body compares exposed tree layers. Exact growth is still read
    // separately for first activation and the final native recheck.
    internal MaterialLayoutChange CompareLayout(TimberbornOwnedRestoreObservation other, MaterialLayoutUpdates updates)
    {
        var change = CurrentWorld.CompareLayout(other.CurrentWorld, updates);
        if (change == MaterialLayoutChange.Environment) updates.RefreshBaseline = true;
        else if (change != MaterialLayoutChange.None) return change;

        // Live lifecycle captures share the world's validated body list. Restore can instead
        // carry independent retained bodies, in which case their observations also have to match.
        if (!ReferenceEquals(RetainedBodies, CurrentWorld.Bodies) ||
            !ReferenceEquals(other.RetainedBodies, other.CurrentWorld.Bodies))
        {
            if (RetainedBodies.Count != other.RetainedBodies.Count) return MaterialLayoutChange.Retained;
            for (int i = 0; i < RetainedBodies.Count; i++)
                if (RetainedBodies[i].CompareLayout(other.RetainedBodies[i], exactStock: false)
                    is not (MaterialLayoutChange.None or MaterialLayoutChange.MaterialContents))
                    return MaterialLayoutChange.Retained;
        }

        // Compare every state even on a stock-only refresh. Growth changes
        // eligibility separately. A standing death keeps the layout but
        // needs new evidence before the body can participate in the plan.
        int nextChange = 0;
        bool carrySupport = _supported && change == MaterialLayoutChange.None &&
            CurrentWorld.SharesBodyCapture(other.CurrentWorld) &&
            ReferenceEquals(RetainedBodies, other.RetainedBodies) &&
            ReferenceEquals(InventoryDeclarations, other.InventoryDeclarations);
        for (int i = 0; i < _states.Length; i++)
        {
            var prior = _states[i];
            var next = other._states[i];
            if (!ReferenceEquals(prior, next) && !prior.SameMaterialReadings(next))
            {
                if (!prior.DiedStanding(next, RetainedBodies[i].Shape)) return MaterialLayoutChange.Lifecycle;
                carrySupport = false;
            }
            if (updates.Plants == 0 || prior.Exclusion is null) continue;

            // Both full and incremental comparisons report changes in owner
            // order. Walk them once across all stumps in a growing stand.
            var changed = updates.MaterialChanges;
            while (nextChange < changed.Count && changed[nextChange].EntityId.CompareTo(prior.EntityId) < 0)
                nextChange++;
            if (nextChange < changed.Count && changed[nextChange].EntityId == prior.EntityId)
                return MaterialLayoutChange.Harvest;
        }
        if (carrySupport)
        {
#if WILDFIRE_VERIFY_PROJECTION
            other.ValidateWorld();
            other.ValidateBodies();
#endif
            other._supported = true;
        }
        return MaterialLayoutChange.None;
    }

    internal void RequireSupported(IReadOnlyList<Guid> requiredIds)
    {
        RequireRetainedIds(requiredIds);
        RequireSupportedCurrentWorld();
    }

    private void RequireRetainedIds(IReadOnlyList<Guid> requiredIds)
    {
        if (!requiredIds.OrderBy(id => id).SequenceEqual(RetainedBodies.Select(body => body.EntityId)))
            throw new ArgumentException("Restore requires exact saved retained native membership.");
    }

    // Successful support validation is a property of the immutable body and
    // lifecycle evidence. It never authorizes a new owner or a fresh yield.
    private bool _supported;

    internal void RequireSupportedCurrentWorld() => RequireSupportedCurrentWorld(null);

    internal void RequireSupportedCurrentWorld(TimberbornOwnedRestoreObservation? previous)
    {
        if (_supported) return;
        // Only the live constructor pairs every state with its exact world
        // declaration. Independent restore observations require the full checks.
        ValidateWorld();
        if (previous is { _supported: true } && ReferenceEquals(RetainedBodies, CurrentWorld.Bodies) &&
            ReferenceEquals(InventoryDeclarations, CurrentWorld.InventoryDeclarations))
        {
            ValidateChangedBodies(previous);
#if WILDFIRE_VERIFY_PROJECTION
            ValidateBodies();
#endif
        }
        else ValidateBodies();
        _supported = true;
    }

    private void ValidateWorld()
    {
        if (CurrentWorld.Environment.OwnedDomain is null)
            throw new NotSupportedException("Complete restore requires explicit native total-world domain evidence.");
        if (CurrentWorld.InventoryDeclarations is null)
            throw new NotSupportedException("Complete current world declaration evidence is unavailable.");
        if (!ReferenceEquals(RetainedBodies, CurrentWorld.Bodies) &&
            !RetainedBodies.Select(body => body.EntityId).SequenceEqual(CurrentWorld.Bodies.Select(body => body.EntityId)))
            throw new NotSupportedException("Current material membership needs explicit new-owner or retained-state admission.");
        // New verified construction sites have no finished body material yet. A retained owner
        // becoming unfinished still fails exact membership/state validation; it cannot disappear
        // from saved accounting as if repair were a new building.
        if (CurrentWorld.Excluded.Any(entity => entity.Reason is not (TimberbornInitialCaptureExclusion.PendingConstruction or
                TimberbornInitialCaptureExclusion.EmptyTreeRemnant)))
            throw new NotSupportedException("Excluded or terminal native body state needs an explicit material lifecycle decision.");
        if (!ReferenceEquals(RetainedBodies, CurrentWorld.Bodies) &&
            !RetainedBodies.Zip(CurrentWorld.Bodies, (a, b) => a.SameReadings(b)).All(equal => equal))
            throw new ArgumentException("Required native facts differ from the full-world observation.");
        if (!ReferenceEquals(InventoryDeclarations, CurrentWorld.InventoryDeclarations) &&
            !InventoryDeclarations.SameReadings(CurrentWorld.InventoryDeclarations))
            throw new ArgumentException("Full-world and retained inventory declarations differ.");
    }

    private void ValidateBodies()
    {
        InventoryDeclarations.RequireSupportedMaterialBodies(RetainedBodies);
        for (int i = 0; i < RetainedBodies.Count; i++)
            ValidateBody(RetainedBodies[i], _states[i]);
    }

    private void ValidateChangedBodies(TimberbornOwnedRestoreObservation previous)
    {
        // A body refresh proves the owner order, never the state. Inspect
        // every lifecycle reading, including plants outside the edited slots.
        if (ReferenceEquals(previous.RetainedBodies, previous.CurrentWorld.Bodies) &&
            CurrentWorld.TryGetRefresh(previous.CurrentWorld, out var slots))
        {
            ValidateRefreshedBodies(previous._states, slots);
            return;
        }
        // Both sets are sorted by identity. Advance past retired bodies,
        // leaving the prior cursor in place for a new arrival.
        var old = previous.RetainedBodies;
        var bodies = CurrentWorld.BodyRows;
        int prior = 0;
        for (int i = 0; i < bodies.Count; i++)
        {
            var body = bodies[i];
            var state = _states[i];
            while (prior < old.Count && !ReferenceEquals(body, old[prior]) &&
                old[prior].EntityId.CompareTo(body.EntityId) < 0) prior++;
            if (prior < old.Count && ReferenceEquals(body, old[prior]))
            {
                var verified = previous._states[prior++];
                if (ReferenceEquals(state, verified) || state.SameMaterialReadings(verified)) continue;
            }
            TimberbornInventoryDeclarationCapture.RequireSupportedMaterialBody(body, state.Inventories);
            ValidateBody(body, state);
        }
    }

    private void ValidateRefreshedBodies(TimberbornRetainedBodyObservation[] previous, ReadOnlySpan<int> slots)
    {
        int next = 0;
        for (int i = 0; i < _states.Length; i++)
        {
            var state = _states[i];
            if (next < slots.Length && slots[next] == i) next++;
            else if (ReferenceEquals(state, previous[i]) || state.SameMaterialReadings(previous[i])) continue;
            var body = CurrentWorld.BodyRows[i];
            TimberbornInventoryDeclarationCapture.RequireSupportedMaterialBody(body, state.Inventories);
            ValidateBody(body, state);
        }
    }

    private static void ValidateBody(TimberbornInitialMaterialBody body, TimberbornRetainedBodyObservation state)
    {
        if (state.Exclusion is not null &&
            !(state.Exclusion == TimberbornInitialCaptureExclusion.TreeLeftover && state.IsDead == true &&
              state.SupportsRetainedTreeMaterial && body.Shape == TimberbornInitialBodyShape.Tree))
            throw new NotSupportedException("Excluded or terminal native body state needs an explicit material lifecycle decision.");
        if (body.Shape == TimberbornInitialBodyShape.Tree && !body.BodyProfile.Known)
        {
            TimberbornPassiveMaterialPolicy.RequireInertContents(body);
            return; // An inert unknown tree retains zero material even when its native yield is disabled or dead.
        }
        if (body.Family == NativeBurnTargetFamily.Passive)
        {
            TimberbornPassiveMaterialPolicy.RequireInert(body);
            if (state.IsDead == true) throw new NotSupportedException("Terminal passive body needs explicit native lifecycle admission.");
            return; // Disabled inert yields do not hide a burnable quantity or authorize a native effect.
        }
        if (body.Shape is TimberbornInitialBodyShape.Crop or TimberbornInitialBodyShape.Vegetation &&
            state.IsDead == false && body.BodyProfile.Known &&
            body.YieldFacts.Classified)
            return; // A living physical plant survives unavailable harvest. Preserve saved material; never reconstruct its quantity.
        if (body.Shape is TimberbornInitialBodyShape.Crop or TimberbornInitialBodyShape.Vegetation &&
            state.IsDead == true && state.SupportsRetainedFieldPlantMaterial)
            return; // Standing plant. Retain exact saved material until removal, even if harvest is disabled.
        // Disabled inventories still contain physical Stock; logistics eligibility belongs to
        // the mutation sink. Disabled Yielder publicly reports zero and needs separate evidence.
        if ((state.IsDead == true || !body.YieldFacts.Enabled) &&
            (body.Shape != TimberbornInitialBodyShape.Tree || !state.SupportsRetainedTreeMaterial))
            throw new NotSupportedException($"Native body {body.SpecId} ({body.EntityId}) has dead={state.IsDead} " +
                $"disabled_yields={string.Join(",", body.Yields.Where(yield => !yield.YieldEnabled).Select(yield => yield.ComponentName))} " +
                $"without supported retained material evidence (tree={state.SupportsRetainedTreeMaterial}).");
    }

    internal IReadOnlyList<Guid> CaptureFreshEligibleOwners(IReadOnlyList<Guid> requiredIds)
    {
        RequireRetainedIds(requiredIds);
        return CaptureFreshEligibleOwners();
    }

    /// <summary>Derive anew inside the current observation scope; never persist this first-activation permission.</summary>
    internal IReadOnlyList<Guid> CaptureFreshEligibleOwners()
    {
        RequireSupportedCurrentWorld();
        var eligible = new List<Guid>(RetainedBodies.Count);
        for (int i = 0; i < RetainedBodies.Count; i++)
            if (IsFreshEligible(RetainedBodies[i], States[i])) eligible.Add(RetainedBodies[i].EntityId);
        return eligible.AsReadOnly();
    }

    internal bool CanActivate(Guid id)
    {
        int index = FindBody(id);
        return index >= 0 && IsFreshEligible(RetainedBodies[index], _states[index]);
    }

    internal bool CanActivate(TimberbornInitialMaterialBody body)
    {
        int index = FindBody(body.EntityId);
        return index >= 0 && ReferenceEquals(body, RetainedBodies[index]) && IsFreshEligible(body, _states[index]);
    }

    private int FindBody(Guid id)
    {
        RequireSupportedCurrentWorld();
        return NativeFieldOrder.IndexOf(_states, id, static state => state.EntityId);
    }

    private static bool HasInitialGrowthEvidence(TimberbornInitialMaterialBody body, TimberbornRetainedBodyObservation state)
    {
        if (state.IsDead != false || state.InitialGrowthProgress is not (>= 0 and < 1) || !body.BodyProfile.Known ||
            body.Shape is not (TimberbornInitialBodyShape.Tree or TimberbornInitialBodyShape.Crop or TimberbornInitialBodyShape.Vegetation) ||
            !body.YieldFacts.Classified) return false;
        if (body.Shape == TimberbornInitialBodyShape.Tree && !state.SupportsRetainedTreeMaterial) return false;
        // Growable tracks initial body growth, unlike seasonal GatherableYieldGrower. Initial
        // capacity uses its declared primary yield once; neither cycle refills a known GPU slot.
        return body.YieldFacts.Primary is { YieldEnabled: false, DeclaredAmount: > 0 };
    }

    private static bool IsFreshEligible(TimberbornInitialMaterialBody body, TimberbornRetainedBodyObservation state)
    {
        if (body.IsHarvestedTree && state.Exclusion == TimberbornInitialCaptureExclusion.TreeLeftover && state.IsDead == true &&
            state.SupportsHarvestedTreeStock && body.HasCapturedStock()) return true;
        if (state.Exclusion is not null) return false;
        if (body.Shape == TimberbornInitialBodyShape.Tree && !body.BodyProfile.Known) return true;
        if (body.Family == NativeBurnTargetFamily.Passive) return state.IsDead != true;
        if (HasInitialGrowthEvidence(body, state)) return true;
        if (body.Shape != TimberbornInitialBodyShape.Tree)
            return state.IsDead != true && body.YieldFacts.Enabled;
        if (state.IsDead != false || !state.SupportsRetainedTreeMaterial) return false;
        // Native first fruit/resin growth can remain disabled after the Cuttable wood is mature.
        // That auxiliary harvest cycle neither removes the trunk nor authorizes its later refill.
        return body.YieldFacts.Primary is { YieldEnabled: true, ActualAmount: > 0 };
    }

}
