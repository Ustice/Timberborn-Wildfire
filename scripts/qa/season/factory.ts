import { mkdtempSync, readFileSync, rmdirSync, unlinkSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { layout } from "../forest/launch";
import { checksum, requireArchivedProbe } from "../forest/session";
import { watchRecovery } from "./recovery";

const [parent, mode = "start", ...extra] = Bun.argv.slice(2);
if (!/^QA-Wildfire-[a-f0-9]{32}$/.test(parent ?? "") || extra.length ||
    !["start", "resume", "hold", "hold-resume"].includes(mode))
  throw new Error("Expected a private midgame trial and start, resume, hold or hold-resume");
const previous = join(layout.runs, parent);
requireArchivedProbe(previous);
const seal = "62abd26a62fb09ebd63fdf2da7682b64e7cd0a05c37f96174afd4f37eedf0c5b";
const copy = join(previous, "copy", parent + ".timber");
const resume = mode.endsWith("resume");
if (resume && readFileSync(join(previous, "factory"), "utf8") !== (mode === "resume" ? "start" : "hold"))
  throw new Error("Expected the matching uninterrupted factory trial");
if (mode !== "hold-resume" && checksum(copy) !== seal) throw new Error("Unexpected original settlement");
async function run(source: string) {
  await watchRecovery(previous, source, checksum(source), "factory", mode, 454, "factory.py");
}
if (mode === "hold") {
  const temp = mkdtempSync(join(tmpdir(), "wildfire-wind-"));
  const source = join(temp, "held.timber");
  const result = Bun.spawnSync(["python3", "-B", join(import.meta.dir, "factory.py"), "hold", copy, source],
    { stdout: "inherit", stderr: "inherit" });
  if (!result.success) throw new Error("Could not stage held wind");
  try { await run(source); } finally { unlinkSync(source); rmdirSync(temp); }
} else {
  await run(resume ? join(previous, "factory-3.timber") : copy);
}
