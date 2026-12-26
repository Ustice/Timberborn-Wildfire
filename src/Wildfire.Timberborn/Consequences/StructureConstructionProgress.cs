using System.Reflection;
using Timberborn.ConstructionSites;
using Timberborn.Goods;

namespace Wildfire.Timberborn.Consequences;

internal sealed class StructureConstructionProgress
{
    private readonly ITimberbornFireLogSink _logSink;

    internal StructureConstructionProgress(ITimberbornFireLogSink logSink)
    {
        _logSink = logSink;
    }

    internal int SynchronizeConstructionMaterials(
        ConstructionSite? constructionSite,
        TimberbornStructureBurnDamageTarget target,
        float remainingConstructionFraction)
    {
        if (constructionSite?.Inventory is null || target.ConstructionResources.Count == 0)
        {
            return 0;
        }

        return target.ConstructionResources
            .GroupBy(static resource => resource.ResourceId, StringComparer.Ordinal)
            .Select(static group => new TimberbornBurnDamageResourceStack(
                group.Key,
                group.Sum(static resource => resource.Amount)))
            .Select(resource => SynchronizeConstructionMaterial(
                constructionSite,
                target,
                resource.ResourceId,
                CalculateRequiredConstructionMaterialAmount(resource.Amount, remainingConstructionFraction)))
            .Sum();
    }

    private int SynchronizeConstructionMaterial(
        ConstructionSite constructionSite,
        TimberbornStructureBurnDamageTarget target,
        string resourceId,
        int requiredAmount)
    {
        int amount = Math.Max(0, constructionSite.Inventory.AmountInStock(resourceId));
        int delta = amount - requiredAmount;
        if (delta == 0)
        {
            return 0;
        }

        if (delta > 0)
        {
            TimberbornInventoryMutations.Consume(constructionSite.Inventory, new GoodAmount(resourceId, delta));
        }
        else
        {
            TimberbornInventoryMutations.RestoreExisting(constructionSite.Inventory, new GoodAmount(resourceId, -delta));
        }

        _logSink.Info(
            "wildfire_timberborn_structure_construction_material_burned " +
            $"stable_id={TimberbornLog.FormatToken(target.StableId)} " +
            $"target={TimberbornLog.FormatToken(target.SpecId)} " +
            $"resource={TimberbornLog.FormatToken(resourceId)} " +
            $"amount={Math.Max(0, delta)} " +
            $"remaining={requiredAmount}");
        return Math.Max(0, delta);
    }

    internal static int TotalConstructionMaterialStock(
        ConstructionSite? constructionSite,
        TimberbornStructureBurnDamageTarget target)
    {
        if (constructionSite?.Inventory is null || target.ConstructionResources.Count == 0)
        {
            return 0;
        }

        return target.ConstructionResources
            .Select(static resource => resource.ResourceId)
            .Distinct(StringComparer.Ordinal)
            .Sum(resourceId => Math.Max(0, constructionSite.Inventory.AmountInStock(resourceId)));
    }

    internal static bool TrySetConstructionProgress(ConstructionSite? constructionSite, float remainingConstructionFraction)
    {
        if (constructionSite is null)
        {
            return false;
        }

        try
        {
            object? buildTimeCalculator = constructionSite.GetType()
                .GetField(
                    "_constructionSiteBuildTimeCalculator",
                    BindingFlags.Instance | BindingFlags.NonPublic)
                ?.GetValue(constructionSite);
            MethodInfo? getConstructionTimeMethod = buildTimeCalculator
                ?.GetType()
                .GetMethod(
                    "GetConstructionTimeInHours",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                    binder: null,
                    new[] { typeof(ConstructionSite) },
                    modifiers: null);
            if (getConstructionTimeMethod is null)
            {
                throw new InvalidOperationException("ConstructionSite build-time calculator API is unavailable.");
            }

            float constructionTimeInHours = Convert.ToSingle(getConstructionTimeMethod.Invoke(
                buildTimeCalculator,
                new object[] { constructionSite }));
            MethodInfo? method = constructionSite.GetType().GetMethod(
                "SetBuildTimeProgress",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                binder: null,
                new[] { typeof(float) },
                modifiers: null);
            if (method is null)
            {
                throw new InvalidOperationException("ConstructionSite.SetBuildTimeProgress API is unavailable.");
            }

            float buildTimeProgressInHours = Math.Clamp(
                constructionTimeInHours * remainingConstructionFraction,
                0f,
                constructionTimeInHours);
            method.Invoke(constructionSite, new object[] { buildTimeProgressInHours });
            return true;
        }
        catch (Exception exception) when (exception is not InvalidOperationException)
        {
            throw new InvalidOperationException("ConstructionSite progress reset failed.", exception);
        }
    }

    internal static int CalculateRequiredConstructionMaterialAmount(int originalAmount, float remainingConstructionFraction)
    {
        if (originalAmount <= 0)
        {
            return 0;
        }

        return (int)Math.Ceiling(originalAmount * Math.Clamp(remainingConstructionFraction, 0f, 1f));
    }
}
