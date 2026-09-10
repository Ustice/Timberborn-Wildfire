using System.Reflection;
using Timberborn.Workshops;

namespace Wildfire.Timberborn.Compatibility;

// Native reconstruction must retain the entire interrupted batch, including inputs already paid.
internal sealed record TimberbornRebuildManufactorySnapshot(
    RecipeSpec? Recipe, float FuelRemaining, float ProductionProgress, bool IngredientsConsumed)
{
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly PropertyInfo Fuel = RequiredProperty(nameof(Manufactory.FuelRemaining));
    private static readonly PropertyInfo Progress = RequiredProperty(nameof(Manufactory.ProductionProgress));
    private static readonly FieldInfo Ingredients =
        typeof(Manufactory).GetField("_ingredientsConsumed", Flags) is { FieldType: var type } field && type == typeof(bool)
            ? field : throw new InvalidOperationException("Native manufactory ingredient state is unavailable.");
    private static readonly MethodInfo UpdateRegistry = typeof(Manufactory).GetMethod("UpdateGoodRegistry", Flags,
        binder: null, Type.EmptyTypes, modifiers: null)
            ?? throw new InvalidOperationException("Native manufactory processed-goods registry is unavailable.");

    internal static TimberbornRebuildManufactorySnapshot Capture(Manufactory manufactory) =>
        new(manufactory.CurrentRecipe, manufactory.FuelRemaining, manufactory.ProductionProgress,
            (bool)Ingredients.GetValue(manufactory));

    internal void ApplyTo(Manufactory manufactory)
    {
        // SetRecipe resets the native batch; restore its state afterwards.
        manufactory.SetRecipe(Recipe);
        Fuel.SetValue(manufactory, FuelRemaining);
        Progress.SetValue(manufactory, ProductionProgress);
        Ingredients.SetValue(manufactory, IngredientsConsumed);
        UpdateRegistry.Invoke(manufactory, null);
    }

    private static PropertyInfo RequiredProperty(string name) =>
        typeof(Manufactory).GetProperty(name, Flags) is { SetMethod: not null } property
            ? property : throw new InvalidOperationException($"Native manufactory property {name} is unavailable.");
}
