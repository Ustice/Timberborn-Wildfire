using System.Collections;
using System.Collections.Immutable;
using System.Reflection;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeRebuildManufactoryTests
{
    [Theory]
    [InlineData(true, 2)]
    [InlineData(false, 2)]
    public void RebuiltBatchChargesIngredientsExactlyOnce(bool alreadyStarted, int expectedRemaining)
    {
        using var f = new NativeInventoryRoleFixture(input: true);
        f.Give(); f.Give(); f.Give();
        var original = Manufactory(f);
        f.Call(original, "SetRecipe", Recipe(f));
        if (alreadyStarted) f.Call(original, "RefillFuelAndTakeIngredients", .1f);
        original.GetType().GetProperty("ProductionProgress")!.SetValue(original, alreadyStarted ? .4f : 0f);
        original.GetType().GetProperty("FuelRemaining")!.SetValue(original, .8f);
        var helper = f.Stock.Resources.GetType().Assembly.GetType(
            "Wildfire.Timberborn.Compatibility.TimberbornRebuildManufactorySnapshot")!;
        var snapshot = helper.GetMethod("Capture", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [original]);
        var rebuilt = Manufactory(f);
        helper.GetMethod("ApplyTo", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(snapshot, [rebuilt]);
        Assert.Equal(alreadyStarted ? .4f : 0f, f.Property(rebuilt, "ProductionProgress"));
        Assert.Equal(.8f, f.Property(rebuilt, "FuelRemaining"));
        var processed = ((IEnumerable)f.Property(rebuilt, "ProcessedGoods")!).Cast<object>().ToArray();
        Assert.Equal(alreadyStarted ? 1 : 0, processed.Length);
        f.Call(rebuilt, "RefillFuelAndTakeIngredients", .1f);
        f.Call(rebuilt, "RefillFuelAndTakeIngredients", .1f);
        Assert.Equal(expectedRemaining, f.Physical);
        Assert.Equal(1, f.Consumption);
        f.Call(rebuilt, "ResetProductionProgress");
        f.Call(rebuilt, "RefillFuelAndTakeIngredients", .1f);
        Assert.Equal(expectedRemaining - 1, f.Physical); // The next batch still pays normally.
        Assert.Equal(2, f.Consumption);
    }

    private static object Manufactory(NativeInventoryRoleFixture f)
    {
        var manufactory = f.Role("Manufactory");
        var field = manufactory.GetType().GetField("_processedGoods", NativeInventoryRoleFixture.Flags)!;
        field.SetValue(manufactory, Activator.CreateInstance(field.FieldType));
        return manufactory;
    }

    private static object Recipe(NativeInventoryRoleFixture f)
    {
        var amountType = f.T("Timberborn.Goods", "GoodAmountSpec");
        var amount = Activator.CreateInstance(amountType)!;
        amountType.GetProperty("Id")!.SetValue(amount, "Log");
        amountType.GetProperty("Amount")!.SetValue(amount, 1);
        var values = Array.CreateInstance(amountType, 1); values.SetValue(amount, 0);
        var ingredients = typeof(ImmutableArray).GetMethods().Single(method => method.Name == "CreateRange" &&
            method.IsGenericMethodDefinition && method.GetParameters().Length == 1 &&
            method.GetParameters()[0].ParameterType.IsGenericType &&
            method.GetParameters()[0].ParameterType.GetGenericTypeDefinition() == typeof(IEnumerable<>))
            .MakeGenericMethod(amountType).Invoke(null, [values]);
        var recipe = Activator.CreateInstance(f.T("Timberborn.Workshops", "RecipeSpec"))!;
        recipe.GetType().GetProperty("Ingredients")!.SetValue(recipe, ingredients);
        return recipe;
    }
}
