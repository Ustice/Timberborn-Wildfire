using Wildfire.Core;

namespace Wildfire.Timberborn.Mapping;

/// <summary>Initial material definition. Fuel here is never the simulator's remaining fuel.</summary>
public sealed record TimberbornMaterialPart
{
    private TimberbornMaterialPart(string key, int priority, byte fuel, byte flammability, WildfireMaterialClass materialClass)
    { Key = key; Priority = priority; InitialFuel = fuel; Flammability = flammability; MaterialClass = materialClass; }
    public string Key { get; }
    public int Priority { get; }
    public byte InitialFuel { get; }
    public byte Flammability { get; }
    public WildfireMaterialClass MaterialClass { get; }
    internal bool IsInertPath { get; private init; }
    internal bool IsRecoveredPile => Key == "recovered-stock";
    internal bool ExplosiveStock { get; private init; }
    internal bool ContaminatedStock { get; private init; }
    internal bool IsTank { get; private init; }
    internal bool Oil { get; private init; }
    public bool IsStorage => MaterialClass == WildfireMaterialClass.Storage;

    public static TimberbornMaterialPart Building(string specId)
    {
        var part = From("structure", new TimberbornBuildingAdapter().CreateBuildingSource(0, 0, 0, specId));
        if (TankContents.IsTankBody(specId)) return part with { IsTank = true };
        return (specId is "Path" or "Path(Clone)") && part.InitialFuel == 0 && part.Flammability == 0
            ? part with { IsInertPath = true } : part;
    }
    public static TimberbornMaterialPart Infrastructure() => From("infrastructure", new TimberbornBuildingAdapter().CreateNonBurnableSource(0, 0, 0));
    public static TimberbornMaterialPart Tree(string specId) => From("tree", new TimberbornResourceAdapter().CreateTreeSource(0, 0, 0, specId));
    public static TimberbornMaterialPart Crop(string specId) => From("crop", new TimberbornResourceAdapter().CreateCropSource(0, 0, 0, specId));

    public static TimberbornMaterialPart StoredGood(string goodId)
    {
        var profile = TimberbornResourceFuelCatalog.Default.Lookup(goodId);
        return new("stored:" + goodId, 2, profile.FuelValue, profile.Flammability,
            profile.Known ? WildfireMaterialClass.Storage : WildfireMaterialClass.Unknown)
        {
            ExplosiveStock = profile.CanExplode,
            Oil = TankContents.Flares(goodId),
            ContaminatedStock = profile.Contaminated
        };
    }

    internal static TimberbornMaterialPart Passive(TimberbornInitialMaterialBody body)
    {
        TimberbornPassiveMaterialPolicy.RequireInert(body);
        return new("passive", body.Shape == TimberbornInitialBodyShape.Infrastructure ? 3 : 2, 0, 0,
            body.BodyProfile.Known ? WildfireMaterialClass.Infrastructure : WildfireMaterialClass.Unknown);
    }

    internal static TimberbornMaterialPart Brush() => new("brush", 2, TimberbornBrush.Profile.FuelValue,
        TimberbornBrush.Profile.Flammability, WildfireMaterialClass.Brush);

    internal static TimberbornMaterialPart RecoveredStock() => new("recovered-stock", 2, 0, 0, WildfireMaterialClass.Unknown);

    public static TimberbornMaterialPart Vegetation(string specId)
    {
        var profile = TimberbornBurnableCatalog.Default.Lookup(specId);
        if (!profile.Known || profile.Type != "bush")
            throw new ArgumentException("Vegetation requires a known native bush material profile.", nameof(specId));
        return new TimberbornMaterialPart("vegetation", 2, profile.FuelValue, profile.Flammability,
            WildfireMaterialClass.Vegetation);
    }

    private static TimberbornMaterialPart From(string key, TimberbornCellSource source)
    {
        if (source.Building is { } building)
            return new TimberbornMaterialPart(key, 3, building.Fuel, building.Flammability, source.MaterialClass);
        if (source.Resource is { } resource)
            return new TimberbornMaterialPart(key, 2, resource.Fuel, resource.Flammability, source.MaterialClass);
        throw new InvalidOperationException("Native material part requires an existing building or resource definition.");
    }
}

public sealed class TimberbornMaterialProjection
{
    public TimberbornMaterialProjection(Guid entityId, IEnumerable<TimberbornMaterialFootprintSlot> footprint,
        IEnumerable<TimberbornMaterialPart> parts, uint materialGeneration = 0)
        : this(entityId, footprint, parts, materialGeneration, null) { }

