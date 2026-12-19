using Timberborn.BlockSystem;
using Timberborn.Cutting;
using Timberborn.Growing;
using Timberborn.NaturalResourcesLifecycle;

namespace Wildfire.Timberborn.Visuals;

public sealed class TimberbornOwnedPresentationApi : ITimberbornOwnedPresentationApi
{
    private readonly TimberbornTextureTreeBurnConsequenceApi _trees;
    private readonly TimberbornTextureCropBurnConsequenceApi _crops;
    public TimberbornOwnedPresentationApi(TimberbornTextureTreeBurnConsequenceApi trees, TimberbornTextureCropBurnConsequenceApi crops)
    { _trees = trees ?? throw new ArgumentNullException(nameof(trees)); _crops = crops ?? throw new ArgumentNullException(nameof(crops)); }
    internal void ObserveStumps(Action<Guid, int> observer) => _trees.StumpShown = observer;
    internal void ObserveScorch(Action<Guid, BlockObject> observer)
    {
        _trees.Scorched = observer;
        _crops.Scorched = observer;
    }

    public OwnedPresentationResult Rehydrate(Guid id, NativeBurnTargetFamily family, OwnedCharredPresentation desired)
    {
        if (id == Guid.Empty || desired is not (OwnedCharredPresentation.BurnedBody or OwnedCharredPresentation.BurnedLeftover))
            throw new ArgumentException("Invalid owned presentation request.");
        return family switch
        {
            NativeBurnTargetFamily.Tree => _trees.RehydrateOwnedPresentation(id, desired),
            NativeBurnTargetFamily.Crop => _crops.RehydrateOwnedPresentation(id, desired),
            _ => throw new ArgumentException("Only natural owners have charred presentation."),
        };
    }
}

public sealed partial class TimberbornTextureTreeBurnConsequenceApi
{
    internal Action<Guid, BlockObject>? Scorched { get; set; }

    // Timberborn reloads a dead sapling with its cutting yield still disabled.
    // Keep that model and apply char without calling Cut or moving any goods.
    private static bool IsDeadSapling(BlockObject tree, Cuttable cuttable) =>
        tree.TryGetComponent(out LivingNaturalResource living) && living.IsDead &&
        tree.TryGetComponent(out Growable growth) && !growth.IsGrown &&
        cuttable.Yielder is { Enabled: false, IsYieldRemoved: false };

    internal OwnedPresentationResult RehydrateOwnedPresentation(Guid id, OwnedCharredPresentation desired)
    {
        if (!TryResolveTree(id, out var tree)) return OwnedPresentationResult.NotLive;
        if (desired == OwnedCharredPresentation.BurnedLeftover && !CanRestoreRemnant(tree))
            return OwnedPresentationResult.Unavailable;
        if (tree.TryGetComponent(out Cuttable cuttable) &&
            (IsDeadSapling(tree, cuttable) || IsInLeftoverState(cuttable)))
            StumpShown?.Invoke(id, tree.Coordinates.z);
        Scorched?.Invoke(id, tree);
        if (HasBurnedMaterial(tree)) return OwnedPresentationResult.AlreadySatisfied;
        int changed = ApplyBurnedTextures(tree, tree.Name);
        if (changed == 0) changed = ApplyCharredTintToActive(tree);
        return changed > 0 ? OwnedPresentationResult.Applied : OwnedPresentationResult.Unavailable;
    }

    private bool CanRestoreRemnant(BlockObject tree)
    {
        if (!tree.TryGetComponent(out Cuttable cuttable)) return false;
        if (IsInLeftoverState(cuttable)) return true;
        if (IsDeadSapling(tree, cuttable))
        {
            _logSink.Info($"wildfire_tree_restoring_burned_sapling tree={tree.Name}");
            return true;
        }
        _logSink.Warning($"wildfire_tree_missing_leftover tree={tree.Name} enabled={cuttable.Yielder?.Enabled} removed={cuttable.Yielder?.IsYieldRemoved}");
        return false;
    }
}

public sealed partial class TimberbornTextureCropBurnConsequenceApi
{
    internal Action<Guid, BlockObject>? Scorched { get; set; }

    internal OwnedPresentationResult RehydrateOwnedPresentation(Guid id, OwnedCharredPresentation desired)
    {
        if (!TryResolveCrop(id, out var crop)) return OwnedPresentationResult.NotLive;
        var result = BurnVisual(crop); // Materials only: never BurnWhole, RemoveYield, Die, or Delete.
        return result.Status switch
        {
            TimberbornCropBurnConsequenceStatus.Applied => OwnedPresentationResult.Applied,
            TimberbornCropBurnConsequenceStatus.AlreadySatisfied => OwnedPresentationResult.AlreadySatisfied,
            _ => OwnedPresentationResult.Unavailable,
        };
    }
}
