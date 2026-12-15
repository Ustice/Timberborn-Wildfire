import { existsSync, readFileSync, writeFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { layout } from "../forest/launch";
import { checksum, requireArchivedProbe } from "../forest/session";
import { watchRecovery, withPrivateFixture } from "./recovery";

const [parent, mode = "start", ...extra] = Bun.argv.slice(2);
if (!/^QA-Wildfire-[a-f0-9]{32}$/.test(parent ?? "") || extra.length ||
    !["start", "resume", "hold", "hold-resume", "follow"].includes(mode))
  throw new Error("Expected a private midgame trial and start, resume, hold, hold-resume or follow");
const previous = join(layout.runs, parent);
requireArchivedProbe(previous);
const seal = "62abd26a62fb09ebd63fdf2da7682b64e7cd0a05c37f96174afd4f37eedf0c5b";
const copy = join(previous, "copy", parent + ".timber");
const resume = mode.endsWith("resume");
if (resume && readFileSync(join(previous, "factory"), "utf8") !== (mode === "resume" ? "start" : "hold"))
  throw new Error("Expected the matching uninterrupted factory trial");
if (mode !== "hold-resume" && checksum(copy) !== seal) throw new Error("Unexpected original settlement");
const fieldAudit = Bun.env.WildfireAuditFieldDeltas?.toLowerCase() === "true";
if (fieldAudit && (Bun.env.WildfireStageTrace !== "true" || Bun.env.WildfireVerifyProjection?.toLowerCase() === "true"))
  throw new Error("Filtered field audits require stage timing without projection verification");
const contactWatch = Bun.env.WILDFIRE_CONTACT_WATCH === "1";
if (resume && existsSync(join(previous, "contacts")) !== contactWatch)
  throw new Error("Use the same contact observation on restart");
if (contactWatch && (!["hold", "hold-resume"].includes(mode) || Bun.env.WildfireStageTrace !== "true"))
  throw new Error("Contact trials require a held factory and stage trace");
async function run(source: string) {
  await watchRecovery(previous, source, checksum(source), "factory", mode, 454, "factory.py", probe => {
    if (fieldAudit) writeFileSync(join(dirname(probe), "audit-fields"), "1");
    if (contactWatch) {
      writeFileSync(join(dirname(probe), "contacts"), resume ? readFileSync(join(previous, "contacts")) : "start");
    }
    if (mode === "hold" && Bun.env.WILDFIRE_SPARK_WATCH === "1")
      writeFileSync(join(dirname(probe), "spark-watch"), "1");
  });
}
if (mode === "follow") {
  if (readFileSync(join(previous, "factory"), "utf8") !== "start")
    throw new Error("Expected a completed factory start trial");
  if (process.env.WildfireStageTrace !== "true" || process.env.WildfireVerifyProjection === "true")
    throw new Error("The secondary inventory audit needs WildfireStageTrace=true without projection verification");
  await run(join(previous, "factory-48.timber"));
} else if (mode === "hold") {
  await withPrivateFixture("factory.py", "hold", copy, run);
} else {
  await run(resume ? join(previous, "factory-3.timber") : copy);
}
