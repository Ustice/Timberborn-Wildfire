namespace Wildfire.Timberborn.Mapping;

/// <summary>Original or current native declaration evidence, including an explicit empty set for an owner.</summary>
public sealed class TimberbornBodyInventoryDeclarations
{
    public TimberbornBodyInventoryDeclarations(Guid entityId, IEnumerable<TimberbornInventoryDeclaration> declarations)
    {
        if (entityId == Guid.Empty) throw new ArgumentException("Native declaration evidence requires an owner.", nameof(entityId));
        var copied = declarations?.ToArray() ?? throw new ArgumentNullException(nameof(declarations));
        if (copied.Any(value => value is null) || copied.Select(value => value.Role).Distinct().Count() != copied.Length ||
            copied.Select(value => value.ComponentName).Distinct(StringComparer.Ordinal).Count() != copied.Length)
            throw new ArgumentException("Native declaration roles and component names must be unique.");
        EntityId = entityId;
        Declarations = Array.AsReadOnly(copied.OrderBy(value => value.Role).ToArray());
    }
    public Guid EntityId { get; }
    public IReadOnlyList<TimberbornInventoryDeclaration> Declarations { get; }
}

/// <summary>Copied evidence only; this allocates no native, material or inventory ownership.</summary>
public sealed class TimberbornInventoryDeclarationCapture
{
    private readonly IReadOnlyDictionary<Guid, IReadOnlyList<TimberbornInventoryDeclaration>> _byId;
    public TimberbornInventoryDeclarationCapture(IEnumerable<TimberbornBodyInventoryDeclarations> bodies)
    {
        var copied = bodies?.OrderBy(body => body.EntityId).ToArray() ?? throw new ArgumentNullException(nameof(bodies));
        if (copied.Select(body => body.EntityId).Distinct().Count() != copied.Length)
            throw new ArgumentException("Each native owner requires exactly one declaration set.");
        Bodies = Array.AsReadOnly(copied);
        _byId = copied.ToDictionary(body => body.EntityId, body => body.Declarations);
    }
    public IReadOnlyList<TimberbornBodyInventoryDeclarations> Bodies { get; }
    internal IReadOnlyList<TimberbornInventoryDeclaration> Get(Guid id) => _byId.TryGetValue(id, out var declarations) ? declarations :
        throw new ArgumentException("Captured body has no native declaration evidence.");
    internal void RequireOwners(IEnumerable<Guid> ids)
    {
        if (!ids.OrderBy(id => id).SequenceEqual(Bodies.Select(body => body.EntityId)))
            throw new ArgumentException("Declaration evidence must cover every captured owner exactly once.");
    }
    internal void RequireSupportedMaterialBodies(IReadOnlyList<TimberbornInitialMaterialBody> bodies)
    {
        // Native captures already have canonical order. Keep accepting independent
        // unordered inputs, but only sort and look them up if the order differs.
        bool aligned = bodies.Count == Bodies.Count;
        for (int i = 0; aligned && i < bodies.Count; i++)
            aligned = bodies[i].EntityId == Bodies[i].EntityId;
        if (!aligned) RequireOwners(bodies.Select(body => body.EntityId));
        for (int i = 0; i < bodies.Count; i++)
        {
            var body = bodies[i];
            var declarations = aligned ? Bodies[i].Declarations : Get(body.EntityId);
            RequireMaterialSupport(body.Shape, declarations);
            // Both constructors enforce unique roles and sort by role. Only a
            // dormant natural stack can be declared without physical inventory.
            var stock = body.Inventories;
            if (stock.Count == 0 && declarations.Count == 1 &&
                declarations[0].Role == TimberbornNativeInventoryRole.GoodStack) continue;
            if (declarations.Count > stock.Count)
                throw new ArgumentException("Declared physical inventory was omitted from native material facts.");
            for (int j = 0; j < stock.Count; j++)
                if (j >= declarations.Count || stock[j].Declaration != declarations[j])
                    throw new ArgumentException("Physical inventory has no exact declared native role.");
        }
    }
    internal static TimberbornInitialCompositionGap? MaterialSupportGap(TimberbornInitialBodyShape shape,
        IReadOnlyList<TimberbornInventoryDeclaration> declarations)
    {
        if (shape == TimberbornInitialBodyShape.RecoveredGoodStack)
            return declarations.Count == 1 && declarations[0].Role == TimberbornNativeInventoryRole.RecoveredGoodStack
                ? null : TimberbornInitialCompositionGap.UnsupportedInventoryRole;
        if (declarations.Count == 0) return null;
        if ((shape is TimberbornInitialBodyShape.Structure or TimberbornInitialBodyShape.Stockpile) &&
            declarations.All(declaration => declaration.IsBuildingInventory)) return null;
        // Existing single natural harvest-stack representation; this does not create a new effect route.
        if ((shape is TimberbornInitialBodyShape.Tree or TimberbornInitialBodyShape.Crop or TimberbornInitialBodyShape.Vegetation ||
                TimberbornPassiveMaterialPolicy.IsPassiveShape(shape)) &&
            declarations.Count == 1 && declarations[0].Role == TimberbornNativeInventoryRole.GoodStack) return null;
        return declarations.Count > 1 ? TimberbornInitialCompositionGap.MultipleInventoryRoles :
            TimberbornInitialCompositionGap.UnsupportedInventoryRole;
    }

    internal static void RequireMaterialSupport(TimberbornInitialBodyShape shape,
        IReadOnlyList<TimberbornInventoryDeclaration> declarations)
    {
        if (MaterialSupportGap(shape, declarations) is { } gap)
            throw new NotSupportedException($"Declared inventory composition has no supported material route: {gap}.");
    }

    internal bool SameReadings(TimberbornInventoryDeclarationCapture other) => Bodies.Count == other.Bodies.Count &&
        Bodies.Zip(other.Bodies, (a, b) => a.EntityId == b.EntityId && a.Declarations.SequenceEqual(b.Declarations)).All(equal => equal);
}
