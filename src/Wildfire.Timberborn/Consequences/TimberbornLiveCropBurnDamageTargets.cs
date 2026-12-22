using Timberborn.BlockSystem;
using Timberborn.Cutting;
using Timberborn.EntitySystem;
using Timberborn.Forestry;
using Timberborn.Gathering;
using Timberborn.Yielding;
using Wildfire.Core;

namespace Wildfire.Timberborn.Consequences;

public sealed record TimberbornLiveCropBurnDamageTargets(
    TimberbornBurnDamageDescriptorCatalog DescriptorCatalog,
    IReadOnlyList<TimberbornBurnDamageDescriptor> Descriptors,
    IReadOnlyList<TimberbornBurnDamageTargetRegistration> Registrations);

public static class TimberbornLiveCropBurnDamageTargetCollector
{
    private const int OwnershipPriority = 90;

    private static readonly TimberbornResourceFuelCatalog ResourceFuelCatalog = TimberbornResourceFuelCatalog.Default;
    private static readonly TimberbornBurnableCatalog BurnableCatalog = TimberbornBurnableCatalog.Default;

    public static TimberbornLiveCropBurnDamageTargets Collect(EntityRegistry entityRegistry, FireGrid grid)
    {
        if (entityRegistry is null)
        {
            throw new ArgumentNullException(nameof(entityRegistry));
        }

        return CollectEntities(entityRegistry.Entities, grid);
    }

    internal static TimberbornLiveCropBurnDamageTargets CollectEntities(IEnumerable<EntityComponent> entities, FireGrid grid)
    {
        return CollectCandidates(grid, ReadLivePlants(entities));
    }

