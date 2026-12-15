import { copyFileSync, existsSync, mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { stagePlayerObserver } from "../field/player";
import { stageResponse } from "../field/response";
import { layout, launch, newTrial } from "../forest/launch";
import { checksum } from "../forest/session";

const [mode, id, ...extra] = Bun.argv.slice(2);
const aftermath = mode === "aftermath";
const demolition = mode === "demolition" || mode === "demolition-resume";
const paced = mode === "midgame-paced";
const midgame = mode === "midgame" || paced;
const stockWatch = Bun.env.WILDFIRE_STOCK_WATCH === "1";
if (stockWatch && mode !== "midgame") throw new Error("Stock review needs the pinned midgame opening");
if (Bun.env.WildfireTripTiming?.toLowerCase() === "true")
  throw new Error("Trip timing needs a district replay. Use midgame-paced for an unmodded colony.");
const restart = mode === "resume" || aftermath || mode === "demolition-resume";
const valid = restart ? /^QA-Wildfire-[a-f0-9]{32}$/.test(id ?? "")
  : (mode === "diorama" || midgame || demolition) && id === undefined;
if (!valid || extra.length)
  throw new Error("Expected diorama, midgame, midgame-paced, demolition or resume/aftermath/demolition-resume QA-Wildfire-…");

function audit(folder: string, comparison?: string) {
  const script = demolition ? "demolition.py" : aftermath ? "aftermath.py" : midgame ? "midgame.py" : "check.py";
  const result = Bun.spawnSync(["python3", "-B", join(import.meta.dir, script), folder, ...(comparison ? [comparison] : [])],
    { stdout: "inherit", stderr: "inherit" });
  if (!result.success) throw new Error("Season observations did not match the native saves");
}

const name = newTrial();
const path = join(layout.runs, name);
const baseline = id ? join(layout.runs, id) : undefined;
if (baseline) audit(baseline, aftermath || demolition ? undefined : "--allow-legacy");
const source = baseline ? join(baseline, demolition ? "smoke.timber" : aftermath ? "end.timber" : "day-80.timber")
  : midgame ? join(layout.saves, "Wildfire testing", "2026-05-03 09h47m, Day 23-18.autosave.timber")
  : join(layout.saves, "Wildfire Diorama 50 QA", "2026-05-04 23h29m, Day 4-18.autosave.timber");
const seal = baseline ? checksum(source)
  : midgame ? "62abd26a62fb09ebd63fdf2da7682b64e7cd0a05c37f96174afd4f37eedf0c5b"
  : "0f8744f0b6de9559a7e5df422975e11f1c6044f4a1d1fdb198e020809dcdc86d";
if (checksum(source) !== seal || JSON.parse(readFileSync(join(layout.mod, "manifest.json"), "utf8")).Id !== "JasonKleinberg.Wildfire")
  throw new Error("Expected a known private settlement and development installation");
console.log("Trial", path);
mkdirSync(path);
mkdirSync(join(path, "copy"));
const copy = join(path, "copy", name + ".timber");
copyFileSync(source, copy);
if (checksum(copy) !== seal) throw new Error("Copy changed");
writeFileSync(join(path, "season"), baseline && !aftermath && !demolition ? "81" : midgame ? "454" : "82");
if (demolition) writeFileSync(join(path, "demolition"), baseline ? "resume" : "start");
if (stockWatch) writeFileSync(join(path, "stock-watch"), "1");
if (paced) writeFileSync(join(path, "season-clock"), "3");
if (aftermath) writeFileSync(join(path, "aftermath"), "1");
if (Bun.env.WILDFIRE_QA_PACKAGE !== undefined) {
  if (mode !== "midgame") throw new Error("Use midgame for an ordinary-clock player package watch");
  stagePlayerObserver(path, "season");
} else stageResponse(path, "season");
await launch(name, demolition ? "Checking demolition smoke in a private settlement." :
  "Following an ordinary settlement through the end of a season.");
if (!existsSync(copy) || checksum(copy) !== seal || checksum(source) !== seal) throw new Error("Source or copy changed");
audit(path, baseline);
