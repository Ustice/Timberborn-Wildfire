using Wildfire.Core;

namespace Wildfire.Timberborn.Mapping;

public enum TimberbornCapturedYieldRole { Cuttable, Gatherable, Unclassified }
public enum TimberbornInitialBodyShape { Structure, Stockpile, Tree, Crop, Vegetation, Infrastructure, GoodStack, Unknown, RecoveredGoodStack, Brush }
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
internal readonly record struct CapturedYieldFacts(TimberbornNamedYieldMaterial? Primary,
    bool Classified, bool Enabled, bool HasRemainingCuttableYield, bool HasUnknownGood)
{
    internal static CapturedYieldFacts Read(TimberbornNamedYieldMaterial[] yields, TimberbornInitialBodyShape shape)
    {
        bool classified = true, enabled = true;
        bool hasRemainingCuttableYield = false, hasUnknownGood = false;
        int cuts = 0, gathers = 0;
        TimberbornNamedYieldMaterial? cut = null, gather = null;
        foreach (var item in yields)
        {
            enabled &= item.YieldEnabled;
            hasUnknownGood |= !item.GoodProfile.Known;
            switch (item.Role)
            {
                case TimberbornCapturedYieldRole.Cuttable:
                    cuts++;
                    cut = item;
                    hasRemainingCuttableYield |= item.ActualAmount != 0;
                    break;
                case TimberbornCapturedYieldRole.Gatherable: gathers++; gather = item; break;
                default: classified = false; break;
            }
        }
        // Fruit and resin never stand in for the tree's wood, even when
        // wood is missing or more than one cuttable component was observed.
        var primary = cuts == 1 ? cut : null;
        if (cuts == 0 && shape != TimberbornInitialBodyShape.Tree && gathers == 1) primary = gather;
        return new(primary, classified, enabled, hasRemainingCuttableYield, hasUnknownGood);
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
        var stocked = values.Where(good => good.Amount > 0)
            .OrderBy(good => good.ResourceId, StringComparer.Ordinal).ToArray();
        Stock = new PublishedRows<TimberbornStoredGoodStack>(stocked);
        if (Stock.Select(good => good.ResourceId).Distinct(StringComparer.Ordinal).Count() != Stock.Count)
            throw new ArgumentException("Native inventory contains duplicate resource entries.", nameof(stock));
        Goods = new PublishedRows<TimberbornResourceFuelProfile>(
            Array.ConvertAll(stocked, static good => TimberbornResourceFuelCatalog.Default.Lookup(good.ResourceId)));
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
        CapturedSlots = CapturedFootprint.ForBody(footprint);
        var yieldParts = yields.OrderBy(yield => yield.ComponentName, StringComparer.Ordinal).ToArray();
        var inventoryParts = inventories.OrderBy(inventory => inventory.Declaration.Role).ToArray();
        if (yieldParts.Select(yield => yield.ComponentName).Distinct(StringComparer.Ordinal).Count() != yieldParts.Length ||
            inventoryParts.Select(inventory => inventory.Declaration.Role).Distinct().Count() != inventoryParts.Length ||
            inventoryParts.Select(inventory => inventory.Declaration.ComponentName).Distinct(StringComparer.Ordinal).Count() != inventoryParts.Length)
            throw new ArgumentException("Initial body contains ambiguous native component roles.");
        EntityId = entityId; SpecId = specId; Shape = shape;
        YieldFacts = CapturedYieldFacts.Read(yieldParts, shape);
        if (isHarvestedTree && (shape != TimberbornInitialBodyShape.Tree ||
            YieldFacts.Primary is not { Role: TimberbornCapturedYieldRole.Cuttable, ActualAmount: 0, RemoveOnCut: false }))
            throw new ArgumentException("Harvested-tree evidence requires its exact removed native wood yield.");
        IsHarvestedTree = isHarvestedTree;
        Yields = new PublishedRows<TimberbornNamedYieldMaterial>(yieldParts);
        Inventories = new PublishedRows<TimberbornInventoryMaterial>(inventoryParts);
        BodyProfile = shape == TimberbornInitialBodyShape.Brush
            ? TimberbornBrush.ReadProfile(this) : TimberbornBurnableCatalog.Default.Lookup(specId);
        FuelHeight = HeightAt(treeGrowth);
        Family = TimberbornPassiveMaterialPolicy.Family(shape);
        PhysicalBodyKind = shape switch { TimberbornInitialBodyShape.Structure or TimberbornInitialBodyShape.Stockpile => TimberbornBurnDamageTargetKind.Structure,
            TimberbornInitialBodyShape.Brush => TimberbornBurnDamageTargetKind.Brush,
            TimberbornInitialBodyShape.Tree => TimberbornBurnDamageTargetKind.Tree, TimberbornInitialBodyShape.Crop => TimberbornBurnDamageTargetKind.Crop,
            TimberbornInitialBodyShape.Vegetation => TimberbornBurnDamageTargetKind.Resource, TimberbornInitialBodyShape.Infrastructure => TimberbornBurnDamageTargetKind.Infrastructure,
            TimberbornInitialBodyShape.GoodStack or TimberbornInitialBodyShape.RecoveredGoodStack => TimberbornBurnDamageTargetKind.Storage, _ => TimberbornBurnDamageTargetKind.Unknown };
        CompositionGaps = new PublishedRows<TimberbornInitialCompositionGap>(FindGaps().Distinct().ToArray());
    }
    public Guid EntityId { get; }
    public string SpecId { get; }
    public TimberbornInitialBodyShape Shape { get; }
    /// <summary>Settled native removed-wood evidence, not evidence of any previous owned fuel or damage.</summary>
    public bool IsHarvestedTree { get; }

    // Native placement reserves the entire tree. Only the occupied growth
    // band contributes fuel. Never include a live growth fraction in identity.
    internal int? FuelHeight { get; }

    internal bool HasCapturedStock()
    {
        for (int i = 0; i < Inventories.Count; i++)
            if (Inventories[i].Stock.Count != 0) return true;
        return false;
    }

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
    internal CapturedFootprint CapturedSlots { get; }
    public IReadOnlyList<TimberbornMaterialFootprintSlot> Footprint => CapturedSlots;
    public IReadOnlyList<TimberbornNamedYieldMaterial> Yields { get; }
    internal CapturedYieldFacts YieldFacts { get; }
    public IReadOnlyList<TimberbornInventoryMaterial> Inventories { get; }
    public IReadOnlyList<TimberbornInitialCompositionGap> CompositionGaps { get; }
    public IReadOnlyList<TimberbornBurnDamageResourceStack>? ConstructionResources { get; }

    // Only the definition belongs to this immutable reading. The caller still
    // decides whether the current lifecycle permits ground stock. Never use
    // the tree's original footprint for that separate material generation.
    private TimberbornMaterialProjection? _material;
    internal TimberbornMaterialProjection Material => MaterialFor(harvestedStock: false);

    internal TimberbornMaterialProjection MaterialFor(bool harvestedStock)
    {
        var cached = _material;
        if (cached is null || cached.IsHarvestedStock != harvestedStock)
            return _material = Compile();
#if WILDFIRE_VERIFY_PROJECTION
        var fresh = Compile();
        if (fresh.EntityId != cached.EntityId || fresh.MaterialGeneration != cached.MaterialGeneration ||
            !fresh.Footprint.SequenceEqual(cached.Footprint) || !fresh.ExposedFootprint.SequenceEqual(cached.ExposedFootprint) ||
            !fresh.Parts.SequenceEqual(cached.Parts))
            throw new InvalidOperationException("Retained material differs from a fresh projection.");
#endif
        return cached;

        TimberbornMaterialProjection Compile() => harvestedStock
            ? TimberbornHarvestedTreeMaterial.Compile(this)
            : TimberbornMaterialProjectionCompiler.Compile(this);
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

    // The native reader sends changed unowned remnants back through admission.
    // An owned stump keeps its place when its last physical stack disappears.
    // Planning still sees an inventory change and checks whether to detach the wood.
    internal bool CanRefreshRow(TimberbornInitialMaterialBody next) => CompareLayout(next, exactStock: false) switch
    {
        MaterialLayoutChange.None or MaterialLayoutChange.MaterialContents => true,
        MaterialLayoutChange.Harvest => CanRefreshHarvest(next),
        MaterialLayoutChange.Inventory => IsHarvestedTree && next.Inventories.Count == 0 &&
            Inventories.Count == 1 && Inventories[0] is
                { Declaration.Role: TimberbornNativeInventoryRole.GoodStack, Enabled: true, Stock.Count: > 0 },
        _ => false
    };

    // The change still reports Harvest to material planning. Only the
    // native row can stay in place while the ground stock replaces the tree.
    private bool CanRefreshHarvest(TimberbornInitialMaterialBody next)
    {
        if (IsHarvestedTree || !next.IsHarvestedTree || HasCapturedStock() || !next.HasCapturedStock() ||
            !HasOnlyHarvestStack() || !next.HasOnlyHarvestStack() || ConstructionResources is not null ||
            next.ConstructionResources is not null || !Footprint.SequenceEqual(next.Footprint) ||
            Yields.Count != next.Yields.Count) return false;
        for (int i = 0; i < Yields.Count; i++)
            if (!Yields[i].SameDeclaration(next.Yields[i])) return false;
        return true;
    }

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
        return new PublishedRows<TimberbornBurnDamageResourceStack>(costs);
    }

    private IEnumerable<TimberbornInitialCompositionGap> FindGaps()
    {
        if (!BodyProfile.Known) yield return TimberbornInitialCompositionGap.UnknownBodyProfile;
        if (TimberbornInventoryDeclarationCapture.MaterialSupportGap(Shape, Inventories.Select(inventory => inventory.Declaration).ToArray()) is { } inventoryGap)
            yield return inventoryGap;
        if (Yields.Count > 0) yield return TimberbornInitialCompositionGap.NaturalBudgetUnresolved;
        if (!YieldFacts.Enabled) yield return TimberbornInitialCompositionGap.YieldUnavailable;
        if (Yields.Count > 1) yield return TimberbornInitialCompositionGap.MultipleNamedYields;
        if (!YieldFacts.Classified) yield return TimberbornInitialCompositionGap.UnclassifiedYield;
        if (YieldFacts.HasUnknownGood || Inventories.SelectMany(inventory => inventory.Goods).Any(good => !good.Known))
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
        if (entityId == Guid.Empty || string.IsNullOrWhiteSpace(specId))
            throw new ArgumentException("Water source requires a complete native footprint and identity.");
        EntityId = entityId; SpecId = specId; Badwater = badwater;
        Footprint = CapturedFootprint.ForWaterSource(footprint);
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
        : this(grid, excluded, waterSources, environment,
            CapturedBodyRows.Project(NativeFieldOrder.ByIdentity(bodies, static body => body.EntityId), static body => body), null) { }

    // The native reader has already ordered the complete checks once. Project
    // directly into private arrays and verify every owner at its final slot.
    internal static TimberbornInitialWorldCapture FromOrdered<T>(T[] checks,
        Converter<T, TimberbornInitialMaterialBody> body, Converter<T, TimberbornBodyInventoryDeclarations> declarations,
        IEnumerable<TimberbornInitialExcludedEntity> excluded, IEnumerable<TimberbornInitialWaterSource> waterSources,
        TimberbornInitialEnvironmentCapture environment) =>
        new(environment.Grid, excluded, waterSources, environment, CapturedBodyRows.Project(checks, body),
            TimberbornInventoryDeclarationCapture.FromOrdered(checks, declarations));

    private TimberbornInitialWorldCapture(FireGrid grid, IEnumerable<TimberbornInitialExcludedEntity> excluded,
        IEnumerable<TimberbornInitialWaterSource> waterSources, TimberbornInitialEnvironmentCapture environment,
        CapturedBodyRows bodies, TimberbornInventoryDeclarationCapture? declarations)
    {
        Environment = environment ?? throw new ArgumentNullException(nameof(environment));
        if (environment.Grid != grid) throw new ArgumentException("Body and environmental captures must share a grid.");
        InventoryDeclarations = declarations;
        var omitted = NativeFieldOrder.ByIdentity(excluded, static entity => entity.EntityId);
        var water = NativeFieldOrder.ByIdentity(waterSources, static source => source.EntityId);
        var reserved = new HashSet<Guid>(omitted.Length + water.Length);
        foreach (var item in omitted)
            if (!reserved.Add(item.EntityId)) throw Duplicate();
        foreach (var source in water)
        {
            if (!reserved.Add(source.EntityId)) throw Duplicate();
            foreach (var slot in source.Footprint) CheckCell(slot.CellIndex);
        }
        // A settlement can have thousands of bodies and just a handful of
        // water sources and exclusions. Search the verified order for those
        // few IDs. For crowded sets, keep the linear hash check.
        bool searchBodies = reserved.Count <= bodies.Count / 16;
        var roles = declarations is null ? default : declarations.Rows;
        for (int i = 0; i < bodies.Count; i++)
        {
            var body = bodies[i];
            // Matching the strictly ordered declarations proves uniqueness.
            // Independent captures have sorted bodies but no declarations.
            if (declarations is null && i > 0 && bodies[i - 1].EntityId == body.EntityId) throw Duplicate();
            if (declarations is not null && roles[i].EntityId != body.EntityId)
                throw new ArgumentException("Native declarations and bodies must have the same owners in the same order.");
            if (!searchBodies && reserved.Contains(body.EntityId)) throw Duplicate();
            CheckCell(body.CapturedSlots.HighestCellIndex);
        }
        if (searchBodies)
        {
            foreach (var id in reserved)
                if (NativeFieldOrder.IndexOf(bodies, id, static body => body.EntityId) >= 0) throw Duplicate();
        }
        static ArgumentException Duplicate() => new("Native snapshot contains duplicate entity identities.");
        void CheckCell(int index)
        {
            if (index >= grid.CellCount)
                throw new ArgumentOutOfRangeException(nameof(bodies), "A native footprint is outside the complete grid.");
        }
        BodyRows = bodies;
        Grid = grid;
        Excluded = new PublishedRows<TimberbornInitialExcludedEntity>(omitted);
        WaterSources = new PublishedRows<TimberbornInitialWaterSource>(water);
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

    // Bodies and role evidence share canonical owner order. Keeping that order
    // does not authorize reuse of the previous material layout.
    internal TimberbornInitialWorldCapture? RefreshBodies(IReadOnlyList<BodyRefresh> changes)
    {
        if (InventoryDeclarations is null) return null;
        if (changes.Count == 0) return this;
        var rows = BodyRows.Refresh(changes, InventoryDeclarations);
        return rows is null ? null : new(this, Environment, rows);
    }

    internal bool TryGetRefresh(TimberbornInitialWorldCapture previous, out ReadOnlySpan<int> slots) =>
        BodyRows.TryGetRefresh(previous.BodyRows, out slots);

    private TimberbornInitialWorldCapture(TimberbornInitialWorldCapture verified, TimberbornInitialEnvironmentCapture environment,
        CapturedBodyRows? bodies = null)
    {
        if (environment.Grid != verified.Grid) throw new ArgumentException("Native projection grid changed.");
        Grid = verified.Grid;
        BodyRows = bodies ?? verified.BodyRows;
        Excluded = verified.Excluded;
        WaterSources = verified.WaterSources;
        InventoryDeclarations = verified.InventoryDeclarations;
        Environment = environment;
    }

    /// <summary>Null means unavailable historical/prototype evidence; it never means every owner had no inventories.</summary>
    public TimberbornInventoryDeclarationCapture? InventoryDeclarations { get; }
    public FireGrid Grid { get; }
    internal CapturedBodyRows BodyRows { get; }
    public IReadOnlyList<TimberbornInitialMaterialBody> Bodies => BodyRows;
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
        int count = direct ? slots.Length : BodyRows.Count;
        for (int n = 0; n < count; n++)
        {
            int i = direct ? slots[n] : n;
            var change = BodyRows[i].CompareLayout(other.BodyRows[i], exactStock);
            if (change == MaterialLayoutChange.MaterialContents && updates is not null)
                updates.RefreshMaterial(other.BodyRows[i]);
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
