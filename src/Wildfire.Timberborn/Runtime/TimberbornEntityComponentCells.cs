using System.Linq.Expressions;
using Timberborn.BaseComponentSystem;
using Timberborn.BlockSystem;
using Timberborn.Cutting;
using Timberborn.EntitySystem;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Timberborn.Runtime;

public static class TimberbornEntityComponentCells
{
    public static bool IsTreeName(string name)
    {
        return TimberbornNaturalResourceNameClassifier.IsTreeName(name);
    }

    public static bool IsTreeFuelSource(BlockObject blockObject)
    {
        return IsTreeName(blockObject.Name) && !HasActiveLeftoverModel(blockObject);
    }

    public static bool IsTreeStumpName(string name)
    {
        return TimberbornNaturalResourceNameClassifier.IsTreeStumpName(name);
    }

    public static bool IsCropName(string name)
    {
        return TimberbornCropNames.IsCrop(name);
    }

    public static bool IsVegetationName(string name)
    {
        return name.Contains("Blueberry", StringComparison.OrdinalIgnoreCase) &&
            !IsTreeName(name) &&
            !IsCropName(name);
    }

    public static bool IsInfrastructureName(string name)
    {
        return TimberbornInfrastructureNameClassifier.IsAnyInfrastructureName(name);
    }

    public static bool IsWaterSourceName(string name)
    {
        return (name.Contains("WaterSource", StringComparison.OrdinalIgnoreCase) ||
                name.Contains("Water Source", StringComparison.OrdinalIgnoreCase)) &&
            !IsBadwaterSourceName(name);
    }

    public static bool IsBadwaterSourceName(string name)
    {
        return name.Contains("BadwaterSource", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Badwater Source", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Badtide", StringComparison.OrdinalIgnoreCase);
    }

    public static int EntityCount(EntityRegistry entityRegistry)
    {
        return entityRegistry.Entities.Count;
    }

    public static IEnumerable<BlockObject> BlockObjects(EntityRegistry entityRegistry)
        => BlockObjectsIn(entityRegistry.Entities);

    internal static IEnumerable<BlockObject> BlockObjectsIn(IEnumerable<EntityComponent> entities)
    {
        return entities
            .Select(entity => TryGetComponent<BlockObject>(entity, out BlockObject blockObject)
                ? blockObject
                : null)
            .Where(static blockObject => blockObject is not null)!;
    }

    public static IEnumerable<T> ComponentsWithBlockObject<T>(EntityRegistry entityRegistry)
        where T : BaseComponent
    {
        return entityRegistry.Entities
            .Select(entity => TryGetComponent<T>(entity, out T component) &&
                TryGetComponent<BlockObject>(entity, out _)
                    ? component
                    : null)
            .Where(static component => component is not null)!;
    }

    public static IEnumerable<TimberbornEntityComponentBlockObject<T>> ComponentBlockObjects<T>(EntityRegistry entityRegistry)
        where T : BaseComponent
        => ComponentBlockObjectsIn<T>(entityRegistry.Entities);

    internal static IEnumerable<TimberbornEntityComponentBlockObject<T>> ComponentBlockObjectsIn<T>(IEnumerable<EntityComponent> entities)
        where T : BaseComponent
    {
        return entities
            .Select(entity => TryGetComponent<T>(entity, out T component) &&
                TryGetComponent<BlockObject>(entity, out BlockObject blockObject)
                    ? new TimberbornEntityComponentBlockObject<T>(component, blockObject)
                    : (TimberbornEntityComponentBlockObject<T>?)null)
            .Where(static component => component.HasValue)
            .Select(static component => component!.Value);
    }

    public static string FormatSampleBlockObjectNames(IEnumerable<BlockObject> blockObjects) =>
        SummarizeBlockObjects(blockObjects).Sample;

    internal static (int Count, string Sample) SummarizeBlockObjects(IEnumerable<BlockObject> blockObjects) =>
        SummarizeNames(blockObjects.Select(static block => block.Name));

    // Count every block in the startup log, retaining only distinct names.
    internal static (int Count, string Sample) SummarizeNames(IEnumerable<string> names)
    {
        int count = 0;
        var unique = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in names)
        {
            count++;
            if (!string.IsNullOrWhiteSpace(name)) unique.Add(name);
        }
        var sample = unique.OrderBy(static name => name, StringComparer.OrdinalIgnoreCase).Take(16);
        return (count, unique.Count == 0 ? "none" : string.Join("|", sample));
    }

    public static IEnumerable<Vector3Int> OccupiedCoordinates(BaseComponent component)
    {
        BlockObject blockObject = component.GetComponent<BlockObject>();
        return blockObject.PositionedBlocks.GetOccupiedCoordinates();
    }

    private static bool TryGetComponent<T>(BaseComponent component, out T result)
    {
        return component.TryGetComponent(out result);
    }

    private static readonly System.Reflection.FieldInfo? LeftoverField = FindLeftoverField(typeof(Cuttable));

    private static readonly Func<Cuttable, GameObject?>? ReadLeftover = CreateLeftoverReader();

    // Compile the existing field lookup once. Never retain a tree or model.
    private static Func<Cuttable, GameObject?>? CreateLeftoverReader()
    {
        if (LeftoverField is null) return null;
        try
        {
            var tree = Expression.Parameter(typeof(Cuttable));
            return Expression.Lambda<Func<Cuttable, GameObject?>>(
                Expression.Field(tree, LeftoverField), tree).Compile();
        }
        catch (Exception error) when (error is NotSupportedException or MemberAccessException)
        {
            return null; // Runtimes without compiled access keep using reflection.
        }
    }

    private static System.Reflection.FieldInfo? FindLeftoverField(Type type) =>
        type.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            .FirstOrDefault(static field =>
                field.Name.Contains("leftover", StringComparison.OrdinalIgnoreCase) &&
                typeof(GameObject).IsAssignableFrom(field.FieldType));

    internal static bool HasActiveLeftoverModel(BlockObject blockObject) =>
        blockObject.TryGetComponent(out Cuttable cuttable) && HasActiveCuttableLeftover(cuttable);

    internal static bool HasActiveCuttableLeftover(Cuttable cuttable)
    {
        // A harvest can swap the model or change its active flag at any tick.
        var type = cuttable.GetType();
        if (type == typeof(Cuttable) && ReadLeftover is not null)
        {
            var model = ReadLeftover(cuttable);
#if WILDFIRE_VERIFY_PROJECTION
            if (!ReferenceEquals(model, LeftoverField!.GetValue(cuttable)))
                throw new InvalidOperationException("Native leftover model lookup differs from reflection.");
#endif
            return model is not null && model.activeSelf;
        }
        var field = type == typeof(Cuttable) ? LeftoverField : FindLeftoverField(type);
        return field?.GetValue(cuttable) is GameObject leftoverModel && leftoverModel.activeSelf;
    }

    public static bool IsInsideGrid(Vector3Int coordinates, FireGrid grid)
    {
        return coordinates.x >= 0 &&
            coordinates.y >= 0 &&
            coordinates.z >= 0 &&
            coordinates.x < grid.Width &&
            coordinates.y < grid.Height &&
            coordinates.z < grid.Depth;
    }

    public readonly record struct TimberbornEntityComponentBlockObject<T>(T Component, BlockObject BlockObject)
        where T : BaseComponent;
}
