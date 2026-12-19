import { existsSync, readFileSync, writeFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { layout } from "../forest/launch";
import { checksum, requireArchivedProbe } from "../forest/session";
import { markFieldAudit, watchRecovery, withPrivateFixture } from "./recovery";

const [parent, requested = "start", ...extra] = Bun.argv.slice(2);
const panel = requested === "paper-bank-panel" || requested === "paper-bank-markers";
const survey = requested === "paper-dry-survey" || requested === "paper-room-survey";
const mode = panel ? "paper-bank" : survey ? requested.slice(0, -"-survey".length) : requested;
const districtDay = ["day", "day-held", "paper", "paper-held", "paper-isolated", "paper-watch", "paper-staff",
  "paper-pond", "paper-bank", "paper-ready", "paper-room", "paper-dry",
  "paper-closed", "paper-gate", "paper-sill", "paper-flow", "paper-trickle", "paper-unit", "paper-double",
  "paper-open-9", "paper-open-15", "paper-open-21"];
if (!/^QA-Wildfire-[a-f0-9]{32}$/.test(parent ?? "") || extra.length ||
    !["start", "resume", "hold", "hold-live", "hold-resume", "follow", ...districtDay].includes(mode))
  throw new Error(`Expected a private midgame trial and start, resume, hold, hold-live, hold-resume, follow, paper-bank-panel, paper-bank-markers, paper-room-survey, paper-dry-survey or one of ${districtDay.join(", ")}`);
const previous = join(layout.runs, parent);
requireArchivedProbe(previous);
const seal = "62abd26a62fb09ebd63fdf2da7682b64e7cd0a05c37f96174afd4f37eedf0c5b";
const copy = join(previous, "copy", parent + ".timber");
const resume = mode.endsWith("resume");
if (resume && readFileSync(join(previous, "factory"), "utf8") !== (mode === "resume" ? "start" : "hold"))
  throw new Error("Expected the matching uninterrupted factory trial");
if (mode !== "hold-resume" && checksum(copy) !== seal) throw new Error("Unexpected original settlement");
const contactWatch = Bun.env.WILDFIRE_CONTACT_WATCH === "1";
if (resume && existsSync(join(previous, "contacts")) !== contactWatch)
  throw new Error("Use the same contact observation on restart");
if (contactWatch && (!["hold", "hold-resume"].includes(mode) || Bun.env.WildfireStageTrace !== "true"))
  throw new Error("Contact trials require a held factory and stage trace");
async function run(source: string) {
  await watchRecovery(previous, source, checksum(source), "factory", mode, 454, "factory.py", probe => {
    markFieldAudit(dirname(probe));
    if (contactWatch) {
      writeFileSync(join(dirname(probe), "contacts"), resume ? readFileSync(join(previous, "contacts")) : "start");
    }
    if (mode === "hold" && Bun.env.WILDFIRE_SPARK_WATCH === "1")
      writeFileSync(join(dirname(probe), "spark-watch"), "1");
  });
}
if (districtDay.includes(mode)) {
  if (!Bun.env.WILDFIRE_QA_PACKAGE || !Bun.env.WILDFIRE_GROVE_SHADER_SHA256 || contactWatch)
    throw new Error("Expected a pinned player package without contact overrides");
  const day = (source: string) =>
    watchRecovery(previous, source, checksum(source), "factory-day", mode, 453, "factory_day.py", probe => {
      if (survey) writeFileSync(join(dirname(probe), "bank-survey"), "1");
      if (panel) writeFileSync(join(dirname(probe), "delivery-panel"), requested === "paper-bank-markers" ? "markers" : "1");
    });
  if (mode === "day-held") await withPrivateFixture("factory.py", "hold", copy, day);
  else if (mode.startsWith("paper-")) await withPrivateFixture("factory.py", "hold-day", copy, day);
  else await day(copy);
} else if (mode === "follow") {
  if (readFileSync(join(previous, "factory"), "utf8") !== "start")
    throw new Error("Expected a completed factory start trial");
  if (process.env.WildfireStageTrace !== "true" || process.env.WildfireVerifyProjection === "true")
    throw new Error("The secondary inventory audit needs WildfireStageTrace=true without projection verification");
  await run(join(previous, "factory-48.timber"));
} else if (mode === "hold" || mode === "hold-live") {
  await withPrivateFixture("factory.py", "hold", copy, run);
} else {
  await run(resume ? join(previous, "factory-3.timber") : copy);
}
