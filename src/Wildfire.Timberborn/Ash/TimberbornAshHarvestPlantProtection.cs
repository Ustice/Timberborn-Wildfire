using Timberborn.BaseComponentSystem;
using Timberborn.BlockSystem;
using Timberborn.NaturalResourcesLifecycle;
using Timberborn.Planting;
using UnityEngine;

namespace Wildfire.Timberborn.Ash;

/// <summary>Fertility beneath a living plant stays in its soil until that plant is gone or dead.</summary>
internal static class TimberbornAshHarvestPlantProtection
{
    internal static bool IsProtected(IBlockService blocks, Vector3Int soil) =>
        blocks.GetObjectsWithComponentAt<Plantable>(soil).Any(plant =>
            plant.GetComponent<BlockObject>().CoordinatesAtBaseZ == soil &&
            plant.GetComponent<LivingNaturalResource>() is { IsDead: false });
}
