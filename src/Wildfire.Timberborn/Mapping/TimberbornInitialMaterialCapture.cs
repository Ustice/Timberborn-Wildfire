using Wildfire.Core;

namespace Wildfire.Timberborn.Mapping;

public enum TimberbornCapturedYieldRole { Cuttable, Gatherable, Unclassified }
public enum TimberbornInitialBodyShape { Structure, Stockpile, Tree, Crop, Vegetation, Infrastructure, GoodStack, Unknown, RecoveredGoodStack }
public enum TimberbornInitialCompositionGap
{
    UnknownBodyProfile, UnknownGoodProfile, UnsupportedBodyFamily, MultipleInventoryRoles,
    NaturalBudgetUnresolved, MultipleNamedYields, UnclassifiedYield, VegetationProfileMismatch,
    InventoryUnavailable, YieldUnavailable, PhysicalReconstructionUnavailable, UnsupportedInventoryRole,
}

/// <summary>Native material input, not current GPU fuel. Zero actual yield never becomes the declared yield.</summary>
public sealed record TimberbornNamedYieldMaterial
{
    public TimberbornNamedYieldMaterial(TimberbornCapturedYieldRole role, string componentName, string actualGoodId,
        int actualAmount, string declaredGoodId, int declaredAmount, bool removeOnCut, bool yieldEnabled)
    {
        if (!Enum.IsDefined(typeof(TimberbornCapturedYieldRole), role) || string.IsNullOrWhiteSpace(componentName) ||
            string.IsNullOrWhiteSpace(declaredGoodId) || actualAmount < 0 || declaredAmount < 0 ||
            ((actualAmount > 0 || !string.IsNullOrEmpty(actualGoodId)) && actualGoodId != declaredGoodId) ||
            (removeOnCut && role != TimberbornCapturedYieldRole.Cuttable))
            throw new ArgumentException("Named yield must retain a valid native identity and actual amount.");
        Role = role; ComponentName = componentName; ActualGoodId = actualGoodId ?? ""; ActualAmount = actualAmount;
        DeclaredGoodId = declaredGoodId; DeclaredAmount = declaredAmount; RemoveOnCut = removeOnCut; YieldEnabled = yieldEnabled;
        GoodProfile = TimberbornResourceFuelCatalog.Default.Lookup(declaredGoodId);
    }
    public TimberbornCapturedYieldRole Role { get; }
    public string ComponentName { get; }
    public string ActualGoodId { get; }
    public int ActualAmount { get; }
    public string DeclaredGoodId { get; }
    public int DeclaredAmount { get; }
    public bool RemoveOnCut { get; }
    /// <summary>When false, native Yield reports zero without proving that retained physical yield is empty.</summary>
    public bool YieldEnabled { get; }
    public TimberbornResourceFuelProfile GoodProfile { get; }

    internal bool SameDeclaration(TimberbornNamedYieldMaterial other) =>
        Role == other.Role && ComponentName == other.ComponentName && DeclaredGoodId == other.DeclaredGoodId &&
        DeclaredAmount == other.DeclaredAmount && RemoveOnCut == other.RemoveOnCut;
}

// Only summarize this immutable set of yield readings. Growth and death still
// come from the current observation. Replacing any yield creates a new body.
internal readonly record struct CapturedYieldFacts(bool Classified, bool Enabled, TimberbornNamedYieldMaterial? Primary)
{
    internal static CapturedYieldFacts Read(TimberbornNamedYieldMaterial[] yields, TimberbornInitialBodyShape shape)
    {
        bool classified = true, enabled = true;
        int cuts = 0, gathers = 0;
        TimberbornNamedYieldMaterial? cut = null, gather = null;
        foreach (var item in yields)
        {
            enabled &= item.YieldEnabled;
            switch (item.Role)
            {
                case TimberbornCapturedYieldRole.Cuttable: cuts++; cut = item; break;
                case TimberbornCapturedYieldRole.Gatherable: gathers++; gather = item; break;
                default: classified = false; break;
            }
        }
        // Fruit and resin never stand in for the tree's wood, even when
        // wood is missing or more than one cuttable component was observed.
        if (cuts != 0 || shape == TimberbornInitialBodyShape.Tree)
            return new(classified, enabled, cuts == 1 ? cut : null);
        return new(classified, enabled, gathers == 1 ? gather : null);
    }
}

