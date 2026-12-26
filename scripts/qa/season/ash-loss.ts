import { readFileSync } from "node:fs";
import { join } from "node:path";
import { layout } from "../forest/launch";
import { checksum, requireArchivedProbe } from "../forest/session";
import { watchRecovery } from "./recovery";

const [parent, mode, ...extra] = Bun.argv.slice(2);
const warehouse = ["redirect", "blocked", "withdraw", "smoke"];
const cleanupTrials = ["injury", "injury-remove", ...warehouse];
const initial = ["remove", "keep", ...cleanupTrials];
const continuations = new Map([
  ["immediate", { from: ["remove"], file: "deleted" }],
  ["injury-reload", { from: ["injury-remove"], file: "deleted" }],
  ["injury-hauler-reload", { from: ["injury-hauler"], file: "injured" }],
  ["injury-hauler", { from: ["injury-reload"], file: "treatment" }],
  ["injury-delivery", { from: ["injury-reload"], file: "treatment" }],
  ["reload", { from: ["remove"], file: "after" }],
  ["resume", { from: ["withdraw"], file: "withdrawn" }],
  ["pile", { from: ["remove", "reload", "immediate", "blocked", "withdraw", "resume"], file: "after" }],
]);
const restart = continuations.get(mode);
if (!/^QA-Wildfire-[a-f0-9]{32}$/.test(parent ?? "") || extra.length || (!restart && !initial.includes(mode)) ||
    !/^[0-9a-f]{64}$/.test(Bun.env.WILDFIRE_GROVE_SHADER_SHA256 ?? ""))
  throw new Error("Use an archived trial, a destination test mode and a pinned compute bundle");
const previous = join(layout.runs, parent);
requireArchivedProbe(previous);
if (restart && !restart.from.includes(readFileSync(join(previous, "ash-loss"), "utf8")))
  throw new Error("Wrong preceding destination trial");
const source = join(previous, (restart?.file ?? "carrying") + ".timber");
const seal = checksum(source);
const fertile = "a6383e95a0f8d9a1bb5e3de1b873b8a7d5726548fbd0dedf03a1db99ac665f9b";
const cleanup = "def773d90512fb8cf9bdd903e67da427cb49d28e83b552c3ada633b12199a6d8";
if (!restart && seal !== fertile && seal !== cleanup) throw new Error("Unknown carrying save");
if (cleanupTrials.includes(mode) && seal !== cleanup)
  throw new Error("Use the cleanup save with the contaminated load and 106 kohlrabis");
await watchRecovery(previous, source, seal, "ash-loss", mode, 219, "ash_loss.py");
