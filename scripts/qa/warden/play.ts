import { copyFileSync, existsSync, mkdirSync, readFileSync, statSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { layout, launch, newTrial } from "../forest/launch";
import { stagePlayerObserver } from "../field/player";
import { stageResponse } from "../field/response";
import { checksum, requireArchivedProbe } from "../forest/session";

const [mode = "observe", ...extra] = Bun.argv.slice(2);
if (extra.length || !["observe", "pause", "recall", "empty"].includes(mode)) throw new Error("Expected observe, pause, recall or empty");
const film = Bun.env.WILDFIRE_SPRAY_FILM === "1";
if (film && mode !== "observe") throw new Error("Film the ordinary response with observe");
const gauge = Bun.env.WILDFIRE_STATION_CAMERA === "1";
if (gauge && film) throw new Error("Choose the station or the sprayer camera");
const skirt = Bun.env.WILDFIRE_QA_SKIRT;
if (skirt !== undefined && (!skirt || !statSync(skirt, { throwIfNoEntry: false })?.isFile() || mode !== "observe" || film || gauge))
  throw new Error("Use observe and an exported skirt file without the film or gauge cameras");
const name = newTrial();
const path = join(layout.runs, name);
const original = join(layout.saves, "QA Generated Warden 2026-09-09", "QA-Helmet-CleanApplying84.timber");
const expected = "65e55c1a24f6e445ddf874b68ebdbb891c3fbee989c1f1e4cec236a4d9e76501";
const manifest = join(layout.mod, "manifest.json");
if (JSON.parse(readFileSync(manifest, "utf8")).Id !== "JasonKleinberg.Wildfire" || checksum(original) !== expected)
  throw new Error("Expected the development mod and loaded Iron Teeth response");

mkdirSync(path);
console.log("Trial", path);
mkdirSync(join(path, "copy"));
const copy = join(path, "copy", name + ".timber");
if (mode === "empty") {
  const result = Bun.spawnSync(["python3", "-B", join(import.meta.dir, "supply.py"), original, copy],
    { stdout: "inherit", stderr: "inherit" });
  if (!result.success) throw new Error("Expected only the station to start empty");
} else {
  copyFileSync(original, copy);
  if (checksum(copy) !== expected) throw new Error("Fixture copy differs");
}
writeFileSync(join(path, "warden"), mode);
if (film) writeFileSync(join(path, "film"), "review");
if (gauge) writeFileSync(join(path, "gauge"), "review");
if (skirt) {
  const sample = join(path, "skirt.timbermesh");
  copyFileSync(skirt, sample);
  if (checksum(skirt) !== checksum(sample)) throw new Error("Skirt fitting sample changed");
}
if (Bun.env.WILDFIRE_QA_PACKAGE !== undefined) stagePlayerObserver(path, "warden");
else stageResponse(path, "warden");
await launch(name, "Observing the Warden on the disposable copy.");
requireArchivedProbe(path);
const log = readFileSync(join(path, "game.log"), "utf8");
for (const line of log.split("\n")) if (line.startsWith("WARDEN ")) console.log(line);
if (!existsSync(join(path, "after.timber")) || !log.includes("WARDEN finished") || /Exception:|Shader error|WARDEN failed/.test(log))
  throw new Error("Incomplete Warden trial");
const audit = Bun.spawnSync(["python3", "-B", join(import.meta.dir, "check.py"), path],
  { stdout: "inherit", stderr: "inherit" });
if (!audit.success) throw new Error("Warden gear or saved water balance changed");