/// <summary>All physical stock in one exact native role, including reserved stock. Never a mutation allowance.</summary>
public sealed class TimberbornInventoryMaterial
{
    public TimberbornInventoryMaterial(TimberbornInventoryDeclaration declaration, bool enabled,
        IEnumerable<TimberbornStoredGoodStack> stock)
    {
        Declaration = declaration ?? throw new ArgumentNullException(nameof(declaration));
        var values = stock.ToArray();
        if (values.Any(good => string.IsNullOrWhiteSpace(good.ResourceId) || good.Amount < 0))
            throw new ArgumentException("Native inventory capture contains malformed stock.", nameof(stock));
        Enabled = enabled;
        Stock = Array.AsReadOnly(values.Where(good => good.Amount > 0).OrderBy(good => good.ResourceId, StringComparer.Ordinal).ToArray());
        if (Stock.Select(good => good.ResourceId).Distinct(StringComparer.Ordinal).Count() != Stock.Count)
            throw new ArgumentException("Native inventory contains duplicate resource entries.", nameof(stock));
        Goods = Array.AsReadOnly(Stock.Select(good => TimberbornResourceFuelCatalog.Default.Lookup(good.ResourceId)).ToArray());
    }
    public TimberbornInventoryDeclaration Declaration { get; }
    public bool Enabled { get; }
    public IReadOnlyList<TimberbornStoredGoodStack> Stock { get; }
    public IReadOnlyList<TimberbornResourceFuelProfile> Goods { get; }

    internal bool SameGoods(TimberbornInventoryMaterial other)
    {
        if (Stock.Count != other.Stock.Count) return false;
        for (int i = 0; i < Stock.Count; i++)
            if (Stock[i].ResourceId != other.Stock[i].ResourceId) return false;
        return true;
    }
}

/// <summary>One physical body with all captured native parts. No token allocation, fuel composition or registration.</summary>
public sealed class TimberbornInitialMaterialBody
{
    public TimberbornInitialMaterialBody(Guid entityId, string specId, TimberbornInitialBodyShape shape,
        IEnumerable<TimberbornMaterialFootprintSlot> footprint, IEnumerable<TimberbornNamedYieldMaterial> yields,
        IEnumerable<TimberbornInventoryMaterial> inventories, IEnumerable<TimberbornBurnDamageResourceStack>? constructionResources)
        : this(entityId, specId, shape, footprint, yields, inventories, constructionResources, false) { }

    public TimberbornInitialMaterialBody(Guid entityId, string specId, TimberbornInitialBodyShape shape,
        IEnumerable<TimberbornMaterialFootprintSlot> footprint, IEnumerable<TimberbornNamedYieldMaterial> yields,
        IEnumerable<TimberbornInventoryMaterial> inventories, IEnumerable<TimberbornBurnDamageResourceStack>? constructionResources,
        bool isHarvestedTree)
        : this(entityId, specId, shape, footprint, yields, inventories, constructionResources, isHarvestedTree, null) { }

