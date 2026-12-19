using System.Runtime.CompilerServices;
using Timberborn.BlockSystem;
using Timberborn.Characters;
using Timberborn.Cutting;
using Timberborn.EntitySystem;
using Timberborn.Gathering;
using Timberborn.GoodStackSystem;
using Timberborn.Goods;
using Timberborn.Growing;
using Timberborn.NaturalResourcesLifecycle;
using Timberborn.NaturalResourcesModelSystem;
using Timberborn.Yielding;
using UnityEngine;

namespace Wildfire.Timberborn.Visuals;

public sealed partial class TimberbornTextureTreeBurnConsequenceApi : ITimberbornLiveTreeBurnConsequenceApi, IStandingTimberLoss
{
    private readonly ITimberbornFireLogSink _logSink;
    private readonly TimberbornRuntimeBurnedTextureDeriver _textureDeriver;
    private readonly EntityRegistry _entities;
    private readonly DepletedHarvest _harvest;
    internal Action<Guid, int>? StumpShown { get; set; }

    public TimberbornTextureTreeBurnConsequenceApi(
        EntityRegistry entityRegistry,
        ITimberbornFireLogSink? logSink = null,
        TimberbornRuntimeBurnedTextureDeriver? textureDeriver = null)
        : this(entityRegistry, logSink, textureDeriver, restoreLegacyLeftovers: true, null) { }

    public static TimberbornTextureTreeBurnConsequenceApi CreateOwned(EntityRegistry entityRegistry,
        ITimberbornFireLogSink? logSink = null, TimberbornRuntimeBurnedTextureDeriver? textureDeriver = null) =>
        new(entityRegistry, logSink, textureDeriver, restoreLegacyLeftovers: false, null);

    public static TimberbornTextureTreeBurnConsequenceApi CreateForSettlement(EntityRegistry entityRegistry,
        CharacterPopulation population, ITimberbornFireLogSink? logSink = null, TimberbornRuntimeBurnedTextureDeriver? textureDeriver = null) =>
        new(entityRegistry, logSink, textureDeriver, restoreLegacyLeftovers: false, population);

    private TimberbornTextureTreeBurnConsequenceApi(EntityRegistry entityRegistry, ITimberbornFireLogSink? logSink,
        TimberbornRuntimeBurnedTextureDeriver? textureDeriver, bool restoreLegacyLeftovers, CharacterPopulation? population)
    {
        _logSink = logSink ?? NullTimberbornFireLogSink.Instance;
        _textureDeriver = textureDeriver ?? new TimberbornRuntimeBurnedTextureDeriver(_logSink);
        _entities = entityRegistry ?? throw new ArgumentNullException(nameof(entityRegistry));
        _harvest = new(_entities, population);
        if (!restoreLegacyLeftovers) return;
        // Restore visual presentation only. This scan is never an authorization cache for future actions.
        foreach (BlockObject blockObject in TimberbornEntityComponentCells.BlockObjects(_entities)
            .Where(blockObject => TimberbornEntityComponentCells.IsTreeName(blockObject.Name)))
        {
            if (TryGetTreeComponent(
                    blockObject,
                    StableTreeTargetId(blockObject),
                    blockObject.Name,
                    "Cuttable",
                    out Cuttable cuttable) &&
                IsInLeftoverState(cuttable))
            {
                int restored = ApplyBurnedTextures(blockObject, blockObject.Name);
                if (restored == 0)
                {
                    ApplyCharredTintToActive(blockObject);
                }
            }
        }
    }

    public TimberbornTreeBurnConsequenceResult ApplyConsequence(TimberbornTreeBurnConsequence consequence)
    {
        if (consequence.EntityId == Guid.Empty ||
            consequence.TargetKey.StableId != TimberbornBurnDamageIdentity.ForEntity(consequence.EntityId, NativeBurnTargetFamily.Tree))
            throw new InvalidOperationException("Native tree consequence requires an exact Guid family binding.");
        if (!TryResolveTree(consequence.EntityId, out BlockObject blockObject))
            return new TimberbornTreeBurnConsequenceResult(TimberbornTreeBurnConsequenceStatus.NotLive);
        TimberbornTreeBurnConsequenceResult result = consequence.Kind switch
        {
            TimberbornTreeBurnConsequenceKind.ReduceYield => new(TimberbornTreeBurnConsequenceStatus.Unavailable),
            TimberbornTreeBurnConsequenceKind.KillTree => ApplyKillTree(consequence, blockObject),
            TimberbornTreeBurnConsequenceKind.MarkBurnedVisual => ApplyBurnedVisual(consequence, blockObject),
            TimberbornTreeBurnConsequenceKind.MarkBurnedLeftover => ApplyBurnedLeftover(consequence, blockObject),
            _ => throw new ArgumentOutOfRangeException(
                nameof(consequence),
                consequence.Kind,
                "Unsupported tree burn consequence kind."),
        };
        if (result.Status == TimberbornTreeBurnConsequenceStatus.Applied &&
            consequence.Kind is TimberbornTreeBurnConsequenceKind.KillTree or TimberbornTreeBurnConsequenceKind.MarkBurnedLeftover)
            _harvest.Release(blockObject);
        return result;
    }

