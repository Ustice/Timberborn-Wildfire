import { readFileSync } from "node:fs";
import { join } from "node:path";
import { layout } from "../forest/launch";
import { checksum, requireArchivedProbe } from "../forest/session";
import { watchRecovery } from "./recovery";

const [parent, mode, ...extra] = Bun.argv.slice(2);
if (!/^QA-Wildfire-[a-f0-9]{32}$/.test(parent ?? "") || extra.length || !["remove", "reload", "keep", "pile"].includes(mode) ||
    !/^[0-9a-f]{64}$/.test(Bun.env.WILDFIRE_GROVE_SHADER_SHA256 ?? ""))
  throw new Error("Use an archived trial, keep, remove, reload or pile, and a pinned compute bundle");
const previous = join(layout.runs, parent);
requireArchivedProbe(previous);
const first = mode === "remove" || mode === "keep";
if (!first && !["remove", "reload"].includes(readFileSync(join(previous, "ash-loss"), "utf8")))
  throw new Error("Reload the trial which removed the flag");
const source = join(previous, first ? "carrying.timber" : "after.timber");
const seal = first ? "a6383e95a0f8d9a1bb5e3de1b873b8a7d5726548fbd0dedf03a1db99ac665f9b" : checksum(source);
await watchRecovery(previous, source, seal, "ash-loss", mode, 219, "ash_loss.py");