    internal TimberbornInitialMaterialBody(Guid entityId, string specId, TimberbornInitialBodyShape shape,
        IEnumerable<TimberbornMaterialFootprintSlot> footprint, IEnumerable<TimberbornNamedYieldMaterial> yields,
        IEnumerable<TimberbornInventoryMaterial> inventories, IEnumerable<TimberbornBurnDamageResourceStack>? constructionResources,
        bool isHarvestedTree, float? treeGrowth)
    {
        if (entityId == Guid.Empty || string.IsNullOrWhiteSpace(specId) || !Enum.IsDefined(typeof(TimberbornInitialBodyShape), shape))
            throw new ArgumentException("Initial material capture requires an exact native body identity.");
        if (constructionResources is null && shape is TimberbornInitialBodyShape.Structure or TimberbornInitialBodyShape.Stockpile)
            throw new ArgumentException("A native building requires captured construction costs, including an explicitly empty cost.");
        ConstructionResources = constructionResources is null ? null : CopyConstruction(constructionResources);
        var slots = footprint.ToArray(); var yieldParts = yields.OrderBy(yield => yield.ComponentName, StringComparer.Ordinal).ToArray();
        var inventoryParts = inventories.OrderBy(inventory => inventory.Declaration.Role).ToArray();
        if (slots.Length == 0 || slots.Any(slot => slot.CellIndex < 0 || slot.LocalCoordinates.X < 0 || slot.LocalCoordinates.Y < 0 || slot.LocalCoordinates.Z < 0) ||
            slots.Select(slot => slot.LocalCoordinates).Distinct().Count() != slots.Length || slots.Select(slot => slot.CellIndex).Distinct().Count() != slots.Length)
            throw new ArgumentException("Initial body requires a complete bijective native footprint.");
        if (yieldParts.Select(yield => yield.ComponentName).Distinct(StringComparer.Ordinal).Count() != yieldParts.Length ||
            inventoryParts.Select(inventory => inventory.Declaration.Role).Distinct().Count() != inventoryParts.Length ||
            inventoryParts.Select(inventory => inventory.Declaration.ComponentName).Distinct(StringComparer.Ordinal).Count() != inventoryParts.Length)
            throw new ArgumentException("Initial body contains ambiguous native component roles.");
        EntityId = entityId; SpecId = specId; Shape = shape;
        if (isHarvestedTree && (shape != TimberbornInitialBodyShape.Tree ||
            yieldParts.Count(yield => yield.Role == TimberbornCapturedYieldRole.Cuttable) != 1 ||
            yieldParts.Any(yield => yield.Role == TimberbornCapturedYieldRole.Cuttable && (yield.ActualAmount != 0 || yield.RemoveOnCut))))
            throw new ArgumentException("Harvested-tree evidence requires its exact removed native wood yield.");
        IsHarvestedTree = isHarvestedTree;
        Footprint = Array.AsReadOnly(slots.OrderBy(slot => slot.LocalCoordinates.Z).ThenBy(slot => slot.LocalCoordinates.Y).ThenBy(slot => slot.LocalCoordinates.X).ToArray());
        Yields = Array.AsReadOnly(yieldParts); Inventories = Array.AsReadOnly(inventoryParts);
        YieldFacts = CapturedYieldFacts.Read(yieldParts, shape);
        BodyProfile = TimberbornBurnableCatalog.Default.Lookup(specId);
        FuelHeight = HeightAt(treeGrowth);
        Family = TimberbornPassiveMaterialPolicy.Family(shape);
        PhysicalBodyKind = shape switch { TimberbornInitialBodyShape.Structure or TimberbornInitialBodyShape.Stockpile => TimberbornBurnDamageTargetKind.Structure,
            TimberbornInitialBodyShape.Tree => TimberbornBurnDamageTargetKind.Tree, TimberbornInitialBodyShape.Crop => TimberbornBurnDamageTargetKind.Crop,
            TimberbornInitialBodyShape.Vegetation => TimberbornBurnDamageTargetKind.Resource, TimberbornInitialBodyShape.Infrastructure => TimberbornBurnDamageTargetKind.Infrastructure,
            TimberbornInitialBodyShape.GoodStack or TimberbornInitialBodyShape.RecoveredGoodStack => TimberbornBurnDamageTargetKind.Storage, _ => TimberbornBurnDamageTargetKind.Unknown };
        CompositionGaps = Array.AsReadOnly(FindGaps().Distinct().ToArray());
    }
    public Guid EntityId { get; }
    public string SpecId { get; }
    public TimberbornInitialBodyShape Shape { get; }
    /// <summary>Settled native removed-wood evidence, not evidence of any previous owned fuel or damage.</summary>
    public bool IsHarvestedTree { get; }

    // Native placement reserves the entire tree. Only the occupied growth
    // band contributes fuel. Never include a live growth fraction in identity.
    internal int? FuelHeight { get; }

    internal bool MatchesFuelHeight(float? growth) => FuelHeight == HeightAt(growth);

    private int? HeightAt(float? growth)
    {
        if (growth is null || Shape != TimberbornInitialBodyShape.Tree || IsHarvestedTree ||
            !BodyProfile.Known || Footprint.Count <= 1) return null;
        if (growth.Value is not (>= 0 and <= 1)) throw new ArgumentOutOfRangeException(nameof(growth));
        if (growth.Value == 1) return null;
        int height = checked(Footprint[Footprint.Count - 1].LocalCoordinates.Z + 1);
        int layers = Math.Max(1, (int)Math.Ceiling(growth.Value * height));
        return layers < height ? layers : null;
    }

