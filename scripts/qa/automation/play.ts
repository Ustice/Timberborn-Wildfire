import { copyFileSync, existsSync, mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { layout, launch, newTrial } from "../forest/launch";
import { stagePlayerObserver } from "../field/player";
import { stageResponse } from "../field/response";
import { checksum } from "../forest/session";

const [faction, ...extra] = Bun.argv.slice(2);
if (extra.length || (faction !== "IronTeeth" && faction !== "Folktails"))
  throw new Error("Choose IronTeeth or Folktails");
const name = newTrial();
const path = join(layout.runs, name);
const [original, expected] = faction === "IronTeeth" ? [
  join(layout.saves, "QA Generated Warden 2026-09-09", "QA-Helmet-CleanApplying84.timber"),
  "65e55c1a24f6e445ddf874b68ebdbb891c3fbee989c1f1e4cec236a4d9e76501",
] : [
  join(layout.saves, "QA Generated Folktails 2026-09-10", "QA-Owned-FireBellPineReady.timber"),
  "48b21ab5e3c2b814a8126644e06d7601aae554546686449dec6392f0cfc95672",
];
if (JSON.parse(readFileSync(join(layout.mod, "manifest.json"), "utf8")).Id !== "JasonKleinberg.Wildfire"
    || checksum(original) !== expected) throw new Error("Expected development mod and prepared settlement");
mkdirSync(path);
console.log("Trial", path);
mkdirSync(join(path, "copy"));
const copy = join(path, "copy", name + ".timber");
copyFileSync(original, copy);
if (checksum(copy) !== expected) throw new Error("Fixture copy differs");
writeFileSync(join(path, "faction"), faction);
if (Bun.env.WILDFIRE_QA_PACKAGE !== undefined) stagePlayerObserver(path, "automation");
else stageResponse(path, "automation");
await launch(name, "Checking the sensor beside native automation buildings in the copied settlement.");
const log = readFileSync(join(path, "game.log"), "utf8");
for (const line of log.split("\n")) if (line.startsWith("SENSOR ")) console.log(line);
if (!log.includes("SENSOR finished " + faction) || /Exception:|Shader error|SENSOR failed/.test(log) ||
    !["tools", "stand", "signal", "panel", "smoke", "contamination", "other"].every(key => existsSync(join(path, key + ".png"))))
  throw new Error("Incomplete instrument review");
