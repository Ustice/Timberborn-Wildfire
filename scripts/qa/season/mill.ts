import { readFileSync } from "node:fs";
import { join } from "node:path";
import { layout } from "../forest/launch";
import { checksum, requireArchivedProbe } from "../forest/session";
import { watchRecovery } from "./recovery";

// The mill finishes in one shift. The distant press and engine need a second dawn.
const trials = [
  { mode: "mill",          from: "carrot",       dawn: 456, until: 457 },
  { mode: "mill-resume",   from: "mill",         dawn: 457, until: 457 },
  { mode: "press",         from: "carrot",       dawn: 456, until: 457 },
  { mode: "press-resume",  from: "press",        dawn: 457, until: 461 },
  { mode: "engine-wire",   from: "press-resume", dawn: 459, until: 460 },
  { mode: "engine",        from: "press-resume", dawn: 459, until: 460 },
  { mode: "engine-resume", from: "engine",       dawn: 460, until: 464 },
];
const [id, mode, ...extra] = Bun.argv.slice(2);
const trial = trials.find(row => row.mode === mode);
if (!/^QA-Wildfire-[a-f0-9]{32}$/.test(id ?? "") || !trial || extra.length || !Bun.env.WILDFIRE_QA_PACKAGE)
  throw new Error("Expected a wood district trial and a pinned player package");
const parent = join(layout.runs, id);
requireArchivedProbe(parent);
const marker = readFileSync(join(parent, trial.from === "carrot" ? "shaft" : "mill"), "utf8");
const log = readFileSync(join(parent, "game.log"), "utf8");
if (marker !== trial.from || !log.includes(`SEASON finished day=${trial.dawn}\n`))
  throw new Error(`Expected the ${trial.from} trial ending on day ${trial.dawn}`);
// Replay the mill from the first delivery. The other two resume at dawn.
const source = join(parent, mode === "mill-resume" ? "delivery.timber" : "end.timber");
const audit = trial.mode.startsWith("engine") ? "engine.py" : "mill.py";
await watchRecovery(parent, source, checksum(source), "mill", trial.mode, trial.until, audit);