    public NativeBurnTargetFamily? Family { get; }
    public TimberbornBurnDamageTargetKind PhysicalBodyKind { get; }
    public TimberbornBurnableProfile BodyProfile { get; }
    public IReadOnlyList<TimberbornMaterialFootprintSlot> Footprint { get; }
    public IReadOnlyList<TimberbornNamedYieldMaterial> Yields { get; }
    internal CapturedYieldFacts YieldFacts { get; }
    public IReadOnlyList<TimberbornInventoryMaterial> Inventories { get; }
    public IReadOnlyList<TimberbornInitialCompositionGap> CompositionGaps { get; }
    public IReadOnlyList<TimberbornBurnDamageResourceStack>? ConstructionResources { get; }

    // The body owns immutable, copied inputs. Only its compiled declaration may
    // be shared across rebuilds. A changed reading creates a different body.
    private TimberbornMaterialProjection? _material;
    internal TimberbornMaterialProjection Material
    {
        get
        {
            if (_material is null) return _material = TimberbornMaterialProjectionCompiler.Compile(this);
#if WILDFIRE_VERIFY_PROJECTION
            var fresh = TimberbornMaterialProjectionCompiler.Compile(this);
            if (fresh.EntityId != _material.EntityId || fresh.MaterialGeneration != _material.MaterialGeneration ||
                !fresh.Footprint.SequenceEqual(_material.Footprint) || !fresh.ExposedFootprint.SequenceEqual(_material.ExposedFootprint) || !fresh.Parts.SequenceEqual(_material.Parts))
                throw new InvalidOperationException("Retained material differs from a fresh projection.");
#endif
            return _material;
        }
    }

    // A delivery changes the exact accounting row, but material compilation
    // uses each present good once. Keep only the immutable definition when
    // the roles, placement, body and goods still agree. Never copy stock.
    internal void ReuseStockMaterial(TimberbornInitialMaterialBody previous)
    {
        if (previous._material is not null && Shape is (TimberbornInitialBodyShape.Structure or
                TimberbornInitialBodyShape.Stockpile or TimberbornInitialBodyShape.RecoveredGoodStack) &&
            CompareLayout(previous, exactStock: false) == MaterialLayoutChange.None)
            _material = previous._material;
    }

    // Compare one staging operation's native reads, never current quantities against saved accounting.
    internal bool SameReadings(TimberbornInitialMaterialBody other) =>
        CompareLayout(other, exactStock: true) == MaterialLayoutChange.None;