    TimberbornTreeBurnConsequenceResult IStandingTimberLoss.LoseStandingLogs(TimberbornTreeBurnConsequence request)
    {
        var loss = ApplyPositivePartialYieldLoss(request);
        if (loss.Status == TimberbornPartialYieldLossStatus.NotLive)
            return new(TimberbornTreeBurnConsequenceStatus.NotLive);
        if (loss.Status != TimberbornPartialYieldLossStatus.Applied)
            return new(TimberbornTreeBurnConsequenceStatus.Unavailable);
        _logSink.StepInfo($"wildfire_standing_timber tick={request.Tick} entity={request.EntityId:D} lost={loss.Removed}");
        return new(TimberbornTreeBurnConsequenceStatus.Applied, loss.Removed);
    }

    internal TimberbornPartialYieldLossResult ApplyPositivePartialYieldLoss(TimberbornTreeBurnConsequence consequence)
    {
        if (consequence.Kind != TimberbornTreeBurnConsequenceKind.ReduceYield || consequence.EntityId == Guid.Empty ||
            consequence.TargetKey.StableId != TimberbornBurnDamageIdentity.ForEntity(consequence.EntityId, NativeBurnTargetFamily.Tree))
            throw new InvalidOperationException("Partial tree yield loss requires an exact Guid resource action.");
        if (!TryResolveTree(consequence.EntityId, out var tree)) return new(TimberbornPartialYieldLossStatus.NotLive);
        if (consequence.YieldResourceId != "Log" || consequence.RemainingYield <= 0 ||
            !tree.TryGetComponent(out Growable growth) || !growth.IsGrown ||
            !tree.TryGetComponent(out Cuttable cuttable) || cuttable.RemoveOnCut ||
            cuttable.YielderSpec.Yield.Id != "Log" || !ReferenceEquals(cuttable.YielderSpec, cuttable.Yielder.YielderSpec) ||
            cuttable.Yielder.IsYieldRemoved)
            return new(TimberbornPartialYieldLossStatus.Unavailable);
        string name = cuttable.YielderSpec.YielderComponentName;
        var yielder = TimberbornPartialYieldLoss.SelectNamed(tree.AllComponents.OfType<Yielder>(), name);
        if (!ReferenceEquals(cuttable.Yielder, yielder))
            throw new InvalidOperationException("Native cuttable points at another named yielder.");
        return TimberbornPartialYieldLoss.Apply(yielder, name, consequence.YieldResourceId, consequence.YieldLost);
    }

    private TimberbornTreeBurnConsequenceResult ApplyKillTree(TimberbornTreeBurnConsequence consequence, BlockObject blockObject)
    {

        if (!TryGetTreeComponent(
                blockObject,
                consequence.TargetKey.StableId,
                consequence.SpecId,
                "LivingNaturalResource",
                out LivingNaturalResource livingNaturalResource))
        {
            _logSink.Warning(
                $"{TimberbornRuntimeBurnedTextureBehavior.TreeKillAlreadyTerminalToken} " +
                "reason=missing_living_natural_resource " +
                $"stable_id={TimberbornQaCommandBridge.FormatToken(consequence.TargetKey.StableId)} " +
                $"spec_id={TimberbornQaCommandBridge.FormatToken(consequence.SpecId)} " +
                $"damage_taken={consequence.DamageTaken} damage_capacity={consequence.DamageCapacity}");
            return new TimberbornTreeBurnConsequenceResult(TimberbornTreeBurnConsequenceStatus.Unavailable);
        }

        var result = ApplyNativeDeath(livingNaturalResource);
        if (!result.Applied) return result;
        _logSink.Info(
            "wildfire_timberborn_tree_killed_by_fire " +
            $"stable_id={TimberbornQaCommandBridge.FormatToken(consequence.TargetKey.StableId)} " +
            $"target={TimberbornQaCommandBridge.FormatToken(TextureLabel(consequence, blockObject))} " +
            $"damage_taken={consequence.DamageTaken} damage_capacity={consequence.DamageCapacity}");
        return new TimberbornTreeBurnConsequenceResult(TimberbornTreeBurnConsequenceStatus.Applied);
    }

