namespace Wildfire.Timberborn.Mapping;

/// <summary>Original or current native declaration evidence, including an explicit empty set for an owner.</summary>
public sealed class TimberbornBodyInventoryDeclarations
{
    public TimberbornBodyInventoryDeclarations(Guid entityId, IEnumerable<TimberbornInventoryDeclaration> declarations)
    {
        if (entityId == Guid.Empty) throw new ArgumentException("Native declaration evidence requires an owner.", nameof(entityId));
        var copied = declarations?.ToArray() ?? throw new ArgumentNullException(nameof(declarations));
        // There is at most one declaration per native role. Check the small
        // set on its private copy before publishing it in canonical order.
        for (int i = 0; i < copied.Length; i++)
        {
            var item = copied[i] ?? throw new ArgumentException("Native inventory declaration is missing.");
            for (int j = 0; j < i; j++)
                if (item.Role == copied[j].Role || item.ComponentName == copied[j].ComponentName)
                    throw new ArgumentException("Native declaration roles and component names must be unique.");
        }
        if (copied.Length > 1) Array.Sort(copied, static (a, b) => ((int)a.Role).CompareTo((int)b.Role));
        EntityId = entityId;
        Declarations = new PublishedRows<TimberbornInventoryDeclaration>(copied);
    }
    public Guid EntityId { get; }
    public IReadOnlyList<TimberbornInventoryDeclaration> Declarations { get; }
}

/// <summary>Copied evidence only; this allocates no native, material or inventory ownership.</summary>
public sealed class TimberbornInventoryDeclarationCapture
{
    public TimberbornInventoryDeclarationCapture(IEnumerable<TimberbornBodyInventoryDeclarations> bodies)
        : this(NativeFieldOrder.ByIdentity(bodies, static body => body.EntityId)) { }

    internal static TimberbornInventoryDeclarationCapture FromOrdered<T>(T[] rows,
        Converter<T, TimberbornBodyInventoryDeclarations> read) => new(Array.ConvertAll(rows, read));

    private TimberbornInventoryDeclarationCapture(TimberbornBodyInventoryDeclarations[] copied)
    {
        for (int i = 1; i < copied.Length; i++)
            if (copied[i - 1].EntityId.CompareTo(copied[i].EntityId) >= 0)
                throw new ArgumentException("Expected unique inventory declaration owners in Guid order.");
        _bodies = new(copied);
    }
    private readonly PublishedRows<TimberbornBodyInventoryDeclarations> _bodies;
    internal ReadOnlySpan<TimberbornBodyInventoryDeclarations> Rows => _bodies.Rows;
    public IReadOnlyList<TimberbornBodyInventoryDeclarations> Bodies => _bodies;
    internal IReadOnlyList<TimberbornInventoryDeclaration> Get(Guid id) =>
        NativeFieldOrder.Find(Bodies, id, static body => body.EntityId)?.Declarations ??
        throw new ArgumentException("Captured body has no native declaration evidence.");
    // Return true when the caller can index directly into the verified declarations.
    // Independent captures can still supply their own ordering.
    internal bool RequireOwners(IReadOnlyList<TimberbornInitialMaterialBody> bodies)
    {
        var rows = Rows;
        if (bodies.Count != rows.Length)
            throw new ArgumentException("Declaration evidence must cover every captured owner exactly once.");
        for (int i = 0; i < bodies.Count; i++)
        {
            if (bodies[i].EntityId == rows[i].EntityId) continue;
            if (!bodies.Select(body => body.EntityId).OrderBy(id => id).SequenceEqual(Bodies.Select(body => body.EntityId)))
                throw new ArgumentException("Declaration evidence must cover every captured owner exactly once.");
            return false;
        }
        return true;
    }

    internal void RequireSupportedMaterialBodies(IReadOnlyList<TimberbornInitialMaterialBody> bodies)
    {
        bool aligned = RequireOwners(bodies);
        var rows = Rows;
        for (int i = 0; i < bodies.Count; i++)
        {
            var body = bodies[i];
            var declarations = aligned ? rows[i].Declarations : Get(body.EntityId);
            RequireSupportedMaterialBody(body, declarations);
        }
    }

    internal static void RequireSupportedMaterialBody(TimberbornInitialMaterialBody body,
        IReadOnlyList<TimberbornInventoryDeclaration> declarations)
    {
        RequireMaterialSupport(body.Shape, declarations);
        // Both constructors enforce unique roles and sort by role. Only a
        // dormant natural stack can be declared without physical inventory.
        var stock = body.Inventories;
        if (stock.Count == 0 && declarations.Count == 1 &&
            declarations[0].Role == TimberbornNativeInventoryRole.GoodStack) return;
        if (declarations.Count > stock.Count)
            throw new ArgumentException("Declared physical inventory was omitted from native material facts.");
        for (int j = 0; j < stock.Count; j++)
            if (j >= declarations.Count || stock[j].Declaration != declarations[j])
                throw new ArgumentException("Physical inventory has no exact declared native role.");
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

    internal bool SameReadings(TimberbornInventoryDeclarationCapture other) => ReferenceEquals(this, other) ||
        Bodies.Count == other.Bodies.Count &&
        Bodies.Zip(other.Bodies, (a, b) => a.EntityId == b.EntityId && a.Declarations.SequenceEqual(b.Declarations)).All(equal => equal);
}