    internal MaterialLayoutChange CompareLayout(TimberbornInitialMaterialBody other, bool exactStock)
    {
        if (ReferenceEquals(this, other)) return MaterialLayoutChange.None;
        if (EntityId != other.EntityId || SpecId != other.SpecId || Shape != other.Shape)
            return MaterialLayoutChange.Membership;
        if (IsHarvestedTree != other.IsHarvestedTree) return MaterialLayoutChange.Harvest;
        bool heightChanged = FuelHeight != other.FuelHeight;
        if (!Footprint.SequenceEqual(other.Footprint) ||
            (ConstructionResources is null ? other.ConstructionResources is not null :
                other.ConstructionResources is null || !ConstructionResources.SequenceEqual(other.ConstructionResources)))
            return MaterialLayoutChange.Placement;
        if (Yields.Count != other.Yields.Count) return MaterialLayoutChange.Yield;
        for (int i = 0; i < Yields.Count; i++)
        {
            var a = Yields[i];
            var b = other.Yields[i];
            if (a == b) continue;
            // Native growth affects fresh activation eligibility, recomputed on every step.
            // A retained plant's profile and initial capacity depend on its declaration.
            if (!exactStock && !IsHarvestedTree &&
                Shape is TimberbornInitialBodyShape.Tree or TimberbornInitialBodyShape.Crop or TimberbornInitialBodyShape.Vegetation)
            {
                if (!a.SameDeclaration(b)) return MaterialLayoutChange.Yield;
                continue;
            }
            if (!exactStock && TimberbornPassiveMaterialPolicy.SameInertYieldLayout(this, a, b)) continue;
            // A disabled yielder exposes zero even if resources remain.
            if (a.YieldEnabled != b.YieldEnabled) return MaterialLayoutChange.YieldAvailability;
            if (a.ActualAmount != b.ActualAmount) return MaterialLayoutChange.YieldAmount;
            return MaterialLayoutChange.Yield;
        }
        // Harvesters can expose or empty a dormant GoodStack on a standing
        // plant. The complete world still checks the exact declaration, even
        // when the physical stack is absent. Harvested logs use their own
        // generation and must continue through the remnant checks.
        if (!exactStock && !IsHarvestedTree && BodyProfile.Known &&
            Shape is TimberbornInitialBodyShape.Tree or TimberbornInitialBodyShape.Crop &&
            HasOnlyHarvestStack() && other.HasOnlyHarvestStack())
        {
            var a = Inventories.Count == 0 ? null : Inventories[0];
            var b = other.Inventories.Count == 0 ? null : other.Inventories[0];
            bool same = a is null || b is null
                ? (a ?? b)?.Stock.Count is null or 0
                : a.SameGoods(b);
            return same && !heightChanged ? MaterialLayoutChange.None : MaterialLayoutChange.MaterialContents;
        }
        if (Inventories.Count != other.Inventories.Count) return MaterialLayoutChange.Inventory;
        bool compareGoods = !exactStock && Shape is TimberbornInitialBodyShape.Structure or
            TimberbornInitialBodyShape.Stockpile or TimberbornInitialBodyShape.RecoveredGoodStack;
        var difference = heightChanged ? MaterialLayoutChange.MaterialContents : MaterialLayoutChange.None;
        for (int i = 0; i < Inventories.Count; i++)
        {
            var a = Inventories[i];
            var b = other.Inventories[i];
            if (a.Declaration != b.Declaration || a.Enabled != b.Enabled) return MaterialLayoutChange.Inventory;
            if (!compareGoods)
            {
                // A partial pickup leaves the same harvested ground generation.
                // Removing its last good must still stage the detachment.
                if (!exactStock && IsHarvestedTree && a.Declaration.Role == TimberbornNativeInventoryRole.GoodStack &&
                    a.SameGoods(b)) continue;
                if (!a.Stock.SequenceEqual(b.Stock)) return MaterialLayoutChange.Inventory;
                continue;
            }
            // Buildings and recovered piles project one part per present good.
            // Exact reads still compare quantities, even for an unchanged projection.
            if (!a.SameGoods(b)) difference = MaterialLayoutChange.MaterialContents;
        }
        return difference;
    }

    private bool HasOnlyHarvestStack() => Inventories.Count == 0 ||
        Inventories.Count == 1 && Inventories[0].Declaration.Role == TimberbornNativeInventoryRole.GoodStack;

    private static IReadOnlyList<TimberbornBurnDamageResourceStack> CopyConstruction(IEnumerable<TimberbornBurnDamageResourceStack> values)
    {
        var costs = values.OrderBy(value => value.ResourceId, StringComparer.Ordinal).ToArray();
        if (costs.Any(value => string.IsNullOrWhiteSpace(value.ResourceId) || value.Amount < 0) ||
            costs.Select(value => value.ResourceId).Distinct(StringComparer.Ordinal).Count() != costs.Length)
            throw new ArgumentException("Native building costs require unique valid goods.");
        return Array.AsReadOnly(costs);
    }

    private IEnumerable<TimberbornInitialCompositionGap> FindGaps()
    {
        if (!BodyProfile.Known) yield return TimberbornInitialCompositionGap.UnknownBodyProfile;
        if (TimberbornInventoryDeclarationCapture.MaterialSupportGap(Shape, Inventories.Select(inventory => inventory.Declaration).ToArray()) is { } inventoryGap)
            yield return inventoryGap;
        if (Yields.Count > 0) yield return TimberbornInitialCompositionGap.NaturalBudgetUnresolved;
        if (Yields.Any(yield => !yield.YieldEnabled)) yield return TimberbornInitialCompositionGap.YieldUnavailable;
        if (Yields.Count > 1) yield return TimberbornInitialCompositionGap.MultipleNamedYields;
        if (Yields.Any(yield => yield.Role == TimberbornCapturedYieldRole.Unclassified)) yield return TimberbornInitialCompositionGap.UnclassifiedYield;
        if (Yields.Any(yield => !yield.GoodProfile.Known) || Inventories.SelectMany(inventory => inventory.Goods).Any(good => !good.Known))
            yield return TimberbornInitialCompositionGap.UnknownGoodProfile;
        if (Shape == TimberbornInitialBodyShape.Vegetation && BodyProfile.Type != "bush")
            yield return TimberbornInitialCompositionGap.VegetationProfileMismatch;
        if (Inventories.Any(inventory => !inventory.Enabled)) yield return TimberbornInitialCompositionGap.InventoryUnavailable;
        if (PhysicalBodyKind == TimberbornBurnDamageTargetKind.Structure) yield return TimberbornInitialCompositionGap.PhysicalReconstructionUnavailable;
    }
}

