using Timberborn.EntitySystem;
using Wildfire.Timberborn.Compatibility;
using static Wildfire.Timberborn.Compatibility.NativeAssemblyProfile;

namespace Wildfire.Timberborn.Runtime;

public sealed partial class TimberbornInitialWorldProjectionProvider
{
    private int _checkedTogether;
    private long _plantDuration;

    private enum PlantMatch : byte { None, Plant, StandingTree }

    private sealed record PlantChecks(bool[] Managed, PlantMatch[] Live)
    {
        internal PlantMatch Accepted(int index) => Managed[index] ? Live[index] : PlantMatch.None;
    }

    private static readonly Lazy<bool> CanCheckPlants = new(() =>
    {
        try
        {
            var directory = Path.GetDirectoryName(typeof(EntityRegistry).Assembly.Location);
            return !string.IsNullOrEmpty(directory) &&
                Identify(directory!, Common, EntitySystem, BaseComponentSystem, Gathering, Cutting,
                    Goods, GoodStackSystem, InventorySystem, Yielding, BlockSystem, PlacementValues) == NativeBuild.Steam1129;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException
            or System.Security.Cryptography.CryptographicException)
        {
            return false;
        }
    });

    private static PlantBindings? StandingPlant(BodyCheck check) =>
        check.Identity.Ordinary && !check.Facts.Body.IsHarvestedTree &&
        check.Facts.Plant is { Template: not null } plant ? plant : null;

    private PlantChecks? CheckPlantBindings(NativeProjection projection, PlantReadToken pairing, int? retainedPrefix = null)
    {
#if WILDFIRE_STREAM_PLANTS
        return null;
#else
        int size = projection.Bodies.Length;
        int count = retainedPrefix ?? size;
        if (size < 4096 || count < size / 2 || !CanCheckPlants.Value) return null;
        // Both readers stop before the first changed entity. The array is
        // indexed by the prior Guid order, including holes in that order.
        var result = new PlantChecks(new bool[size], new PlantMatch[size]);
        int ReadRange(int start, int end)
        {
            int inspected = 0;
            for (int i = start; i < end; i++)
            {
                int index = projection.ReadOrder[i];
                var check = projection.Bodies[index];
                if (StandingPlant(check) is not { } plant) continue;
                result.Managed[index] = ManagedPlantMatches(check, plant) && ManagedLinksMatch(check, plant) &&
                    ManagedPlacementMatches(check);
                inspected++;
            }
            return inspected;
        }

        void ReadLive()
        {
            for (int i = 0; i < count; i++)
            {
                int index = projection.ReadOrder[i];
                var check = projection.Bodies[index];
                if (StandingPlant(check) is not { } plant) continue;
                bool tree = CanCheckTree(check, plant);
                if (!LivePlantMatches(check, plant, tree)) continue;
                if (tree)
                {
                    // A growth refresh can retain the old world's equivalent
                    // declarations. A membership rebuild publishes the checked
                    // body's own declarations, even if its sorted slot moves.
                    var declarations = retainedPrefix.HasValue ? check.Facts.Declarations : projection.World.InventoryDeclarations!.Bodies[index];
                    if (!plant.TryStageStandingTree(check.Facts.Body, declarations, pairing)) continue;
                }
                else if (!MatchesTreeHeight(check.Entity, check.Facts)) continue;
                result.Live[index] = tree ? PlantMatch.StandingTree : PlantMatch.Plant;
            }
        }

        // Launch both ranges from the game thread. Each writes disjoint
        // indices. Both joins must complete even if a live check throws.
        int split = count / 2;
        int second = 0;
        long other = 0;
        int first = SettledFieldWorker.ReadAlongside(() => ReadRange(0, split),
            () => second = SettledFieldWorker.ReadAlongside(() => ReadRange(split, count),
                ReadLive, out other), out _plantDuration);
        _plantDuration = Math.Max(_plantDuration, other);
        _checkedTogether = first + second;
        return result;
#endif
    }

    // Only immutable bindings choose the path. A changed native link or
    // harvest forces the complete serial check after both readers join.
    private static bool CanCheckTree(BodyCheck check, PlantBindings plant) =>
        check.Facts.Body.Shape == TimberbornInitialBodyShape.Tree && !plant.HasDeathRemoval && plant.Life is not null &&
        plant.Links is { Tree: not null, Cut: not null, ExpectedName: not null };

    // All standing plants have the same yield and harvest-stack checks.
    // Only the tree path also stages lifecycle state before the workers join.
    private static bool ManagedLinksMatch(BodyCheck check, PlantBindings plant)
    {
        var owner = check.PlantCache;
        if (CanCheckTree(check, plant) &&
            (!owner.Owns(plant.Life!) || plant.Growth is { } growth && !owner.Owns(growth) ||
             !plant.Links.Supports(owner))) return false;
        if (!SameYieldOwners(owner, plant.Yielders)) return false;
        if (plant.Stack is not { } stack) return true;
        var binding = check.Facts.Inventories[0];
        return owner.Owns(stack) && ReferenceEquals(stack.Inventory, binding.Inventory) &&
            owner.Owns(binding.Inventory) && binding.Declaration.ComponentName == binding.Inventory.ComponentName;
    }

    // Workers read managed dictionaries, cache references, component lists,
    // named yields and stock. They cannot use Unity truthiness, component lookup
    // (may populate a cache), a model, or the native clock.
    private bool ManagedPlantMatches(BodyCheck check, PlantBindings plant)
    {
        var facts = check.Facts;
        return ReferenceEquals(_entities.GetEntity(check.Identity.Id), check.Entity) &&
            check.Entity.EntityId == facts.Body.EntityId &&
            plant.Components.Matches(check.Entity.AllComponents) &&
            plant.MatchesAmounts(facts) &&
            plant.Links.Cut?.CanShowLeftoverModel != true;
    }

    // The worker already checked the ordered component list behind the
    // native type index. The same cache on the original pair preserves
    // both lookup directions. Placement reads only coordinates, orientation
    // and flip. The Blocks getter can fill a cache and stays on the game thread.
    private static bool ManagedPlacementMatches(BodyCheck check)
    {
        return check.Entity.EntityId == check.Identity.Id && check.PlantCache.Owns(check.Entity) &&
            check.PlantCache.Owns(check.Block) && check.Facts.Geometry.Placement.Equals(check.Block.Placement);
    }

    private static bool LivePlantMatches(BodyCheck check, PlantBindings plant, bool tree)
    {
        var facts = check.Facts;
        if (!tree && plant.Stack is { } stack && (!stack || !facts.Inventories[0].Inventory)) return false;
        return check.Identity.Finished && ReferenceEquals(facts.Geometry.Blocks, check.Block.Blocks) &&
            plant.Template!.Matches(plant);
    }
}