    internal static TimberbornTreeBurnConsequenceResult ApplyNativeDeath(LivingNaturalResource resource)
    {
        if (resource.IsDead) return new(TimberbornTreeBurnConsequenceStatus.AlreadySatisfied);
        resource.Die(); // Native state changes before Died callbacks; exceptions must propagate unchanged.
        return new(TimberbornTreeBurnConsequenceStatus.Applied);
    }

    private TimberbornTreeBurnConsequenceResult ApplyBurnedVisual(TimberbornTreeBurnConsequence consequence, BlockObject blockObject)
    {

        string textureLabel = TextureLabel(consequence, blockObject);
        if (blockObject.TryGetComponent(out Cuttable cuttable) && IsDeadSapling(blockObject, cuttable))
            StumpShown?.Invoke(consequence.EntityId, blockObject.Coordinates.z);
        Scorched?.Invoke(consequence.EntityId, blockObject);
        int updatedMaterialCount = ApplyBurnedTextures(blockObject, textureLabel);
        // Reload may already have restored the charred materials before the first consequence retry.
        if (updatedMaterialCount == 0 && HasBurnedMaterial(blockObject))
            return new TimberbornTreeBurnConsequenceResult(TimberbornTreeBurnConsequenceStatus.AlreadySatisfied);
        if (updatedMaterialCount == 0)
        {
            throw new InvalidOperationException(
                $"Tree burned visual produced no material updates for {consequence.TargetKey.StableId} ({textureLabel}).");
        }

        _logSink.Info(
            "wildfire_timberborn_tree_burned_texture_applied " +
            $"stable_id={TimberbornQaCommandBridge.FormatToken(consequence.TargetKey.StableId)} " +
            $"target={TimberbornQaCommandBridge.FormatToken(textureLabel)} " +
            $"materials={updatedMaterialCount}");
        return new TimberbornTreeBurnConsequenceResult(TimberbornTreeBurnConsequenceStatus.Applied);
    }

    private TimberbornTreeBurnConsequenceResult ApplyBurnedLeftover(TimberbornTreeBurnConsequence consequence, BlockObject blockObject)
    {

        if (!TryGetTreeComponent(
                blockObject,
                consequence.TargetKey.StableId,
                consequence.SpecId,
                "Cuttable",
                out Cuttable cuttable))
        {
            _logSink.Warning(
                $"{TimberbornRuntimeBurnedTextureBehavior.TreeBurnedLeftoverAlreadyTerminalToken} " +
                "reason=missing_cuttable_unavailable " +
                $"stable_id={TimberbornQaCommandBridge.FormatToken(consequence.TargetKey.StableId)} " +
                $"spec_id={TimberbornQaCommandBridge.FormatToken(consequence.SpecId)} " +
                $"damage_taken={consequence.DamageTaken} damage_capacity={consequence.DamageCapacity}");
            return new TimberbornTreeBurnConsequenceResult(TimberbornTreeBurnConsequenceStatus.Unavailable);
        }

        if (IsDeadSapling(blockObject, cuttable))
            return ApplyBurnedVisual(consequence, blockObject);

        InvokeNoArgumentMethod(cuttable, "Cut");
        RequireCompoundOrigin(consequence, blockObject);
        if (TryGetTreeComponent(
                blockObject,
                consequence.TargetKey.StableId,
                consequence.SpecId,
                "GoodStack",
                out GoodStack goodStack))
        {
            foreach (GoodAmount goodAmount in goodStack.Inventory.UnreservedTakeableStock().ToArray())
            {
                RequireCompoundComponent(consequence, blockObject, goodStack);
                TimberbornInventoryMutations.Consume(goodStack.Inventory, goodAmount);
            }

            RequireCompoundComponent(consequence, blockObject, goodStack);
            InvokeNoArgumentMethod(goodStack, "DisableGoodStack");
        }
        string textureLabel = TextureLabel(consequence, blockObject);
        RequireCompoundOrigin(consequence, blockObject);
        bool modelRefreshed = TryRefreshNaturalResourceModel(blockObject, consequence, out string modelRefreshReason);
        RequireCompoundComponent(consequence, blockObject, cuttable);
        InvokeNoArgumentMethod(cuttable, "ShowLeftoverModel");
        RequireCompoundOrigin(consequence, blockObject);
        bool leftoverModelActive = IsInLeftoverState(cuttable);
        int updatedMaterialCount = modelRefreshed && leftoverModelActive
            ? ApplyBurnedTextures(blockObject, textureLabel)
            : 0;
        if (!modelRefreshed || !leftoverModelActive)
        {
            string reason = modelRefreshed
                ? "leftover_model_inactive_after_refresh"
                : modelRefreshReason;
            throw new InvalidOperationException(
                $"Tree burned leftover model did not become active for {consequence.TargetKey.StableId}: {reason}.");
        }

        if (updatedMaterialCount == 0)
        {
            RequireCompoundOrigin(consequence, blockObject);
            updatedMaterialCount = ApplyCharredTintToActive(blockObject);
            if (updatedMaterialCount == 0 && !HasBurnedMaterial(blockObject))
            {
                throw new InvalidOperationException(
                    $"Tree burned leftover visual produced no material updates for {consequence.TargetKey.StableId} ({textureLabel}).");
            }
        }

        Scorched?.Invoke(consequence.EntityId, blockObject);
        StumpShown?.Invoke(consequence.EntityId, blockObject.Coordinates.z);
        _logSink.Info(
            "wildfire_timberborn_tree_burned_leftover_applied " +
            $"stable_id={TimberbornQaCommandBridge.FormatToken(consequence.TargetKey.StableId)} " +
            $"target={TimberbornQaCommandBridge.FormatToken(textureLabel)} " +
            $"materials={updatedMaterialCount} model_refreshed=true leftover_model_active=true");
        return new TimberbornTreeBurnConsequenceResult(TimberbornTreeBurnConsequenceStatus.Applied);
    }