/// <summary>Native source footprint retained separately for later unowned environmental initialization.</summary>
public sealed class TimberbornInitialWaterSource
{
    public TimberbornInitialWaterSource(Guid entityId, string specId, bool badwater, IEnumerable<TimberbornMaterialFootprintSlot> footprint)
    {
        var slots = footprint.ToArray();
        if (entityId == Guid.Empty || string.IsNullOrWhiteSpace(specId) || slots.Length == 0 ||
            slots.Any(slot => slot.CellIndex < 0 || slot.LocalCoordinates.X < 0 || slot.LocalCoordinates.Y < 0 || slot.LocalCoordinates.Z < 0) ||
            slots.Select(slot => slot.LocalCoordinates).Distinct().Count() != slots.Length || slots.Select(slot => slot.CellIndex).Distinct().Count() != slots.Length)
            throw new ArgumentException("Water source requires a complete native footprint and identity.");
        EntityId = entityId; SpecId = specId; Badwater = badwater; Footprint = Array.AsReadOnly(slots);
    }
    public Guid EntityId { get; }
    public string SpecId { get; }
    public bool Badwater { get; }
    public IReadOnlyList<TimberbornMaterialFootprintSlot> Footprint { get; }
}

public enum TimberbornInitialCaptureExclusion { Uninitialized, Deleted, Unpositioned, Unfinished, Preview, TreeLeftover, EnvironmentalWaterSource, PendingConstruction, EmptyTreeRemnant }
public sealed record TimberbornInitialExcludedEntity(Guid EntityId, string SpecId, TimberbornInitialCaptureExclusion Reason);
public sealed class TimberbornInitialWorldCapture
{
    public TimberbornInitialWorldCapture(FireGrid grid, IEnumerable<TimberbornInitialMaterialBody> bodies,
        IEnumerable<TimberbornInitialExcludedEntity> excluded, IEnumerable<TimberbornInitialWaterSource> waterSources,
        TimberbornInitialEnvironmentCapture environment)
        : this(grid, excluded, waterSources, environment, NativeFieldOrder.ByIdentity(bodies, static body => body.EntityId), null) { }

    // The native reader has already ordered the complete checks once. Project
    // directly into private arrays and verify every owner at its final slot.
    internal static TimberbornInitialWorldCapture FromOrdered<T>(T[] checks,
        Converter<T, TimberbornInitialMaterialBody> body, Converter<T, TimberbornBodyInventoryDeclarations> declarations,
        IEnumerable<TimberbornInitialExcludedEntity> excluded, IEnumerable<TimberbornInitialWaterSource> waterSources,
        TimberbornInitialEnvironmentCapture environment) =>
        new(environment.Grid, excluded, waterSources, environment, Array.ConvertAll(checks, body),
            TimberbornInventoryDeclarationCapture.FromOrdered(checks, declarations));

