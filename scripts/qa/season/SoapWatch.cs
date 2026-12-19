using System;
using System.IO;
using System.Linq;
using System.Collections;
using Timberborn.BlockObjectTools;
using Timberborn.BlockSystem;
using Timberborn.EntityPanelSystem;
using Timberborn.Localization;
using UnityEngine.UIElements;
using Timberborn.Effects;
using Timberborn.EntitySystem;
using Timberborn.Goods;
using Timberborn.NeedSystem;
using Timberborn.TemplateSystem;
using Timberborn.Workshops;
using UnityEngine;

namespace Wildfire.Research;

// Private content experiment. Apply the mock wash to verify the native
// wellbeing calculation independently of shower supply and visit timing.
public sealed class SoapWatch(EntityRegistry entities, TemplateNameMapper templates,
    IGoodService goods, RecipeSpecService recipes, PreviewFactory previews,
    EntityDescriptionService descriptions, ILoc loc)
{
    private const string Clean = "WildfireCleanFur";
    public void Run(Action<string> checkpoint)
    {
        CheckPlacementText();
        var mill = templates.GetTemplate("Gristmill.Folktails").Blueprint.Specs.OfType<ManufactorySpec>().Single();
        var herbalist = templates.GetTemplate("Herbalist.Folktails").Blueprint.Specs.OfType<ManufactorySpec>().Single();
        var shower = templates.GetTemplate("Shower.Folktails").Blueprint.Specs
            .Single(s => s.GetType().Name == "AttractionSpec");
        var effects = (IEnumerable)shower.GetType().GetProperty("Effects").GetValue(shower);
        var effect = effects.Cast<object>().Single();
        if (!mill.ProductionRecipeIds.Contains("WheatFlour") || !mill.ProductionRecipeIds.Contains("CattailFlour") ||
            !mill.ProductionRecipeIds.Contains("WildfireSunflowerOil") ||
            !herbalist.ProductionRecipeIds.Contains("Antidote") || !herbalist.ProductionRecipeIds.Contains("WildfireSoap") ||
            (string)effect.GetType().GetProperty("NeedId").GetValue(effect) != "WetFur")
            throw new InvalidDataException("Existing recipes or shower changed");
        foreach (var id in new[] { "WildfireSunflowerOil", "WildfireSoap" })
        {
            var recipe = recipes.GetRecipe(id);
            if (recipe.Products.Count(product => product.Id == id) != 1 || !goods.HasGood(id) ||
                recipe.Ingredients.Any(input => !goods.HasGood(input.Id))) throw new InvalidDataException(id);
            Debug.Log($"SOAP {id} inputs=" + string.Join(",", recipe.Ingredients.Select(i => i.Id)));
        }
        var beavers = entities.Entities.Select(e => e.GetComponent<NeedManager>()).Where(n => n && n.HasNeed("WetFur")).ToList();
        if (beavers.Count == 0 || beavers.Any(n => !n.HasNeed(Clean) || n.GetNeedWellbeing(Clean) != 0))
            throw new InvalidDataException("Unexpected initial Clean Fur");
        float wet = beavers[0].GetNeedPoints("WetFur");
        beavers[0].ApplyEffect(new InstantEffect(Clean, 1f, 1));
        if (beavers[0].GetNeedWellbeing(Clean) != 1 || beavers[0].GetNeedPoints("WetFur") != wet ||
            beavers.Skip(1).Any(n => n.GetNeedWellbeing(Clean) != 0)) throw new InvalidDataException("Unexpected wash");
        checkpoint("washed");
        Debug.Log($"SOAP residents={beavers.Count} clean=1 wet=unchanged");
    }

    private void CheckPlacementText()
    {
        var spec = templates.GetTemplate("Shower.Folktails").Blueprint.Specs.OfType<PlaceableBlockObjectSpec>().Single();
        var preview = previews.Create(spec);
        var root = new VisualElement();
        descriptions.DescribeAsSeparateSections(preview, root);
        string text = root.Q<Label>("Description").text;
        string extra = loc.T("Wildfire.Soap.Description");
        if (string.IsNullOrWhiteSpace(extra) || extra == "Wildfire.Soap.Description" ||
            text.Split(new[] { extra }, StringSplitOptions.None).Length != 2 ||
            !text.Contains(loc.T("Building.Shower.Description")))
            throw new InvalidDataException("Shower preview should retain the native description and mention soap once");
        Debug.Log("SHOWER placement=" + text.Replace('\n', ' '));
    }
}
