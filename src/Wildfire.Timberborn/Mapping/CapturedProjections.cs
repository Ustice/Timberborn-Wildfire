using Projection = Wildfire.Timberborn.Mapping.TimberbornMaterialProjection;

namespace Wildfire.Timberborn.Mapping;

// Only the compiler owns its finished array. Independent callers keep
// their inputs, so order a private copy before retaining those rows.
internal sealed class CapturedProjections : IReadOnlyList<Projection>
{
    private readonly Projection[] _rows;

    private CapturedProjections(Projection[] owned) => _rows = owned;

    private static CapturedProjections InOwnerOrder(Projection[] owned)
    {
        for (int i = 1; i < owned.Length; i++)
            if (owned[i - 1].EntityId.CompareTo(owned[i].EntityId) >= 0)
                throw new ArgumentException("Expected unique projections in owner order.");
        return new(owned);
    }

    internal static CapturedProjections Compile(TimberbornOwnedRestoreObservation observation,
        HashSet<Guid> detached, out HashSet<Guid> harvested)
    {
        // Restore observations require paired states and bodies in canonical ID order.
        harvested = new();
        var projections = new Projection[observation.RetainedBodies.Count - detached.Count];
        var states = observation.StateSpan;
        int next = 0;
        for (int i = 0; i < states.Length; i++)
        {
            var state = states[i];
            bool remnant = state.IsTreeRemnant;
            if (remnant && detached.Contains(state.EntityId)) continue;
            var body = observation.RetainedBodies[i];
            bool stock = remnant && state.SupportsHarvestedTreeStock && body.HasCapturedStock();
            if (stock) harvested.Add(state.EntityId);
            projections[next++] = body.MaterialFor(stock);
        }
        // Omitting detached trees preserves the verified body order. Both
        // compilers keep the body's ID, including for harvested stock.
#if WILDFIRE_VERIFY_PROJECTION
        return InOwnerOrder(projections);
#else
        return new(projections);
#endif
    }

    internal static CapturedProjections Capture(IReadOnlyList<Projection> projections) =>
        projections as CapturedProjections ?? InOwnerOrder(NativeFieldOrder.ByIdentity(projections, static row => row.EntityId));

    // A partial refresh has already checked identity and footprint.
    // Keep the previous observation intact for sibling plans.
    internal CapturedProjections Replace(Projection[] replacements)
    {
        if (replacements.Length == 0) return this;
        var rows = (Projection[])_rows.Clone();
        foreach (var row in replacements)
        {
            int index = NativeFieldOrder.IndexOf(_rows, row.EntityId, static p => p.EntityId);
            if (index < 0) throw new InvalidOperationException("Missing active material projection.");
            rows[index] = row;
        }
        return new(rows);
    }

    internal ReadOnlySpan<Projection> Rows => _rows;
    public int Count => _rows.Length;
    public Projection this[int index] => _rows[index];
    public IEnumerator<Projection> GetEnumerator() => ((IEnumerable<Projection>)_rows).GetEnumerator();
    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => _rows.GetEnumerator();
}