    private TimberbornInitialWorldCapture(FireGrid grid, IEnumerable<TimberbornInitialExcludedEntity> excluded,
        IEnumerable<TimberbornInitialWaterSource> waterSources, TimberbornInitialEnvironmentCapture environment,
        TimberbornInitialMaterialBody[] bodies, TimberbornInventoryDeclarationCapture? declarations)
    {
        Environment = environment ?? throw new ArgumentNullException(nameof(environment));
        if (environment.Grid != grid) throw new ArgumentException("Body and environmental captures must share a grid.");
        InventoryDeclarations = declarations;
        var omitted = NativeFieldOrder.ByIdentity(excluded, static entity => entity.EntityId);
        var water = NativeFieldOrder.ByIdentity(waterSources, static source => source.EntityId);
        // Only the much smaller exclusion and source sets need a cross-list
        // index. Duplicate physical owners are adjacent in the sorted array.
        var reserved = new HashSet<Guid>();
        foreach (var item in omitted)
            if (!reserved.Add(item.EntityId)) throw Duplicate();
        foreach (var source in water)
        {
            if (!reserved.Add(source.EntityId)) throw Duplicate();
            CheckSlots(source.Footprint);
        }
        for (int i = 0; i < bodies.Length; i++)
        {
            var body = bodies[i];
            if (declarations is not null && declarations.Bodies[i].EntityId != body.EntityId)
                throw new ArgumentException("Native declarations and bodies must have the same owners in the same order.");
            if ((i > 0 && bodies[i - 1].EntityId == body.EntityId) || reserved.Contains(body.EntityId))
                throw Duplicate();
            CheckSlots(body.Footprint);
        }
        static ArgumentException Duplicate() => new("Native snapshot contains duplicate entity identities.");
        void CheckSlots(IReadOnlyList<TimberbornMaterialFootprintSlot> slots)
        {
            for (int i = 0; i < slots.Count; i++)
                if (slots[i].CellIndex >= grid.CellCount)
                    throw new ArgumentOutOfRangeException(nameof(bodies), "A native footprint is outside the complete grid.");
        }
        _bodyVersion = new();
        _bodies = bodies;
        Grid = grid; Bodies = Array.AsReadOnly(bodies); Excluded = Array.AsReadOnly(omitted); WaterSources = Array.AsReadOnly(water);
    }
    public TimberbornInitialWorldCapture(FireGrid grid, IEnumerable<TimberbornInitialMaterialBody> bodies,
        IEnumerable<TimberbornInitialExcludedEntity> excluded, IEnumerable<TimberbornInitialWaterSource> waterSources,
        TimberbornInitialEnvironmentCapture environment, TimberbornInventoryDeclarationCapture inventoryDeclarations)
        : this(grid, bodies, excluded, waterSources, environment)
    {
        InventoryDeclarations = inventoryDeclarations ?? throw new ArgumentNullException(nameof(inventoryDeclarations));
        InventoryDeclarations.RequireOwners(Bodies);
    }
    // Only an exact native reread can authorize reuse of the immutable sorted body sets.
    internal TimberbornInitialWorldCapture WithEnvironment(TimberbornInitialEnvironmentCapture environment) =>
        new(this, environment);

    internal readonly record struct BodyRefresh(int Index, TimberbornInitialMaterialBody Body, TimberbornBodyInventoryDeclarations Roles);

    // Bodies and role evidence share canonical owner order. Reuse only when all
    // admission and layout facts still hold. Never edit a published prior reading.
    internal TimberbornInitialWorldCapture? RefreshBodies(IReadOnlyList<BodyRefresh> changes)
    {
        if (InventoryDeclarations is null) return null;
        if (changes.Count == 0) return this;
        var bodies = (TimberbornInitialMaterialBody[])_bodies.Clone();
        var slots = new int[changes.Count];
        int previous = -1;
        for (int n = 0; n < slots.Length; n++)
        {
            var change = changes[n];
            int i = change.Index;
            if (i <= previous || i >= Bodies.Count) return null;
            var roles = InventoryDeclarations.Bodies[i];
            if (roles.EntityId != change.Roles.EntityId || !roles.Declarations.SequenceEqual(change.Roles.Declarations) ||
                _bodies[i].CompareLayout(change.Body, exactStock: false) is not (MaterialLayoutChange.None or MaterialLayoutChange.MaterialContents))
                return null;
            slots[n] = i;
            previous = i;
            bodies[i] = change.Body;
        }
        return new(this, Environment, (bodies, slots));
    }

    // One transition only. The token cannot keep an earlier body array or
    // its history alive. Environment-only readings share the same transition.
    private readonly object _bodyVersion;
    private readonly object? _previousVersion;
    private readonly int[]? _refreshedSlots;

    internal bool TryGetRefresh(TimberbornInitialWorldCapture previous, out ReadOnlySpan<int> slots)
    {
        slots = ReferenceEquals(_previousVersion, previous._bodyVersion) ? _refreshedSlots : default;
        return !slots.IsEmpty;
    }

    private TimberbornInitialWorldCapture(TimberbornInitialWorldCapture verified, TimberbornInitialEnvironmentCapture environment,
        (TimberbornInitialMaterialBody[] Bodies, int[] Slots)? edit = null)
    {
        _bodyVersion = edit is null ? verified._bodyVersion : new object();
        _previousVersion = edit is null ? verified._previousVersion : verified._bodyVersion;
        _refreshedSlots = edit?.Slots ?? verified._refreshedSlots;
        var bodies = edit?.Bodies;
        if (environment.Grid != verified.Grid) throw new ArgumentException("Native projection grid changed.");
        Grid = verified.Grid;
        _bodies = bodies ?? verified._bodies;
        Bodies = bodies is null ? verified.Bodies : Array.AsReadOnly(bodies);
        Excluded = verified.Excluded;
        WaterSources = verified.WaterSources;
        InventoryDeclarations = verified.InventoryDeclarations;
        Environment = environment;
    }

