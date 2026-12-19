using System;
using System.IO;
using System.Linq;
using Timberborn.Goods;
using Timberborn.Workshops;
using UnityEngine;
using UnityEngine.UIElements;

namespace Wildfire.Research;

public sealed partial class SparkWatch
{
    // Replicate the full soap workshop while the disposable settlement stays paused.
    internal void InspectHerbalist(DistrictWatch district, Action quit)
    {
        string Line(string risk, int count, string id) =>
            loc.T("Wildfire.Stock." + risk, count, loc.T($"Good.{id}.{(count == 1 ? "DisplayName" : "PluralDisplayName")}"));
        const string oil = "WildfireSunflowerOil", ash = "ContaminatedAsh";
        switch (++stockFrame)
        {
            case 1:
                district.AddHerbalist();
                Select("Herbalist.Folktails", 22, 19, () =>
                {
                    var shop = selected.GetComponent<Manufactory>();
                    shop.SetRecipe(stockRecipes.GetRecipe("WildfireSoap"));
                    shop.Inventory.GiveExisting(new GoodAmount(ash, 20));
                    shop.Inventory.GiveExisting(new GoodAmount(oil, 2));
                    shop.Inventory.GiveExisting(new GoodAmount("Water", 2));
                    shop.Inventory.GiveExisting(new GoodAmount("Badwater", 2));
                });
                break;
            case 14:
                CheckStock("herbalist", Line("Contaminated", 2, "Badwater"),
                    Line("Contaminated", 20, ash), Line("Flammable", 2, oil));
                break;
            case 18:
                var store = selected.GetComponent<Manufactory>().Inventory;
                store.TakeExisting(new GoodAmount(ash, 20));
                store.TakeExisting(new GoodAmount(oil, 1));
                break;
            case 25:
                CheckStock("reduced", Line("Contaminated", 2, "Badwater"), Line("Flammable", 1, oil));
                break;
            case 29: selection.Unselect(); break;
            case 32: Select("Herbalist.Folktails", 22, 19); break;
            case 41: selected.GetComponent<Manufactory>().SetRecipe(stockRecipes.GetRecipe("Antidote")); break;
            case 53:
                CheckStock("reselected", Line("Contaminated", 2, "Badwater"), Line("Flammable", 1, oil));
                Debug.Log("HERBALIST complete");
                quit();
                break;
        }
    }

    private string WorkshopWarnings()
    {
        var hints = Read<VisualElement>("_panel").parent.Query<ScrollView>("Content").ToList()
            .SelectMany(list => list.contentContainer.Children())
            .Where(row => row.Q<Label>("Amount") != null && row.Q<Label>("Name") != null &&
                row.resolvedStyle.display == DisplayStyle.Flex && row.worldBound.width > 0)
            .Select(row => (Name: row.Q<Label>("Name").text, Hint: Hover(row)))
            .Where(pair => !string.IsNullOrEmpty(pair.Hint)).ToArray();
        foreach (var (name, hint) in hints)
        {
            Debug.Log($"STOCK_HOVER {name} {hint}");
            if (!hint.Contains(name)) throw new InvalidDataException("Warning on the wrong good");
        }
        return string.Join("\n", hints.OrderBy(pair => pair.Name, StringComparer.Ordinal).Select(pair => pair.Hint));
    }
}
