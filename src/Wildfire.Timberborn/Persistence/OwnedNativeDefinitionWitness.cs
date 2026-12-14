using Wildfire.Timberborn.Mapping;

namespace Wildfire.Timberborn.Persistence;

public enum OwnedNativeCompatibilityCapability
{
    Unavailable, Complete
}

/// <summary>Static named role, never current yield, availability, or a growth-generation cursor.</summary>
public sealed record OwnedNamedYieldDefinition
{
    public OwnedNamedYieldDefinition(TimberbornCapturedYieldRole role, string componentName, string goodId, int amount, bool removeOnCut)
    {
        if (!Enum.IsDefined(typeof(TimberbornCapturedYieldRole), role) || string.IsNullOrWhiteSpace(componentName) ||
            string.IsNullOrWhiteSpace(goodId) || amount < 0 || (removeOnCut && role != TimberbornCapturedYieldRole.Cuttable))
            throw new ArgumentException("Invalid static named yield definition.");
        Role = role;
        ComponentName = componentName;
        GoodId = goodId;
        Amount = amount;
        RemoveOnCut = removeOnCut;
    }
    public TimberbornCapturedYieldRole Role { get; }
    public string ComponentName { get; }
    public string GoodId { get; }
    public int Amount { get; }
    public bool RemoveOnCut { get; }
}

/// <summary>Compatibility evidence captured at formation, separate from the body's saved accounting definition.</summary>
public sealed class OwnedNativeDefinitionWitness
{
    public OwnedNativeDefinitionWitness(Guid entityId, string specId, TimberbornInitialBodyShape shape,
        TimberbornBurnableProfile bodyProfile, IEnumerable<TimberbornCellCoordinates> footprint,
        IEnumerable<OwnedNamedYieldDefinition> yields, IEnumerable<TimberbornBurnDamageResourceStack>? buildingCost)
        : this(entityId, specId, shape, bodyProfile, footprint, yields, buildingCost, null, false) { }

    public OwnedNativeDefinitionWitness(Guid entityId, string specId, TimberbornInitialBodyShape shape,
        TimberbornBurnableProfile bodyProfile, IEnumerable<TimberbornCellCoordinates> footprint,
        IEnumerable<OwnedNamedYieldDefinition> yields, IEnumerable<TimberbornBurnDamageResourceStack>? buildingCost,
        IEnumerable<TimberbornInventoryDeclaration> inventoryDeclarations)
        : this(entityId, specId, shape, bodyProfile, footprint, yields, buildingCost,
            inventoryDeclarations ?? throw new ArgumentNullException(nameof(inventoryDeclarations)), true) { }

