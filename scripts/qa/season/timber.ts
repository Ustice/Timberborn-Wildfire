import { readFileSync } from "node:fs";
import { join } from "node:path";
import { layout } from "../forest/launch";
import { checksum, requireArchivedProbe } from "../forest/session";
import { watchRecovery } from "./recovery";

const [id, sample = "burn", ...extra] = Bun.argv.slice(2);
if (!/^QA-Wildfire-[a-f0-9]{32}$/.test(id ?? "") || !/^(burn|end|wood-[1-4])$/.test(sample) || extra.length)
  throw new Error("Use the day 80 standby ID, or a timber trial and its end or wood-N checkpoint");
const previous = join(layout.runs, id);
requireArchivedProbe(previous);
const fresh = sample === "burn";
if (fresh && !/^[0-9a-f]{64}$/.test(Bun.env.WILDFIRE_GROVE_SHADER_SHA256 ?? ""))
  throw new Error("Pin the current Mac shader");
if (!fresh && readFileSync(join(previous, "timber"), "utf8") !== "burn")
  throw new Error("Use a checkpoint from the first timber run");
const source = join(previous, fresh ? "opening.timber" : sample + ".timber");
const seal = fresh ? "8ca7fb47544175f1838c11c927b41e27dc777aa78eb5224828ae623589fa78ea" : checksum(source);
await watchRecovery(previous, source, seal, "timber", sample, sample === "end" ? 82 : 81, "timber.py");