    internal TimberbornMaterialProjection(Guid entityId, IEnumerable<TimberbornMaterialFootprintSlot> footprint,
        IEnumerable<TimberbornMaterialPart> parts, uint materialGeneration, int? fuelHeight)
    {
        if (entityId == Guid.Empty) throw new ArgumentException("Native entity identity is required.", nameof(entityId));
        EntityId = entityId;
        MaterialGeneration = materialGeneration;
        Footprint = CapturedFootprint.ForProjection(footprint);
        var definitions = parts.ToArray();
        if (definitions.Length == 0 || definitions.Select(part => part.Key).Distinct(StringComparer.Ordinal).Count() != definitions.Length)
            throw new ArgumentException("Projection requires unique material part keys.", nameof(parts));
        if (definitions.Count(part => !part.IsStorage) > 1)
            throw new ArgumentException("Multiple non-storage definitions for one native entity are unsupported.", nameof(parts));
        ExposedFootprint = fuelHeight is null ? Footprint :
            new PublishedRows<TimberbornMaterialFootprintSlot>(Footprint.Where(slot => slot.LocalCoordinates.Z < fuelHeight.Value).ToArray());
        if (ExposedFootprint.Count == 0) throw new ArgumentException("A growing tree requires a base.");
        Parts = new PublishedRows<TimberbornMaterialPart>(definitions);
    }
    public Guid EntityId { get; }
    public uint MaterialGeneration { get; }
    internal bool IsHarvestedStock => MaterialGeneration == TimberbornOwnedRemnantValidation.HarvestedStockGeneration;
    public IReadOnlyList<TimberbornMaterialFootprintSlot> Footprint { get; }
    internal IReadOnlyList<TimberbornMaterialFootprintSlot> ExposedFootprint { get; }
    public IReadOnlyList<TimberbornMaterialPart> Parts { get; }
}

public readonly record struct TimberbornMaterialOwner(Guid EntityId, uint TargetId, uint SlotId)
{
    internal bool MatchesSlot(FireSimSnapshot field, int cell) =>
        field.TargetIds[cell] == TargetId && field.SlotIds[cell] == SlotId;
}

public sealed record TimberbornMaterialContributor(TimberbornMaterialOwner Owner, IReadOnlyList<TimberbornMaterialPart> Parts);

/// <summary>One coherent desired material, plus every hidden contributor. Not a GPU receipt or current fuel state.</summary>
public sealed record TimberbornResolvedMaterialCell(int CellIndex, TimberbornMaterialOwner? Owner,
    ushort PackedDefinition, WildfireMaterialFieldProfile Profile, bool HasSameEntityStorageComposite,
    IReadOnlyList<TimberbornMaterialContributor> Contributors)
{
    internal FireSimMaterialDefinition Definition() => new(Profile.MaterialClass, Profile.BurnCapacity,
        Profile.AshQuality, Profile.ContaminationBehavior, (byte)PackedCell.Fuel(PackedDefinition),
        (byte)PackedCell.Flammability(PackedDefinition), (byte)PackedCell.Terrain(PackedDefinition));

    // A hidden pile cannot contribute a hazard to the fuel above it.
    internal BurnMaterial ReviewBurnMaterial(uint packedState, Func<int, FireSimMaterialIdentity, bool> ownsSettled)
    {
        var field = new BurnMaterial(packedState, false);
        if (Owner is not { } owner) return field;
        for (int i = 0; i < Contributors.Count; i++)
        {
            var contributor = Contributors[i];
            if (contributor.Owner != owner) continue;
            var parts = contributor.Parts;
            bool explosive = false, contaminated = false, tank = false, oil = false;
            for (int j = 0; j < parts.Count; j++)
            {
                explosive |= parts[j].ExplosiveStock;
                contaminated |= parts[j].ContaminatedStock;
                tank |= parts[j].IsTank;
                oil |= parts[j].Oil;
            }
            if ((explosive || contaminated || (tank && oil)) && ownsSettled(CellIndex, new(owner.TargetId, owner.SlotId)))
                return new(packedState, explosive, contaminated) { OilTank = tank && oil };
            break;
        }
        return field;
    }

    // Overlapping occupants can stay bound without owning the visible fuel.
    internal FireSimMaterialIdentity? IdentityFor(Guid? requiredOwner) =>
        Owner is { } owner && (requiredOwner is null || owner.EntityId == requiredOwner)
            ? new(owner.TargetId, owner.SlotId) : null;
}
