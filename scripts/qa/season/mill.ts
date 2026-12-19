import { readFileSync } from "node:fs";
import { join } from "node:path";
import { layout } from "../forest/launch";
import { checksum, requireArchivedProbe } from "../forest/session";
import { watchRecovery } from "./recovery";

const [id, mode, ...extra] = Bun.argv.slice(2);
if (!/^QA-Wildfire-[a-f0-9]{32}$/.test(id ?? "") || !/^(mill|press)(-resume)?$/.test(mode ?? "") ||
    extra.length || !Bun.env.WILDFIRE_QA_PACKAGE)
  throw new Error("Expected a day 456 colony or partial workshop trial and a pinned player package");
const parent = join(layout.runs, id);
requireArchivedProbe(parent);
const resume = mode.endsWith("-resume");
const marker = readFileSync(join(parent, resume ? "mill" : "shaft"), "utf8");
const log = readFileSync(join(parent, "game.log"), "utf8");
if (marker !== (resume ? mode.split("-")[0] : "carrot") ||
    !log.includes("SEASON finished day=" + (resume ? 457 : 456)))
  throw new Error("Expected the fertilizer trial or its matching workshop run");
// The far press needs several shifts for metal deliveries. Reopen its first dawn.
const source = join(parent, mode === "mill-resume" ? "delivery.timber" : "end.timber");
const deadline = mode === "press-resume" ? 461 : 457;
await watchRecovery(parent, source, checksum(source), "mill", mode, deadline, "mill.py");