    private OwnedNativeDefinitionWitness(Guid entityId, string specId, TimberbornInitialBodyShape shape,
        TimberbornBurnableProfile bodyProfile, IEnumerable<TimberbornCellCoordinates> footprint,
        IEnumerable<OwnedNamedYieldDefinition> yields, IEnumerable<TimberbornBurnDamageResourceStack>? buildingCost,
        IEnumerable<TimberbornInventoryDeclaration>? inventoryDeclarations, bool inventoryEvidence)
    {
        if (entityId == Guid.Empty || string.IsNullOrWhiteSpace(specId) ||
            !Enum.IsDefined(typeof(TimberbornInitialBodyShape), shape) ||
            string.IsNullOrWhiteSpace(bodyProfile.SpecId) || string.IsNullOrWhiteSpace(bodyProfile.Type) ||
            bodyProfile.FuelValue > 15 || bodyProfile.Flammability > 3 || bodyProfile.DestructionThreshold < 0)
            throw new ArgumentException("Witness requires one exact supported static native body.");
        if (TimberbornPassiveMaterialPolicy.IsPassiveShape(shape) &&
            (bodyProfile.FuelValue != 0 || bodyProfile.Flammability != 0 || bodyProfile.DamageCapacity != 0))
            throw new ArgumentException("Passive native witness cannot assert a burnable body definition.");
        bool building = shape is TimberbornInitialBodyShape.Structure or TimberbornInitialBodyShape.Stockpile;
        if (building != (buildingCost is not null))
            throw new ArgumentException("Building witness requires its exact static cost, including empty cost.");
        var cells = footprint.OrderBy(c => c.Z).ThenBy(c => c.Y).ThenBy(c => c.X).ToArray();
        if (cells.Length == 0 || cells.Any(c => c.X < 0 || c.Y < 0 || c.Z < 0) || cells.Distinct().Count() != cells.Length)
            throw new ArgumentException("Static native footprint must be complete and unique.");
        var named = yields.OrderBy(y => y.ComponentName, StringComparer.Ordinal).ToArray();
        if (named.Select(y => y.ComponentName).Distinct(StringComparer.Ordinal).Count() != named.Length)
            throw new ArgumentException("Static named roles must be unique.");
        var cost = buildingCost?.OrderBy(s => s.ResourceId, StringComparer.Ordinal).ToArray();
        if (cost is not null && (cost.Any(s => string.IsNullOrWhiteSpace(s.ResourceId) || s.Amount < 0) ||
            cost.Select(s => s.ResourceId).Distinct(StringComparer.Ordinal).Count() != cost.Length))
            throw new ArgumentException("Static construction costs must have unique resource ids.");
        var inventory = inventoryDeclarations?.ToArray();
        if (inventory is not null && (inventory.Any(d => d is null) ||
            inventory.Select(d => d.Role).Distinct().Count() != inventory.Length ||
            inventory.Select(d => d.ComponentName).Distinct(StringComparer.Ordinal).Count() != inventory.Length))
            throw new ArgumentException("Static inventory declarations require unique native roles and names.");
        InventoryDeclarations = inventoryEvidence ? Array.AsReadOnly(inventory!.OrderBy(d => d.Role).ToArray()) : null;
        EntityId = entityId;
        SpecId = specId;
        Shape = shape;
        BodyProfile = bodyProfile;
        LocalFootprint = Array.AsReadOnly(cells);
        Yields = Array.AsReadOnly(named);
        BuildingCost = cost is null ? null : Array.AsReadOnly(cost);
    }
    /// <summary>Null is unknown legacy evidence; an explicit empty list proves no declared inventories.</summary>
    public IReadOnlyList<TimberbornInventoryDeclaration>? InventoryDeclarations { get; }
    public Guid EntityId { get; }
    public string SpecId { get; }
    public TimberbornInitialBodyShape Shape { get; }
    public TimberbornBurnableProfile BodyProfile { get; }
    public IReadOnlyList<TimberbornCellCoordinates> LocalFootprint { get; }
    public IReadOnlyList<OwnedNamedYieldDefinition> Yields { get; }
    public IReadOnlyList<TimberbornBurnDamageResourceStack>? BuildingCost { get; }
    public NativeBurnTargetFamily Family => TimberbornPassiveMaterialPolicy.Family(Shape);
    internal static OwnedNativeDefinitionWitness Capture(TimberbornInitialMaterialBody body) => new(body.EntityId, body.SpecId, body.Shape,
        body.BodyProfile, body.Footprint.Select(slot => slot.LocalCoordinates), body.Yields.Select(y => new OwnedNamedYieldDefinition(
            y.Role, y.ComponentName, y.DeclaredGoodId, y.DeclaredAmount, y.RemoveOnCut)), body.ConstructionResources);

    internal static OwnedNativeDefinitionWitness Capture(TimberbornInitialMaterialBody body,
        IReadOnlyList<TimberbornInventoryDeclaration> inventoryDeclarations) => new(body.EntityId, body.SpecId, body.Shape,
        body.BodyProfile, body.Footprint.Select(slot => slot.LocalCoordinates), body.Yields.Select(y => new OwnedNamedYieldDefinition(
            y.Role, y.ComponentName, y.DeclaredGoodId, y.DeclaredAmount, y.RemoveOnCut)), body.ConstructionResources, inventoryDeclarations);

    // The capture and witness constructors put these lists in the same canonical
    // order. Compare the declaration fields only, never actual harvest or stock.
    internal bool MatchesBody(TimberbornInitialMaterialBody body, IReadOnlyList<TimberbornInventoryDeclaration>? declarations)
    {
        if (EntityId != body.EntityId || SpecId != body.SpecId || Shape != body.Shape || BodyProfile != body.BodyProfile ||
            LocalFootprint.Count != body.Footprint.Count || Yields.Count != body.Yields.Count) return false;
        for (int i = 0; i < LocalFootprint.Count; i++)
            if (LocalFootprint[i] != body.Footprint[i].LocalCoordinates) return false;
        for (int i = 0; i < Yields.Count; i++)
        {
            var saved = Yields[i];
            var current = body.Yields[i];
            if (saved.Role != current.Role || saved.ComponentName != current.ComponentName ||
                saved.GoodId != current.DeclaredGoodId || saved.Amount != current.DeclaredAmount ||
                saved.RemoveOnCut != current.RemoveOnCut) return false;
        }
        return SameOptional(BuildingCost, body.ConstructionResources) && SameOptional(InventoryDeclarations, declarations);
    }

