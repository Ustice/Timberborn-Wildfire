import { readFileSync } from "node:fs";
import { join } from "node:path";
import { layout } from "../forest/launch";
import { checksum, requireArchivedProbe } from "../forest/session";
import { watchRecovery } from "./recovery";

const [parent, mode] = Bun.argv.slice(2);
if (!/^QA-Wildfire-[a-f0-9]{32}$/.test(parent) || !["street", "reserve", "reload", "reserved", "limited"].includes(mode) ||
    !Bun.env.WILDFIRE_QA_PACKAGE || !Bun.env.WILDFIRE_GROVE_SHADER_SHA256)
  throw new Error("Supply archived trial, street, reserve, reload, reserved or limited and a pinned local package");
const previous = join(layout.runs, parent);
requireArchivedProbe(previous);
const resume = mode === "reload";
if (resume && !["street", "reserve"].includes(readFileSync(join(previous, "mist"), "utf8"))) throw new Error("Expected paid spray");
const repeat = mode === "reserved" || mode === "limited";
if (repeat && readFileSync(join(previous, "mist"), "utf8") !== "reload") throw new Error("Expected expired spray");
const file = join(previous, repeat ? "after.timber" : resume ? "paid.timber" : "opening.timber");
const seal = resume || repeat ? checksum(file) : "8ca7fb47544175f1838c11c927b41e27dc777aa78eb5224828ae623589fa78ea";

await watchRecovery(previous, file, seal, "mist", mode, 81, "mist.py");