    public static TimberbornLiveCropBurnDamageTargets CollectCandidates(
        FireGrid grid,
        IEnumerable<TimberbornLiveCropBurnDamageCandidate> candidates)
    {
        if (candidates is null)
        {
            throw new ArgumentNullException(nameof(candidates));
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var descriptors = new List<TimberbornBurnDamageDescriptor>();
        var registrations = new List<TimberbornBurnDamageTargetRegistration>();
        foreach (var candidate in candidates)
        {
            if (BuildTarget(candidate, grid) is not { } target) continue;

            // First plant defines the catalog entry. Each plant keeps its own yield override.
            if (seen.Add(target.Descriptor.SpecId)) descriptors.Add(target.Descriptor);
            registrations.Add(target.Registration);
        }

        var uniqueDescriptors = descriptors.ToArray();
        return new TimberbornLiveCropBurnDamageTargets(
            new TimberbornBurnDamageDescriptorCatalog(uniqueDescriptors),
            uniqueDescriptors,
            registrations.ToArray());
    }

    private static IEnumerable<TimberbornLiveCropBurnDamageCandidate> ReadLivePlants(
        IEnumerable<EntityComponent> entities)
    {
        foreach (var entity in entities)
        {
            if (!entity.TryGetComponent(out BlockObject block) || !block.Positioned || block.IsPreview ||
                ReadLiveYield(entity, block.Name) is not { } yield)
            {
                continue;
            }

            yield return new TimberbornLiveCropBurnDamageCandidate(
                StableId: TimberbornBurnDamageIdentity.ForEntity(
                    block.GetComponent<EntityComponent>().EntityId, NativeBurnTargetFamily.Crop),
                SpecId: block.Name,
                ResourceId: yield.ResourceId,
                YieldAmount: yield.Amount,
                OwnedCells: block.PositionedBlocks.GetOccupiedCoordinates()
                    .Select(static p => new TimberbornCellCoordinates(p.x, p.y, p.z))
                    .ToArray(),
                YieldSource: yield.Source);
        }
    }

    private static TimberbornLiveYieldSnapshot? ReadLiveYield(EntityComponent entity, string name)
    {
        if (entity.TryGetComponent(out TreeComponent _) || TimberbornCropNames.IsTreeModel(name)) return null;
        if (entity.TryGetComponent(out Gatherable gatherable))
            return CreateYieldSnapshot(gatherable.Yielder, TimberbornLiveYieldSource.Gatherable);

        if (!TimberbornCropNames.IsCrop(name)) return null;
        if (entity.TryGetComponent(out Yielder direct))
            return CreateYieldSnapshot(direct, TimberbornLiveYieldSource.Crop);
        if (entity.TryGetComponent(out Cuttable cuttable))
            return CreateYieldSnapshot(cuttable.Yielder, TimberbornLiveYieldSource.Crop);

        return null;
    }

    private static TargetBuildResult? BuildTarget(TimberbornLiveCropBurnDamageCandidate candidate, FireGrid grid)
    {
        string resourceId = candidate.ResourceId.Trim();
        string specId = string.IsNullOrWhiteSpace(candidate.SpecId)
            ? resourceId
            : candidate.SpecId.Trim();
        bool isCrop = TimberbornCropNames.IsCrop(specId) || TimberbornCropNames.IsCrop(resourceId);
        if (resourceId.Length == 0 || TimberbornCropNames.IsTreeModel(specId) ||
            !IsAcceptedCropBurnYield(candidate.YieldSource, isCrop, resourceId))
        {
            return null;
        }

        // An explicit plant profile wins even before harvest. Unlisted plants
        // need a positive yield of a good that can itself burn.
        var burnableProfile = BurnableCatalog.Lookup(specId);
        int amount = candidate.YieldAmount;
        if (burnableProfile.Known)
        {
            if (!burnableProfile.IsBurnable) return null;
            amount = Math.Max(1, amount);
        }
        else if (amount <= 0 || ResourceFuelCatalog.Lookup(resourceId).FuelValue == 0)
        {
            return null;
        }

        var ownedCells = candidate.OwnedCells.Where(cell => cell.IsInside(grid)).Distinct().ToArray();
        if (ownedCells.Length == 0) return null;

        TimberbornBurnDamageTargetKind targetKind = isCrop
            ? TimberbornBurnDamageTargetKind.Crop
            : TimberbornBurnDamageTargetKind.Resource;
        TimberbornBurnDamageDescriptor descriptor = new(
            specId,
            targetKind,
            TimberbornBurnMaterialKind.Organic,
            resourceYields: new[] { new TimberbornBurnDamageResourceStack(resourceId, amount) },
            burnableProfile: burnableProfile.Known ? burnableProfile : null);
        TimberbornBurnDamageTargetRegistration registration = new(
            new TimberbornBurnDamageTargetKey(candidate.StableId),
            specId,
            ownedCells,
            OwnershipPriority,
            descriptor);

        return new TargetBuildResult(descriptor, registration);
    }

    private static string SelectResourceId(Yielder yielder)
    {
        string liveResourceId = yielder.Yield.GoodId;
        if (!string.IsNullOrWhiteSpace(liveResourceId))
        {
            return liveResourceId;
        }

        return yielder.YielderSpec?.Yield?.Id ?? "";
    }

    private static int SelectYieldAmount(Yielder yielder)
    {
        int liveAmount = yielder.Yield.Amount;
        if (liveAmount > 0)
        {
            return liveAmount;
        }

        return Math.Max(0, yielder.YielderSpec?.Yield?.Amount ?? 0);
    }

    private static TimberbornLiveYieldSnapshot CreateYieldSnapshot(
        Yielder yielder,
        TimberbornLiveYieldSource source)
    {
        return new TimberbornLiveYieldSnapshot(SelectResourceId(yielder), SelectYieldAmount(yielder), source);
    }

    private static bool IsAcceptedCropBurnYield(
        TimberbornLiveYieldSource source,
        bool isCrop,
        string resourceId) => source switch
    {
        TimberbornLiveYieldSource.Crop or TimberbornLiveYieldSource.Cuttable => isCrop,
        TimberbornLiveYieldSource.Gatherable => !TimberbornCropBurnTargetClassifier.IsTreeOrWoodResource(resourceId),
        _ => isCrop || TimberbornCropBurnTargetClassifier.IsKnownHarvestableResource(resourceId),
    };

    private readonly record struct TargetBuildResult(
        TimberbornBurnDamageDescriptor Descriptor,
        TimberbornBurnDamageTargetRegistration Registration);

    private readonly record struct TimberbornLiveYieldSnapshot(
        string ResourceId,
        int Amount,
        TimberbornLiveYieldSource Source);
}

public enum TimberbornLiveYieldSource
{
    CropOrHarvestable = 0,
    Crop = 1,
    Gatherable = 2,
    Cuttable = 3,
}

public readonly record struct TimberbornLiveCropBurnDamageCandidate(
    string StableId,
    string SpecId,
    string ResourceId,
    int YieldAmount,
    IReadOnlyList<TimberbornCellCoordinates> OwnedCells,
    TimberbornLiveYieldSource YieldSource = TimberbornLiveYieldSource.CropOrHarvestable);

public static class TimberbornCropBurnTargetClassifier
{
    public static TimberbornCropBurnTargetRegistrationSummary SummarizeRegisteredTargets(
        IEnumerable<TimberbornBurnDamageTargetState> states)
    {
        TimberbornBurnDamageTargetState[] cropTargets = states
            .Where(IsCropOrHarvestable)
            .ToArray();

        return new TimberbornCropBurnTargetRegistrationSummary(
            cropTargets.Length,
            cropTargets
                .SelectMany(static state => state.OwnedCellIndices)
                .Distinct()
                .Count());
    }

    public static bool IsCropOrHarvestable(TimberbornBurnDamageTargetState state)
    {
        return state.TargetKind == TimberbornBurnDamageTargetKind.Crop ||
            (state.TargetKind == TimberbornBurnDamageTargetKind.Resource &&
                state.MaterialKind == TimberbornBurnMaterialKind.Organic &&
                state.AccountedResourceIds.All(resourceId => !IsTreeOrWoodResource(resourceId)));
    }

    internal static bool IsKnownHarvestableResource(string resourceId)
    {
        return resourceId.Equals("Berries", StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsTreeOrWoodResource(string resourceId)
    {
        return resourceId.Equals("Log", StringComparison.OrdinalIgnoreCase);
    }
}

public readonly record struct TimberbornCropBurnTargetRegistrationSummary(
    int TargetCount,
    int OwnedCellCount);