    private void RequireCompoundOrigin(TimberbornTreeBurnConsequence consequence, BlockObject expected)
    {
        if (!TryResolveTree(consequence.EntityId, out var current) || !ReferenceEquals(current, expected))
            throw new InvalidOperationException("Native tree origin disappeared during a compound leftover action; completion is unknown.");
    }

    private void RequireCompoundComponent<T>(TimberbornTreeBurnConsequence consequence, BlockObject owner, T expected)
        where T : class
    {
        RequireCompoundOrigin(consequence, owner);
        if (!owner.TryGetComponent(out T current) || !ReferenceEquals(current, expected))
            throw new InvalidOperationException("Native tree component changed during a compound leftover action; completion is unknown.");
    }

    private bool HasBurnedMaterial(BlockObject blockObject) =>
        blockObject.Transform.GetComponentsInChildren<Renderer>(includeInactive: false)
            .Any(_textureDeriver.Plants.IsBurned);

    private int ApplyCharredTintToActive(BlockObject blockObject) =>
        blockObject.Transform.GetComponentsInChildren<Renderer>(includeInactive: false)
            .Sum(renderer => _textureDeriver.Plants.Paint(renderer, blockObject.Name, BurnedPlantMaterials.Finish.Tint));

    private static bool IsInLeftoverState(Cuttable cuttable)
    {
        try
        {
            System.Reflection.FieldInfo? field = cuttable.GetType().GetField(
                "_leftoverModel",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (field?.GetValue(cuttable) is GameObject leftoverModel)
            {
                return leftoverModel.activeSelf;
            }
        }
        catch
        {
            // ignore reflection failures
        }

        return false;
    }

    private bool TryRefreshNaturalResourceModel(
        BlockObject blockObject,
        TimberbornTreeBurnConsequence consequence,
        out string reason)
    {
        object? naturalResourceModel = TryGetTreeComponent(
                blockObject,
                consequence.TargetKey.StableId,
                consequence.SpecId,
                "NaturalResourceModel",
                out NaturalResourceModel typedNaturalResourceModel)
            ? typedNaturalResourceModel
            : blockObject.Transform
                .GetComponentsInChildren<Component>(includeInactive: true)
                .FirstOrDefault(static component =>
                    component is not null &&
                    component.GetType().FullName == "Timberborn.NaturalResourcesModelSystem.NaturalResourceModel");
        if (naturalResourceModel is null)
        {
            reason = "natural_resource_model_missing";
            return false;
        }

        InvokeNoArgumentMethod(naturalResourceModel, "ShowCurrentModel");
        reason = "refreshed";
        return true;
    }

    private int ApplyBurnedTextures(BlockObject blockObject, string textureLabel)
    {
        return GetLiveRenderers(blockObject)
            .Sum(renderer => ApplyBurnedTextures(renderer, textureLabel));
    }

    private int ApplyBurnedTextures(Renderer renderer, string textureLabel)
    {
        try
        {
            return _textureDeriver.Plants.Paint(renderer, textureLabel, BurnedPlantMaterials.Finish.Tree);
        }
        catch (Exception exception) when (TimberbornRuntimeBurnedTextureBehavior.ShouldSkipInvalidRendererOrMaterial(exception))
        {
            _logSink.Warning(
                $"{TimberbornRuntimeBurnedTextureBehavior.TreeBurnedTextureRendererSkippedToken} " +
                $"reason=renderer_invalid target={TimberbornQaCommandBridge.FormatToken(textureLabel)} " +
                $"message={TimberbornQaCommandBridge.FormatToken(exception.Message)}");
            return 0;
        }
    }

    private Renderer[] GetLiveRenderers(BlockObject blockObject)
    {
        try
        {
            Transform transform = blockObject.Transform;
            if (transform == null)
            {
                return Array.Empty<Renderer>();
            }

            return transform
                .GetComponentsInChildren<Renderer>(includeInactive: true)
                .Where(static renderer => renderer != null)
                .ToArray();
        }
        catch (Exception exception) when (exception is MissingReferenceException or NullReferenceException)
        {
            _logSink.Warning(
                "wildfire_timberborn_tree_burned_texture_skipped " +
                "reason=target_transform_invalid " +
                $"target={TimberbornQaCommandBridge.FormatToken(blockObject != null ? blockObject.Name : "unknown")} " +
                $"message={TimberbornQaCommandBridge.FormatToken(exception.Message)}");
            return Array.Empty<Renderer>();
        }
    }

    private static string StableTreeTargetId(BlockObject blockObject) => TimberbornBurnDamageIdentity.ForEntity(
        blockObject.GetComponent<EntityComponent>().EntityId, NativeBurnTargetFamily.Tree);

    public bool IsLive(Guid entityId) => TryResolveTree(entityId, out _);

    private bool TryResolveTree(Guid entityId, out BlockObject blockObject)
    {
        blockObject = null!;
        EntityComponent? entity = _entities.GetEntity(entityId);
        if (entity is null || entity.Deleted || !entity.Initialized || !entity)
            return false;
        if (entity.EntityId != entityId)
            throw new InvalidOperationException("Native tree registry returned a different entity identity.");
        if (!entity.TryGetComponent(out blockObject) || !TimberbornEntityComponentCells.IsTreeName(blockObject.Name))
            throw new InvalidOperationException("Native tree origin no longer has its registered tree component family.");
        return true;
    }

    private static string TextureLabel(TimberbornTreeBurnConsequence consequence, BlockObject blockObject)
    {
        return string.IsNullOrWhiteSpace(consequence.SpecId)
            ? blockObject.Name
            : consequence.SpecId;
    }

    private bool TryGetTreeComponent<T>(
        BlockObject blockObject,
        string stableId,
        string specId,
        string componentName,
        out T component)
    {
        try
        {
            return blockObject.TryGetComponent(out component);
        }
        catch (Exception exception) when (TimberbornRuntimeBurnedTextureBehavior.ShouldSkipStaleTreeComponentProbe(exception))
        {
            component = default!;
            _logSink.Warning(
                $"{TimberbornRuntimeBurnedTextureBehavior.TreeComponentProbeFailedToken} " +
                $"component={TimberbornQaCommandBridge.FormatToken(componentName)} " +
                $"stable_id={TimberbornQaCommandBridge.FormatToken(stableId)} " +
                $"spec_id={TimberbornQaCommandBridge.FormatToken(specId)} " +
                $"message={TimberbornQaCommandBridge.FormatToken(exception.Message)}");
            return false;
        }
    }

    private static void InvokeNoArgumentMethod(object target, string methodName)
    {
        System.Reflection.MethodInfo method = target.GetType().GetMethod(
                methodName,
                System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.Public |
                System.Reflection.BindingFlags.NonPublic,
                binder: null,
                Type.EmptyTypes,
                modifiers: null) ??
            throw new MissingMethodException(target.GetType().FullName, methodName);

        method.Invoke(target, null);
    }

    private static InvalidOperationException MissingTreeComponent(
        TimberbornTreeBurnConsequence consequence,
        string componentName)
    {
        return new InvalidOperationException(
            $"Tree burn consequence requires {componentName} for {consequence.TargetKey.StableId} ({consequence.SpecId}).");
    }
}
