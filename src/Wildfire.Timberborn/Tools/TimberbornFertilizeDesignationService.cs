using System.Globalization;
using Timberborn.Persistence;
using Timberborn.SingletonSystem;
using Timberborn.WorldPersistence;
using Wildfire.Timberborn.Fertilizer;

namespace Wildfire.Timberborn.Tools;

/// <summary>Keep old one-shot orders separate so loading a save never commits future harvests to spending ash.</summary>
public sealed class TimberbornFertilizeDesignationService : ILoadableSingleton, ISaveableSingleton
{
    private readonly ISingletonLoader _loader;
    internal FertilizerOrders Orders { get; } = new();
    public TimberbornFertilizeDesignationService(ISingletonLoader loader) => _loader = loader;
    public int FertilizeDesignationCount => Orders.Count;
    public void AddFertilizeDesignation(int cellIndex) => Orders.Add(cellIndex, maintain: true);
    public void RemoveFertilizeDesignation(int cellIndex) => Orders.Remove(cellIndex);
    public bool HasFertilizeDesignation(int cellIndex) => Orders.Contains(cellIndex);

    public void Load()
    {
        if (!_loader.TryGetSingleton(TimberbornFertilizeDesignationPersistenceKeys.Singleton, out var state)) return;
        foreach (var key in new[] { TimberbornFertilizeDesignationPersistenceKeys.CropDesignations,
            TimberbornFertilizeDesignationPersistenceKeys.ForestryDesignations, TimberbornFertilizeDesignationPersistenceKeys.Maintained })
        {
            if (!state.Has(key)) continue;
            foreach (var part in state.Get(key).Split(','))
                if (int.TryParse(part.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int cell) && cell >= 0)
                    Orders.Add(cell, key.Equals(TimberbornFertilizeDesignationPersistenceKeys.Maintained));
        }
    }
    public void Save(ISingletonSaver singletonSaver)
    {
        var state = singletonSaver.GetSingleton(TimberbornFertilizeDesignationPersistenceKeys.Singleton);
        string Encode(bool maintain) => string.Join(",", Orders.Cells.Where(cell => Orders.Maintained(cell) == maintain)
            .Select(cell => cell.ToString(CultureInfo.InvariantCulture)));
        state.Set(TimberbornFertilizeDesignationPersistenceKeys.Maintained, Encode(true));
        state.Set(TimberbornFertilizeDesignationPersistenceKeys.CropDesignations, Encode(false));
        state.Set(TimberbornFertilizeDesignationPersistenceKeys.ForestryDesignations, "");
    }
}

public static class TimberbornFertilizeDesignationPersistenceKeys
{
    public static readonly PropertyKey<string> Maintained = new("Maintained");
    public static readonly SingletonKey Singleton = new("WildfireFertilizeDesignations");
    public static readonly PropertyKey<string> CropDesignations = new("CropDesignations");
    public static readonly PropertyKey<string> ForestryDesignations = new("ForestryDesignations");
}
