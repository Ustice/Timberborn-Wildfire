import { copyFileSync, existsSync, mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { layout, launch, newTrial } from "../forest/launch";
import { stageResponse } from "../field/response";
import { checksum } from "../forest/session";

const [mode = "observe", ...extra] = Bun.argv.slice(2);
if (extra.length || !["observe", "pause", "recall"].includes(mode)) throw new Error("Expected observe, pause or recall");
const film = Bun.env.WILDFIRE_SPRAY_FILM === "1";
if (film && mode !== "observe") throw new Error("Film the ordinary response with observe");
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
copyFileSync(original, copy);
if (checksum(copy) !== expected) throw new Error("Fixture copy differs");
writeFileSync(join(path, "warden"), mode);
if (film) writeFileSync(join(path, "film"), "review");
stageResponse(path, "warden");
await launch(name, "Observing the Warden on the disposable copy.");
const log = readFileSync(join(path, "game.log"), "utf8");
for (const line of log.split("\n")) if (line.startsWith("WARDEN ")) console.log(line);
if (!existsSync(join(path, "after.timber")) || !log.includes("WARDEN finished") || /Exception:|Shader error|WARDEN failed/.test(log))
  throw new Error("Incomplete Warden trial");
const audit = Bun.spawnSync(["python3", "-B", join(import.meta.dir, "check.py"), path],
  { stdout: "inherit", stderr: "inherit" });
if (!audit.success) throw new Error("Warden gear or saved water balance changed");
