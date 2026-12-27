using System.Text.Json;
using Wildfire.Core;
using Wildfire.Timberborn.Mapping;
using Wildfire.Timberborn.Persistence;
using Wildfire.Timberborn.Runtime;

internal static class SavedRuntime
{
    // This check also builds against older player DLLs that predate brush.
    private static readonly TimberbornInitialBodyShape? Brush =
        Enum.TryParse<TimberbornInitialBodyShape>("Brush", out var shape) ? shape : null;

    // A legacy load may start at zero. A fresh save must explicitly retain
    // the partial interval that RestorePhase will resume after loading.
    public static void CheckFirePhase(JsonElement runtime)
    {
        if (!runtime.TryGetProperty("FirePhaseTicks", out var phase) || phase.ValueKind != JsonValueKind.Number ||
            !phase.TryGetInt32(out int ticks) || ticks < 0 || ticks >= TimberbornFireCadence.Default.Interval.Ticks)
            throw new InvalidDataException("Expected a saved partial fire interval.");
    }

    public static int CheckProfiles(TimberbornOwnedConsequenceSnapshot? history, TimberbornBurnableCatalog catalog)
    {
        if (history?.NativeDefinitions is not { } definitions) throw new InvalidDataException();
        int checkedBodies = 0;
        for (int i = 0; i < history.Owners.Count; i++)
        {
            if (history.Owners[i].Retention != OwnedBodyRetention.RetainedBody) continue;
            // Legacy definitions omit retired owners, just as in native restore.
            var body = definitions.Definitions[definitions.HasInventoryDeclarations ? i : checkedBodies];
            CheckProfile(body, catalog);
            checkedBodies++;
        }
        return checkedBodies;
    }

    public static void CheckProfile(OwnedNativeDefinitionWitness body, TimberbornBurnableCatalog catalog)
    {
        // Brush is defined by the packaged adapter. The same template in an
        // older save can still be an inert obstacle until native migration.
        var expected = body.Shape == Brush
            ? BrushProfile(body) : catalog.Lookup(body.SpecId);
        if (expected != body.BodyProfile) throw new InvalidDataException();
    }

    private static TimberbornBurnableProfile BrushProfile(OwnedNativeDefinitionWitness body)
    {
        if (body.Yields.Count != 0 || body.InventoryDeclarations is not { Count: 0 })
            throw new InvalidDataException();
        var footprint = body.LocalFootprint.Select((cell, i) => new TimberbornMaterialFootprintSlot(cell, i));
        return new TimberbornInitialMaterialBody(body.EntityId, body.SpecId, body.Shape,
            footprint, [], [], body.BuildingCost).BodyProfile;
    }
}
