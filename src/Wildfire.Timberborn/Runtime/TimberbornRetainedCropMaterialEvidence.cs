using Timberborn.Cutting;
using Timberborn.EntitySystem;
using Timberborn.Fields;
using Timberborn.Yielding;

namespace Wildfire.Timberborn.Runtime;

/// <summary>Native Crop death disables harvest while its physical body remains. Never grants fresh material.</summary>
internal static class TimberbornRetainedCropMaterialEvidence
{
    private static readonly Type DeathRemoverSpec = typeof(Cuttable).Assembly.GetType(
        "Timberborn.Cutting.DeadCuttableYieldRemoverSpec", throwOnError: true)!;
    private static readonly Type DeathRemover = typeof(Cuttable).Assembly.GetType(
        "Timberborn.Cutting.DeadCuttableYieldRemover", throwOnError: true)!;

    internal static bool Observe(EntityComponent entity, TimberbornInitialMaterialBody body)
    {
        if (body.Shape != TimberbornInitialBodyShape.Crop || !body.BodyProfile.Known ||
            !entity.TryGetComponent<Crop>(out var crop) ||
            !entity.TryGetComponent<Cuttable>(out var cuttable) || !cuttable.RemoveOnCut)
            return false;
        if (entity.AllComponents.Any(component => DeathRemoverSpec.IsInstanceOfType(component) || DeathRemover.IsInstanceOfType(component)))
            return false;
        var yielder = cuttable.Yielder;
        if (yielder is null || !ReferenceEquals(crop.Yielder, yielder) ||
            !ReferenceEquals(cuttable.YielderSpec, yielder.YielderSpec) ||
            !ReferenceEquals(crop.GetComponent<EntityComponent>(), entity) ||
            !ReferenceEquals(cuttable.GetComponent<EntityComponent>(), entity) ||
            !ReferenceEquals(yielder.GetComponent<EntityComponent>(), entity))
            return false;
        var named = entity.GetComponentsAllocating<Yielder>().Where(value => value.ComponentName == yielder.ComponentName).ToArray();
        if (named.Length != 1 || !ReferenceEquals(named[0], yielder) || body.Yields.Count != 1) return false;
        var captured = body.Yields[0];
        return captured.Role == TimberbornCapturedYieldRole.Cuttable && captured.RemoveOnCut &&
            captured.ComponentName == yielder.ComponentName &&
            captured.DeclaredGoodId == yielder.YielderSpec.Yield.Id &&
            captured.DeclaredAmount == yielder.YielderSpec.Yield.Amount;
    }
}
