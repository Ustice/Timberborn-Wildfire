import { writeFileSync } from "node:fs";
import { join } from "node:path";
import { layout } from "../forest/launch";
import { checksum, requireArchivedProbe } from "../forest/session";
import inputs from "./cooling-inputs.json";
import { watchRecovery } from "./recovery";

const [parent, mode, post, ...extra] = Bun.argv.slice(2);
if (extra.length || post !== undefined && (mode !== "it-spread" || !["active", "paused", "active-gap", "paused-gap"].includes(post)))
  throw new Error("Only it-spread accepts active, paused, active-gap or paused-gap");
const input = inputs.find(row => row.mode === mode);
if (!/^QA-Wildfire-[a-f0-9]{32}$/.test(parent ?? "") || !input)
  throw new Error("Expected the archived Waterfalls trial and one of " + inputs.map(row => row.mode).join(", "));
const previous = join(layout.runs, parent);
requireArchivedProbe(previous);
const copy = join(previous, "copy");
if (input.manual && checksum(join(copy, "later.timber")) !== input.manual)
  throw new Error("Expected the matching manual continuation");
await watchRecovery(previous, join(copy, "package.timber"), input.source, "cooling", mode, 2, "cooling.py",
  post ? probe => writeFileSync(join(probe, "..", "waterfalls-post"), post) : undefined);