    /// <summary>Null means unavailable historical/prototype evidence; it never means every owner had no inventories.</summary>
    public TimberbornInventoryDeclarationCapture? InventoryDeclarations { get; }
    public FireGrid Grid { get; }
    // The lifecycle reader walks the same private array as the public collection.
    // A field-only refresh shares both views. A body change replaces both.
    private readonly TimberbornInitialMaterialBody[] _bodies;
    internal ReadOnlySpan<TimberbornInitialMaterialBody> BodyRows => _bodies;
    public IReadOnlyList<TimberbornInitialMaterialBody> Bodies { get; }
    public IReadOnlyList<TimberbornInitialExcludedEntity> Excluded { get; }
    public IReadOnlyList<TimberbornInitialWaterSource> WaterSources { get; }
    public TimberbornInitialEnvironmentCapture Environment { get; }
    internal bool SameReadings(TimberbornInitialWorldCapture other) =>
        CompareBodies(other, exactStock: true, null) == MaterialLayoutChange.None && Environment.SameReadings(other.Environment);

    internal MaterialLayoutChange CompareLayout(TimberbornInitialWorldCapture other, MaterialLayoutUpdates? updates = null)
    {
        var change = CompareBodies(other, exactStock: false, updates);
        if (change != MaterialLayoutChange.None) return change;
        return Environment.SameMaterialBaseline(other.Environment) ? MaterialLayoutChange.None : MaterialLayoutChange.Environment;
    }

    // WithEnvironment is the only path that keeps all four immutable
    // collections. A refreshed stock or a new capture replaces the body list.
    internal bool SharesBodyCapture(TimberbornInitialWorldCapture other) =>
        ReferenceEquals(Bodies, other.Bodies) && ReferenceEquals(Excluded, other.Excluded) &&
        ReferenceEquals(WaterSources, other.WaterSources) &&
        ReferenceEquals(InventoryDeclarations, other.InventoryDeclarations);

    private MaterialLayoutChange CompareBodies(TimberbornInitialWorldCapture other, bool exactStock, MaterialLayoutUpdates? updates)
    {
        if (Grid != other.Grid || Bodies.Count != other.Bodies.Count) return MaterialLayoutChange.Membership;
        if (SharesBodyCapture(other)) return MaterialLayoutChange.None;
        // Only the immediately preceding capture supplied the checked
        // baseline. An independent capture or a gap compares every owner.
        ReadOnlySpan<int> slots = default;
        bool direct = !exactStock && other.TryGetRefresh(this, out slots);
        int count = direct ? slots.Length : _bodies.Length;
        for (int n = 0; n < count; n++)
        {
            int i = direct ? slots[n] : n;
            var change = _bodies[i].CompareLayout(other._bodies[i], exactStock);
            if (change == MaterialLayoutChange.MaterialContents && updates is not null)
                updates.RefreshMaterial(other._bodies[i]);
            else if (change != MaterialLayoutChange.None) return change;
        }
        if (direct) return MaterialLayoutChange.None;
        if (!Excluded.SequenceEqual(other.Excluded)) return MaterialLayoutChange.Exclusion;
        if (WaterSources.Count != other.WaterSources.Count) return MaterialLayoutChange.Sources;
        for (int i = 0; i < WaterSources.Count; i++)
        {
            var a = WaterSources[i];
            var b = other.WaterSources[i];
            if (a.EntityId != b.EntityId || a.SpecId != b.SpecId || a.Badwater != b.Badwater ||
                !a.Footprint.SequenceEqual(b.Footprint)) return MaterialLayoutChange.Sources;
        }
        if (InventoryDeclarations is null ? other.InventoryDeclarations is not null :
            other.InventoryDeclarations is null || !InventoryDeclarations.SameReadings(other.InventoryDeclarations))
            return MaterialLayoutChange.Inventory;
        return MaterialLayoutChange.None;
    }
}
