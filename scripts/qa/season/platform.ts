import { readFileSync } from "node:fs";
import { join } from "node:path";
import { layout } from "../forest/launch";
import { checksum, requireArchivedProbe } from "../forest/session";
import { watchRecovery } from "./recovery";

const [mode, parent, ...extra] = Bun.argv.slice(2);
if (!["start", "reload", "priority", "finished", "supported", "scorch", "scorch-finished"].includes(mode) || !/^QA-Wildfire-[a-f0-9]{32}$/.test(parent ?? "") || extra.length
    || Bun.env.WildfireTripTiming?.toLowerCase() === "true")
  throw new Error("Expected start, supported, priority, finished, reload, scorch or scorch-finished and the matching archive");
const previous = join(layout.runs, parent);
requireArchivedProbe(previous);
const reload = mode === "reload" || mode === "priority";
const finished = mode === "finished" || mode === "scorch-finished";
const source = join(previous, finished ? "built.timber" : reload ? "ordered.timber" : "end.timber");
const dawn = "70affbb3eb6e680dddd2390263deca0258de6aa0ace32771e1c3f9b12f66fc71";
if (reload && (readFileSync(join(previous, "platform"), "utf8") !== "start"
    || checksum(join(previous, "copy", parent + ".timber")) !== dawn))
  throw new Error("Expected the original order trial");
if (finished && readFileSync(join(previous, "platform"), "utf8") !== "priority")
  throw new Error("Expected the completed high-priority trial");
const seal = reload || finished ? checksum(source) : dawn;
await watchRecovery(previous, source, seal, "platform", mode, 218, "deck.py");
