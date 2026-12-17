using Timberborn.EntitySystem;
using Wildfire.Timberborn.Compatibility;
using static Wildfire.Timberborn.Compatibility.NativeAssemblyProfile;

namespace Wildfire.Timberborn.Runtime;

public sealed partial class TimberbornInitialWorldProjectionProvider
{
    private int _checkedTogether;
    private long _plantDuration;

    private sealed record PlantChecks(bool[] Managed, bool[] Live)
    {
        internal bool Accepted(int index) => Managed[index] && Live[index];
    }

    private static readonly Lazy<bool> CanCheckPlants = new(() =>
    {
        try
        {
            var directory = Path.GetDirectoryName(typeof(EntityRegistry).Assembly.Location);
            return !string.IsNullOrEmpty(directory) &&
                Identify(directory!, Common, EntitySystem, BaseComponentSystem, Gathering, Cutting,
                    Goods, InventorySystem, Yielding) == NativeBuild.Steam1129;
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

    private PlantChecks? CheckPlantBindings(NativeProjection projection)
    {
#if WILDFIRE_STREAM_PLANTS
        return null;
#else
        int count = projection.Bodies.Length;
        if (count < 4096 || !CanCheckPlants.Value) return null;
        // Both arrays are new for this walk. Only after joining both reads
        // can a match be used, at the same index in this exact projection.
        var result = new PlantChecks(new bool[count], new bool[count]);
        _checkedTogether = SettledFieldWorker.ReadAlongside(() =>
        {
            int inspected = 0;
            foreach (var index in projection.ReadOrder)
            {
                var check = projection.Bodies[index];
                if (StandingPlant(check) is not { } plant) continue;
                result.Managed[index] = ManagedPlantMatches(check, plant);
                inspected++;
            }
            return inspected;
        }, () =>
        {
            foreach (var index in projection.ReadOrder)
            {
                var check = projection.Bodies[index];
                if (StandingPlant(check) is not { } plant) continue;
                result.Live[index] = LivePlantMatches(check, plant);
            }
        }, out _plantDuration);
        return result;
#endif
    }

    // The plant worker reads managed dictionaries, component lists, named
    // yields and stock only. It cannot use Unity truthiness, component lookup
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

    private static bool LivePlantMatches(BodyCheck check, PlantBindings plant)
    {
        var facts = check.Facts;
        return check.Identity.SameOwner() && check.Identity.Finished &&
            facts.Geometry.MatchesPlacement(check.Block.Blocks, check.Block.Placement) &&
            plant.MatchesLinks(check.Entity, facts) && MatchesTreeHeight(check.Entity, facts) &&
            plant.Template!.Matches(plant);
    }
}
