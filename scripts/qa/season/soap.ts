import { copyFileSync, mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { layout } from "../forest/launch";
import { checksum, requireArchivedProbe } from "../forest/session";
import { watchRecovery } from "./recovery";
import { validateTimberbornModArtifact } from "../../release-package-validation";

// Run an uninstrumented local package plus the season observer in a disposable probe.
function stagePackage(probe: string) {
  if (mode === "chain") writeFileSync(join(dirname(probe), "pond"), "crossing");
  const dir = Bun.env.WILDFIRE_QA_PACKAGE;
  if (!dir) throw new Error("Use a freshly built private package for chain");
  const { files } = validateTimberbornModArtifact(dir, "Wildfire");
  const receipt: Record<string, string> = {};
  for (const file of files) {
    if (file.startsWith("Scripts/") && !/^Scripts\/Wildfire\.(Core|Timberborn)\.(dll|pdb)$/.test(file))
      throw new Error("Unexpected script in package");
    const input = join(dir, file);
    receipt[file] = checksum(input);
    if (mode === "paid" && checksum(join(previous, "probe", file)) !== receipt[file])
      throw new Error("Restart with the same package");
    copyFileSync(input, join(probe, file));
    if (checksum(join(probe, file)) !== receipt[file]) throw new Error("Package copy changed");
  }
  writeFileSync(join(dirname(probe), "soap-package.json"), JSON.stringify(receipt));
}

function stageSoap(probe: string) {
  function blueprint(name: string, value: object) {
    const file = join(probe, name + ".blueprint.json");
    mkdirSync(dirname(file), { recursive: true });
    writeFileSync(file, JSON.stringify(value, null, 2));
  }
  // Old trials predate the water input and effluent. Never replace content for normal batch runs.
  if (mode === "check" || mode === "visit") return;
  if (!fromField) {
    const collection = "GoodCollections/GoodCollection.Folktails";
    const stock = JSON.parse(readFileSync(join(probe, collection + ".blueprint.json"), "utf8"));
    stock.GoodCollectionSpec["Goods#append"].push("WildfireAsh");
    blueprint(collection, stock);
    const base = JSON.parse(readFileSync(join(probe, "Goods/Good.FertileAsh.blueprint.json"), "utf8")).GoodSpec;
    blueprint("Goods/Good.WildfireAsh", { GoodSpec: { ...base, Id: "WildfireAsh", GoodOrder: 8063,
      DisplayNameLocKey: "Good.ContaminatedAsh.DisplayName", PluralDisplayNameLocKey: "Good.ContaminatedAsh.PluralDisplayName" } });
  }
  const path = "Recipes/Recipe.WildfireSoap";
  const recipe = JSON.parse(readFileSync(join(probe, path + ".blueprint.json"), "utf8"));
  Object.assign(recipe.RecipeSpec, {
    CycleDurationInHours: 1, CyclesCapacity: 5,
    Ingredients: ["WildfireSunflowerOil", fromField ? "ContaminatedAsh" : "WildfireAsh"].map(Id => ({ Id, Amount: 1 })),
    Products: [{ Id: "WildfireSoap", Amount: 1 }],
  });
  blueprint(path, recipe);
}

const parent = Bun.argv[2];
const mode = Bun.argv[3] ?? "check";
const fromField = mode === "field" || mode === "gathered";
const batch = ["batch", "paid", "mill", "chain"].includes(mode);
if (!batch && !fromField && !["visit", "check", "workshop", "resume", "transit"].includes(mode))
  throw new Error("Expected chain, mill, batch, paid, check, visit, workshop, field, gathered, transit or resume");
if (!/^QA-Wildfire-[a-f0-9]{32}$/.test(parent ?? "")) throw new Error("Expected the archived standby trial");
if (mode === "chain" && !/^[0-9a-f]{64}$/.test(Bun.env.WILDFIRE_GROVE_SHADER_SHA256 ?? ""))
  throw new Error("Pin the packaged compute bundle");
if (fromField && (Bun.env.WildfireStageTrace !== "true" || Bun.env.WildfireVerifyProjection === "true" ||
    (mode === "field" && !/^[0-9a-f]{64}$/.test(Bun.env.WILDFIRE_GROVE_SHADER_SHA256 ?? ""))))
  throw new Error("Field collection needs a pinned shader and WildfireStageTrace=true without projection verification");
const previous = join(layout.runs, parent);
requireArchivedProbe(previous);
function startingSave() {
  if (mode === "paid") {
    if (!["batch", "mill", "chain"].includes(readFileSync(join(previous, "soap"), "utf8"))) throw new Error("Restart from a paid wash");
    return ["paid.timber", checksum(join(previous, "paid.timber"))] as const;
  }
  if (mode === "gathered") {
    if (readFileSync(join(previous, "soap"), "utf8") !== "field") throw new Error("Restart from a field trial");
    return ["gathered.timber", checksum(join(previous, "gathered.timber"))] as const;
  }
  if (mode === "resume") return ["delivered.timber", "09e42ec75e3e6bbf8d6a191f954f27301a617c0f6a91ebce953d71957b1b7e38"] as const;
  if (mode === "transit") return ["carried.timber", "f0bd101d2d182e5d50247b6464023f8b4073df58a6304377bdb5a9ec4b58276b"] as const;
  return ["opening.timber", "8ca7fb47544175f1838c11c927b41e27dc777aa78eb5224828ae623589fa78ea"] as const;
}
const [file, seal] = startingSave();
const packaged = mode === "chain" || (mode === "paid" && readFileSync(join(previous, "soap"), "utf8") === "chain");
await watchRecovery(previous, join(previous, file), seal, "soap", mode, 81, "soap.py",
  packaged ? stagePackage : batch ? undefined : stageSoap);