    private static bool SameOptional<T>(IReadOnlyList<T>? a, IReadOnlyList<T>? b) =>
        ReferenceEquals(a, b) || a is not null && b is not null && a.Count == b.Count &&
            (a.Count == 0 || a.SequenceEqual(b));

    internal bool Matches(OwnedNativeDefinitionWitness other) => EntityId == other.EntityId && SpecId == other.SpecId &&
        Shape == other.Shape && BodyProfile == other.BodyProfile && LocalFootprint.SequenceEqual(other.LocalFootprint) &&
        Yields.SequenceEqual(other.Yields) && (BuildingCost is null ? other.BuildingCost is null :
            other.BuildingCost is not null && BuildingCost.SequenceEqual(other.BuildingCost)) &&
        (InventoryDeclarations is null ? other.InventoryDeclarations is null :
            other.InventoryDeclarations is not null && InventoryDeclarations.SequenceEqual(other.InventoryDeclarations));
}

/// <summary>Legacy evidence covers retained owners; inventory-complete evidence keeps every original owner, including retired.</summary>
public sealed class OwnedNativeDefinitionSet
{
    private readonly IReadOnlyDictionary<Guid, OwnedNativeDefinitionWitness> _byId;
    public OwnedNativeDefinitionSet(IEnumerable<OwnedNativeDefinitionWitness> definitions) : this(definitions, false) { }
    public static OwnedNativeDefinitionSet WithInventoryDeclarations(IEnumerable<OwnedNativeDefinitionWitness> definitions) => new(definitions, true);
    private OwnedNativeDefinitionSet(IEnumerable<OwnedNativeDefinitionWitness> definitions, bool hasInventoryDeclarations)
    {
        var values = NativeFieldOrder.ByIdentity(definitions, static d => d?.EntityId ?? Guid.Empty);
        var byId = new Dictionary<Guid, OwnedNativeDefinitionWitness>(values.Length);
        foreach (var witness in values)
        {
            if (witness is null || !byId.TryAdd(witness.EntityId, witness))
                throw new ArgumentException("Missing or duplicate native witness.");
            if ((witness.InventoryDeclarations is not null) != hasInventoryDeclarations)
                throw new ArgumentException("Native witness set cannot mix or discard inventory declaration evidence.");
        }
        Definitions = Array.AsReadOnly(values);
        HasInventoryDeclarations = hasInventoryDeclarations;
        _byId = byId;
    }
    public bool HasInventoryDeclarations { get; }
    public IReadOnlyList<OwnedNativeDefinitionWitness> Definitions { get; }
    internal OwnedNativeDefinitionWitness Get(Guid id) => _byId.TryGetValue(id, out var witness) ? witness :
        throw new ArgumentException("Canonical owner has no static native witness.");
    internal void Validate(IReadOnlyList<OwnedConsequenceOwner> owners)
    {
        var expected = HasInventoryDeclarations ? owners.ToArray() : owners.Where(o => o.Retention == OwnedBodyRetention.RetainedBody).ToArray();
        if (expected.Length != Definitions.Count || expected.Any(o => !_byId.TryGetValue(o.EntityId, out var d) ||
            d.Family != o.Family || (o.Retention == OwnedBodyRetention.RetainedBody && d.SpecId != o.Profile!.SpecId)))
            throw new ArgumentException("Native witnesses must match exactly their canonical owner identities.");
    }
    internal OwnedNativeDefinitionSet ForOwners(IReadOnlyList<OwnedConsequenceOwner> owners)
    {
        if (HasInventoryDeclarations) { Validate(owners); return this; }
        return new(owners.Where(o => o.Retention == OwnedBodyRetention.RetainedBody).Select(o => Get(o.EntityId)));
    }
}
