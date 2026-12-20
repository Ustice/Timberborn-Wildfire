import { appendFileSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { layout } from "../forest/launch";
import { checksum, requireArchivedProbe } from "../forest/session";
import { watchRecovery } from "./recovery";

const [parent, mode] = Bun.argv.slice(2);
if (!/^QA-Wildfire-[a-f0-9]{32}$/.test(parent) || !["street", "reload"].includes(mode) ||
    !Bun.env.WILDFIRE_QA_PACKAGE || !Bun.env.WILDFIRE_GROVE_SHADER_SHA256)
  throw new Error("Supply archived trial, street or reload and a pinned local package");
const previous = join(layout.runs, parent);
requireArchivedProbe(previous);
const resume = mode === "reload";
if (resume && readFileSync(join(previous, "mist"), "utf8") !== "street") throw new Error("Expected paid spray");
const file = join(previous, resume ? "paid.timber" : "opening.timber");
const seal = resume ? checksum(file) : "8ca7fb47544175f1838c11c927b41e27dc777aa78eb5224828ae623589fa78ea";

await watchRecovery(previous, file, seal, "mist", mode, 81, "mist.py", probe => {
  // Placeholder geometry only in a disposable probe. No changes to the player package.
  const base = join(probe, "Buildings/FireResponse");
  const bell = JSON.parse(readFileSync(join(base, "FireBell.Folktails.blueprint.json"), "utf8"));
  delete bell.WildfireFireBellSpec;
  bell.WildfireMistTowerSpec = {};
  bell.TemplateSpec.TemplateName = "Wildfire.MistTower.Folktails";
  bell.PlaceableBlockObjectSpec.ToolOrder = 97;
  bell.LabeledEntitySpec.DisplayNameLocKey = "Wildfire.MistTower.Name";
  bell.LabeledEntitySpec.DescriptionLocKey = "Wildfire.MistTower.Description";
  writeFileSync(join(base, "MistTower.Folktails.blueprint.json"), JSON.stringify(bell), { flag: "wx" });
  const path = join(probe, "TemplateCollections/TemplateCollection.Buildings.Folktails.blueprint.json");
  const collection = JSON.parse(readFileSync(path, "utf8"));
  collection.TemplateCollectionSpec["Blueprints#append"].push("Buildings/FireResponse/MistTower.Folktails.blueprint");
  writeFileSync(path, JSON.stringify(collection));
  appendFileSync(join(probe, "Localizations/enUS.csv"),
    "\nWildfire.MistTower.Name,Misting Tower,\nWildfire.MistTower.Description,Uses water to cool the street and settle smoke into ash.,\n");
});
