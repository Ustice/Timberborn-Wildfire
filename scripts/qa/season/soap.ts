import { appendFileSync, mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { layout } from "../forest/launch";
import { requireArchivedProbe } from "../forest/session";
import { watchRecovery } from "./recovery";

function stageSoap(probe: string) {
  function blueprint(name: string, value: object) {
    const file = join(probe, name + ".blueprint.json");
    mkdirSync(dirname(file), { recursive: true });
    writeFileSync(file, JSON.stringify(value, null, 2));
  }
  if (mode === "visit") blueprint("Buildings/Wellbeing/Shower/Shower.Folktails", { WildfireSoapDishSpec: {} });
  const names = { WildfireAsh: "Contaminated ash", WildfireSunflowerOil: "Sunflower oil", WildfireSoap: "Soap" };
  const collection = "GoodCollections/GoodCollection.Folktails";
  const file = join(probe, collection + ".blueprint.json");
  const stock = JSON.parse(readFileSync(file, "utf8"));
  stock.GoodCollectionSpec["Goods#append"].push(...Object.keys(names));
  blueprint(collection, stock);
  const locales = join(probe, "Localizations/enUS.csv");
  const base = JSON.parse(readFileSync(join(probe, "Goods/Good.FertileAsh.blueprint.json"), "utf8")).GoodSpec;
  let order = 8061;
  for (const [id, label] of Object.entries(names)) {
    const oil = id === "WildfireSunflowerOil";
    const icon = oil ? "Sprites/Goods/SunflowerSeedsIcon" : base.Icon;
    blueprint("Goods/Good." + id, { GoodSpec: { ...base, Id: id, GoodOrder: order++, Icon: icon,
      ...(oil && { GoodType: "Liquid", VisibleContainer: "Barrel", StockpileVisualization: "Liquid",
        GoodGroupId: "Ingredients", ContainerMaterial: "Materials/Goods/CanolaOil" }),
      DisplayNameLocKey: "Good." + id + ".DisplayName", PluralDisplayNameLocKey: "Good." + id + ".PluralDisplayName" } });
    appendFileSync(locales, `Good.${id}.DisplayName,${label},\nGood.${id}.PluralDisplayName,${label},\n`);
    if (id === "WildfireAsh") continue;
    const ingredients = oil ? ["SunflowerSeeds"] : ["WildfireSunflowerOil", "WildfireAsh"];
    blueprint("Recipes/Recipe." + id, { RecipeSpec: {
      Id: id, BackwardCompatibleIds: [], DisplayLocKey: "Good." + id + ".DisplayName", CycleDurationInHours: 1,
      Ingredients: ingredients.map(Id => ({Id, Amount: 1})), Products: [{Id: id, Amount: 1}],
      ProducedSciencePoints: 0, Fuel: "", CyclesFuelLasts: 0, FuelCapacity: 0, CyclesCapacity: 5, Icon: icon } });
    const [group, name] = oil ? ["Food", "Gristmill"] : ["Wellbeing", "Herbalist"];
    blueprint(`Buildings/${group}/${name}/${name}.Folktails`, { ManufactorySpec: { "ProductionRecipeIds#append": [id] } });
  }
  blueprint("NeedCollections/NeedCollection.Folktails", { NeedCollectionSpec: {
    CollectionId: "Folktails", "Needs#append": ["WildfireCleanFur"] } });
  blueprint("Needs/Need.Beaver.WildfireCleanFur", { NeedSpec: {
    Id: "WildfireCleanFur", BackwardCompatibleIds: [], Order: 51, NeedGroupId: "BasicNeeds", CharacterType: "Beaver",
    StartingValue: 0, MinimumValue: 0, MaximumValue: 1, DailyDelta: -.4, ImportanceMultiplier: 1,
    Effectiveness: 1, Wastable: true, HoursWarningThreshold: 0, DisplayNameLocKey: "Wildfire.CleanFur",
    FavorableWellbeing: 1, UnfavorableWellbeing: 0 } });
  appendFileSync(locales, "Wildfire.CleanFur,Clean fur,\n");
}

const parent = Bun.argv[2];
const mode = Bun.argv[3] ?? "check";
if (!["visit", "check"].includes(mode)) throw new Error("Expected check or visit");
if (!/^QA-Wildfire-[a-f0-9]{32}$/.test(parent ?? "")) throw new Error("Expected the archived standby trial");
const previous = join(layout.runs, parent);
requireArchivedProbe(previous);
await watchRecovery(previous, join(previous, "opening.timber"),
  "8ca7fb47544175f1838c11c927b41e27dc777aa78eb5224828ae623589fa78ea", "soap", mode, 81, "soap.py", stageSoap);
