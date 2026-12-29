using System.Collections;
using System.Collections.ObjectModel;
using Wildfire.Core;

namespace Wildfire.Timberborn.Mapping;

internal static class TimberbornMaterialResolver
{
    // Owner indexes depend on a published page staying immutable.
    // ReadOnlyCollection normally exposes its backing array via SyncRoot.
    private sealed class Contributors : ReadOnlyCollection<TimberbornMaterialContributor>, ICollection
    {
        internal Contributors(TimberbornMaterialContributor[] rows) : base(rows) { }
        object ICollection.SyncRoot => this;
    }

    internal static TimberbornResolvedMaterialCell Resolve(int cellIndex, FireSimBaselineDefinition baseline,
        IEnumerable<TimberbornMaterialContributor> contributors)
    {
        var retained = contributors.ToArray();
        // A tree or crop standing alone has no priority contest and no stock to
        // compose. Keep the contributor so later changes can still reveal overlaps.
        if (retained.Length == 1 && retained[0].Parts.Count == 1 &&
            retained[0].Parts[0] is { IsStorage: false, IsRecoveredPile: false } part)
        {
            var result = new TimberbornResolvedMaterialCell(cellIndex, retained[0].Owner,
                PackedCell.Pack(part.InitialFuel, 0, part.Flammability, 0, 1, 0),
                WildfireMaterialFieldSchema.Default.Lookup(part.MaterialClass), false, new Contributors(retained));
#if WILDFIRE_VERIFY_PROJECTION
            var full = ResolveCombined(cellIndex, baseline, retained);
            if (result.Owner != full.Owner || result.PackedDefinition != full.PackedDefinition ||
                result.Profile != full.Profile || result.HasSameEntityStorageComposite != full.HasSameEntityStorageComposite)
                throw new InvalidOperationException("Single material differs from the combined projection.");
#endif
            return result;
        }
        if (retained.Length > 1)
            retained = retained.OrderBy(contributor => contributor.Owner.EntityId).ToArray();
        return ResolveCombined(cellIndex, baseline, retained);
    }

    private static TimberbornResolvedMaterialCell ResolveCombined(int cellIndex, FireSimBaselineDefinition baseline,
        TimberbornMaterialContributor[] retained)
    {
        // A pile of scrap still owns its stock, but must leave the surface exposed.
        // Hiding the pile archives any partially spent fuel instead of refilling it.
        var candidates = retained.Select(Compose)
            .Where(candidate => candidate is not { Stock: StockKind.Recovered, Fuel: 0 })
            .OrderByDescending(candidate => candidate.Priority)
            .ThenByDescending(candidate => candidate.Fuel).ThenByDescending(candidate => candidate.Flammability)
            .ThenBy(candidate => candidate.Owner.EntityId).ToArray();
        if (candidates.Length == 0)
            return new TimberbornResolvedMaterialCell(cellIndex, null, checked((ushort)baseline.PackedMaterial),
                WildfireMaterialFieldSchema.Default.Lookup(baseline.MaterialClass), false, new Contributors(retained));
        // Timberborn can drop demolition goods onto an existing path.
        var selected = candidates.Length == 2 && candidates[0].InertPath &&
            candidates[1].Stock == StockKind.Recovered
            ? candidates[1] : candidates[0];
        // Two native building footprints can overlap, e.g. a tank and an overhang.
        // Each building's stock has already been composed into its own candidate.
        // A recovered pile also has its own native target, even under a platform.
        // Reject loose goods without either kind of owner.
        if (selected.Priority >= 3 && candidates.Length > 1 &&
            candidates.Any(candidate => candidate.Stock == StockKind.Loose))
        {
            var parts = string.Join(", ", retained.Select(c => string.Join("+", c.Parts.Select(p => p.Key))));
            throw new InvalidOperationException($"Cell {cellIndex} would mix structure and stored fuel from different native owners ({parts}).");
        }
        return new TimberbornResolvedMaterialCell(cellIndex, selected.Owner,
            PackedCell.Pack(selected.Fuel, 0, selected.Flammability, 0, 1, 0),
            WildfireMaterialFieldSchema.Default.Lookup(selected.MaterialClass), selected.Stock == StockKind.Building, new Contributors(retained));
    }

    private static Candidate Compose(TimberbornMaterialContributor contributor)
    {
        var ordered = contributor.Parts.OrderByDescending(part => part.Priority).ThenByDescending(part => part.InitialFuel)
            .ThenByDescending(part => part.Flammability).ThenBy(part => part.Key, StringComparer.Ordinal).ToArray();
        var main = ordered[0];
        var storage = ordered.Where(part => part.IsStorage).ToArray();
        var stock = ordered.Any(part => part.IsRecoveredPile) ? StockKind.Recovered
            : storage.Length == 0 ? StockKind.None
            : main.Priority >= 3 ? StockKind.Building
            : StockKind.Loose;
        bool composite = stock == StockKind.Building;
        // Preserve current INITIAL scalar structure+storage semantics only for the same native entity.
        // This does not divide already-burnt fuel by inventory good or permit a live stock/profile refill.
        int fuel = composite ? Math.Min(15, main.InitialFuel + storage.Sum(part => (int)part.InitialFuel)) : main.InitialFuel;
        int flammability = composite ? Math.Max(main.Flammability, storage.Max(part => part.Flammability)) : main.Flammability;
        // A free flag has no body fuel. If only identified, clean goods can
        // burn, use their smoke profile while preserving ownership and cost.
        var material = composite && main.MaterialClass == WildfireMaterialClass.Unknown &&
            main.InitialFuel == 0 && fuel > 0 && storage.All(part => !part.ContaminatedStock)
            ? WildfireMaterialClass.Storage
            : main.MaterialClass;
        return new Candidate(contributor.Owner, main.Priority, fuel, flammability, material, stock,
            main.IsInertPath && ordered.Length == 1);
    }

    private enum StockKind { None, Building, Recovered, Loose }

    private sealed record Candidate(TimberbornMaterialOwner Owner, int Priority, int Fuel, int Flammability,
        WildfireMaterialClass MaterialClass, StockKind Stock, bool InertPath);
}
