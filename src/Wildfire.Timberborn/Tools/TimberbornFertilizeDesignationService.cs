using System.Globalization;
using Timberborn.Persistence;
using Timberborn.SingletonSystem;
using Timberborn.WorldPersistence;
using Wildfire.Timberborn.Fertilizer;

namespace Wildfire.Timberborn.Tools;

/// <summary>Persists explicit one-unit orders. Only a worker's accepted simulator receipt completes one.</summary>
public sealed class TimberbornFertilizeDesignationService : ILoadableSingleton, ISaveableSingleton
{
    private readonly ISingletonLoader _loader;
    internal FertilizerOrders Orders { get; } = new();
    public TimberbornFertilizeDesignationService(ISingletonLoader loader) => _loader = loader;
    public int FertilizeDesignationCount => Orders.Count;
    public void AddFertilizeDesignation(int cellIndex) => Orders.Add(cellIndex);
    public void RemoveFertilizeDesignation(int cellIndex) => Orders.Remove(cellIndex);
    public bool HasFertilizeDesignation(int cellIndex) => Orders.Contains(cellIndex);

    public void Load()
    {
        if (!_loader.TryGetSingleton(TimberbornFertilizeDesignationPersistenceKeys.Singleton, out var state)) return;
        // Older saves used separate crop/forestry sets. Both now become finite pending applications.
        foreach (var key in new[] { TimberbornFertilizeDesignationPersistenceKeys.CropDesignations,
            TimberbornFertilizeDesignationPersistenceKeys.ForestryDesignations })
        {
            if (!state.Has(key)) continue;
            foreach (var part in state.Get(key).Split(','))
                if (int.TryParse(part.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int cell) && cell >= 0)
                    Orders.Add(cell);
        }
    }
    public void Save(ISingletonSaver singletonSaver)
    {
        var state = singletonSaver.GetSingleton(TimberbornFertilizeDesignationPersistenceKeys.Singleton);
        state.Set(TimberbornFertilizeDesignationPersistenceKeys.CropDesignations,
            string.Join(",", Orders.Cells.Select(cell => cell.ToString(CultureInfo.InvariantCulture))));
        state.Set(TimberbornFertilizeDesignationPersistenceKeys.ForestryDesignations, "");
    }
}

public static class TimberbornFertilizeDesignationPersistenceKeys
{
    public static readonly SingletonKey Singleton = new("WildfireFertilizeDesignations");
    public static readonly PropertyKey<string> CropDesignations = new("CropDesignations");
    public static readonly PropertyKey<string> ForestryDesignations = new("ForestryDesignations");
}
